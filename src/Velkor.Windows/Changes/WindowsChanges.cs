using System.ServiceProcess;
using System.Text.Json;
using Microsoft.Win32;
using Velkor.Core.Journal;
using Velkor.Core.Tweaks;

namespace Velkor.Windows.Changes;

public sealed record InstalledApp(string Name, string PackageFullName, string InstallLocation);

/// <summary>Quita apps de la lista cerrada para tu usuario. Deshacer las vuelve a registrar desde Windows si siguen ahí.</summary>
public sealed class AppxRemoveChange(string bloatId) : IChange
{
    public string Kind => "appx";
    public string Params => bloatId;
    public string Group => "Bloatware";
    public string Description => "Quitar " + (BloatCatalog.Items.FirstOrDefault(i => i.Id == bloatId)?.Title ?? bloatId);

    /// <summary>Apps de tu usuario (una sola llamada a PowerShell).</summary>
    public static IReadOnlyList<InstalledApp> Installed()
    {
        var r = CommandRunner.PowerShell("Get-AppxPackage | Select-Object Name, PackageFullName, InstallLocation | ConvertTo-Json -Compress", 90000);
        if (r.ExitCode != 0 || r.Output.Trim().Length == 0) return [];
        try
        {
            string json = r.Output.Trim();
            if (json.StartsWith('{')) json = "[" + json + "]";
            return JsonSerializer.Deserialize<List<InstalledApp>>(json) ?? [];
        }
        catch (JsonException) { return []; }
    }

    private IEnumerable<InstalledApp> Mine(IEnumerable<InstalledApp> all) => all.Where(a => BloatCatalog.Match(a.Name)?.Id == bloatId);

    public ChangeState Capture()
    {
        var mine = Mine(Installed()).ToList();
        if (mine.Count == 0) throw new ChangeNotSupportedException("Ya no está instalada");
        return new ChangeState(JsonSerializer.Serialize(mine));
    }

    public void Apply()
    {
        foreach (var a in Mine(Installed()))
        {
            var r = CommandRunner.PowerShell($"Remove-AppxPackage -Package '{a.PackageFullName}' -ErrorAction Stop", 180000);
            if (r.ExitCode != 0) throw new InvalidOperationException($"No se pudo quitar {a.Name}: {r.Output.Trim()}");
        }
    }

    public void Revert(ChangeState before)
    {
        var missing = new List<string>();
        foreach (var a in JsonSerializer.Deserialize<List<InstalledApp>>(before.Json) ?? [])
        {
            string manifest = Path.Combine(a.InstallLocation, "AppxManifest.xml");
            var r = File.Exists(manifest)
                ? CommandRunner.PowerShell($"Add-AppxPackage -Register '{manifest.Replace("'", "''")}' -DisableDevelopmentMode -ErrorAction Stop", 180000)
                : new CommandRunner.Result(1, "");
            if (r.ExitCode != 0) missing.Add(a.Name);
        }
        if (missing.Count > 0)
            throw new InvalidOperationException("Vuelve a instalarla desde la Microsoft Store: " + string.Join(", ", missing));
    }
}

public sealed record StartupEntry(string Hive, string Kind, string Name, bool Enabled);

/// <summary>Apaga un programa al iniciar igual que el Administrador de tareas (StartupApproved). No borra nada.</summary>
public sealed class StartupDisableChange(string hive, string kind, string name) : IChange
{
    private const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

    public string Kind => "startup";
    public string Params => $"{hive}|{kind}|{name}";
    public string Group => "Inicio de Windows";
    public string Description => $"{name} ya no se abre con Windows";

    private static RegistryKey Root(string hive) => hive == "HKLM" ? Registry.LocalMachine : Registry.CurrentUser;

