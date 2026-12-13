using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Velkor.Core.Journal;

namespace Velkor.Windows.Journal;

/// <summary>
/// Crea un punto de restauración de Windows. Si Restaurar sistema no existe (Windows
/// modificado) o está apagado, exporta las claves del registro que Velkor toca.
/// </summary>
public sealed class BackupService(bool hasSystemRestore) : IBackupService
{
    /// <summary>Claves del registro que Velkor puede modificar.</summary>
    public static readonly string[] TouchedKeys =
    [
        @"HKCU\Control Panel\Desktop",
        @"HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
        @"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects",
        @"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved",
        @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved",
        .. Velkor.Core.Tweaks.RegistryTweaks.All.SelectMany(t => t.Values)
            .Select(v => v.Hive + "\\" + (v.Path.Contains("{iface}") ? v.Path[..v.Path.IndexOf("\\{iface}")] : v.Path))
            .Distinct(StringComparer.OrdinalIgnoreCase),
    ];

    private const int RestoreModifySettings = 12;
    private const int BeginSystemChange = 100;

    public async Task<BackupResult> CreateAsync(string label, CancellationToken ct = default)
    {
        if (hasSystemRestore)
        {
            var r = await Task.Run(() => TryRestorePoint(label), ct);
            if (r.Created) return r;
            var fallback = await Task.Run(() => ExportRegistry(label), ct);
            return fallback with { Message = r.Message + " · " + fallback.Message };
        }
        var reg = await Task.Run(() => ExportRegistry(label), ct);
        return reg with { Message = "Restaurar sistema no está en tu Windows · " + reg.Message };
    }

    private static BackupResult TryRestorePoint(string label)
    {
        try
        {
            // Windows solo permite un punto cada 24 h salvo que se quite el límite.
            using (var k = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore"))
                k.SetValue("SystemRestorePointCreationFrequency", 0, RegistryValueKind.DWord);

            using var sr = new ManagementClass(@"root\default", "SystemRestore", null);
            var result = sr.InvokeMethod("CreateRestorePoint", ["Velkor: " + label, RestoreModifySettings, BeginSystemChange]);
            uint code = Convert.ToUInt32(result);
            return code == 0
                ? new BackupResult(true, "Punto de restauración", "Punto de restauración creado")
                : new BackupResult(false, "Punto de restauración",
                    code == 1058 ? "La Protección del sistema está desactivada" : $"Windows no creó el punto (código {code})");
        }
        catch (Exception ex) when (ex is ManagementException or COMException or UnauthorizedAccessException)
        {
            return new BackupResult(false, "Punto de restauración", "No se pudo crear el punto de restauración");
        }
    }

    private static BackupResult ExportRegistry(string label)
    {
        string dir = Path.Combine(AppPaths.Backups, DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "etiqueta.txt"), label);
        int ok = 0;
        for (int i = 0; i < TouchedKeys.Length; i++)
        {
            var psi = new ProcessStartInfo("reg.exe", ["export", TouchedKeys[i], Path.Combine(dir, $"clave{i}.reg"), "/y"])
            { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            using var p = Process.Start(psi);
            if (p is null) continue;
            p.WaitForExit(15000);
            if (p.HasExited && p.ExitCode == 0) ok++;
        }
        return ok > 0
            ? new BackupResult(true, "Copia del registro", $"Copia del registro guardada ({ok} claves)")
            : new BackupResult(false, "Copia del registro", "No se pudo copiar el registro");
    }
}