    public static IReadOnlyList<StartupEntry> List()
    {
        var list = new List<StartupEntry>();
        void Read(string hive, string runPath, string kind)
        {
            using var run = Root(hive).OpenSubKey(runPath);
            if (run is null) return;
            using var ap = Root(hive).OpenSubKey(Approved + kind);
            foreach (var n in run.GetValueNames().Where(n => n.Length > 0))
            {
                bool enabled = ap?.GetValue(n) is not byte[] b || b.Length == 0 || (b[0] & 1) == 0;
                list.Add(new StartupEntry(hive, kind, n, enabled));
            }
        }
        Read("HKCU", @"Software\Microsoft\Windows\CurrentVersion\Run", "Run");
        Read("HKLM", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", "Run");
        Read("HKLM", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", "Run32");
        return list;
    }

    public ChangeState Capture()
    {
        using var k = Root(hive).OpenSubKey(Approved + kind);
        return new ChangeState(k?.GetValue(name) is byte[] b ? Convert.ToBase64String(b) : "");
    }

    public void Apply()
    {
        using var k = Root(hive).CreateSubKey(Approved + kind, writable: true);
        k.SetValue(name, new byte[] { 3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, RegistryValueKind.Binary);
    }

    public void Revert(ChangeState before)
    {
        using var k = Root(hive).CreateSubKey(Approved + kind, writable: true);
        if (before.Json.Length == 0) k.DeleteValue(name, throwOnMissingValue: false);
        else k.SetValue(name, Convert.FromBase64String(before.Json), RegistryValueKind.Binary);
    }

    public static StartupDisableChange? FromParams(string p) => p.Split('|', 3) is [var h, var k, var n] ? new StartupDisableChange(h, k, n) : null;
}

/// <summary>Pasa un servicio de la lista cerrada a manual (Windows lo abre si hace falta). Deshacer devuelve su tipo de inicio.</summary>
public sealed class ServiceManualChange(string service) : IChange
{
    public string Kind => "service";
    public string Params => service;
    public string Group => "Servicios";
    public string Description => $"Servicio {service} en manual";

    public ChangeState Capture()
    {
        try
        {
            using var sc = new ServiceController(service);
            string mode = sc.StartType switch
            {
                ServiceStartMode.Automatic => IsDelayed() ? "delayed-auto" : "auto",
                ServiceStartMode.Disabled => "disabled",
                ServiceStartMode.Manual => "demand",
                _ => throw new ChangeNotSupportedException("No se cambia"),
            };
            if (mode is "demand" or "disabled") throw new ChangeNotSupportedException("Ya estaba en manual");
            return new ChangeState(mode);
        }
        catch (InvalidOperationException) { throw new ChangeNotSupportedException("Tu Windows no tiene este servicio"); }
    }

    private bool IsDelayed()
    {
        using var k = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{service}");
        return k?.GetValue("DelayedAutostart") is 1;
    }

    public void Apply() => Sc("demand");
    public void Revert(ChangeState before) => Sc(before.Json);

    private void Sc(string mode)
    {
        var r = CommandRunner.Run(Path.Combine(Environment.SystemDirectory, "sc.exe"), ["config", service, "start=", mode]);
        if (r.ExitCode != 0) throw new InvalidOperationException(r.Output.Trim());
    }
}

/// <summary>Apaga la hibernación (libera el archivo hiberfil.sys). Deshacer la vuelve a encender.</summary>
public sealed class HibernateChange : IChange
{
    public string Kind => "hibernate";
    public string Params => "";
    public string Group => "Sistema";
    public string Description => "Hibernación apagada";

    public static bool Enabled()
    {
        using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Power");
        return k?.GetValue("HibernateEnabled") is 1;
    }

    public static long FileBytes()
    {
        try { var f = new FileInfo(Path.Combine(Environment.GetEnvironmentVariable("SystemDrive") + "\\", "hiberfil.sys")); return f.Exists ? f.Length : 0; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return 0; }
    }

    public ChangeState Capture() => Enabled() ? new("on") : throw new ChangeNotSupportedException("Ya estaba apagada");
    public void Apply() => Run("off");
    public void Revert(ChangeState before) { if (before.Json == "on") Run("on"); }

    private static void Run(string v)
    {
        var r = CommandRunner.Run(Path.Combine(Environment.SystemDirectory, "powercfg.exe"), ["/hibernate", v]);
        if (r.ExitCode != 0) throw new InvalidOperationException(r.Output.Trim());
    }
}
