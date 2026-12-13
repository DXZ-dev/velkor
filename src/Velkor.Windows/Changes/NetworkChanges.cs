using System.Text.Json;
using Velkor.Core.Journal;
using Velkor.Windows.Dns;

namespace Velkor.Windows.Changes;

/// <summary>
/// Ajustes avanzados de la tarjeta de red con los comandos oficiales de Windows (NetAdapter).
/// Si el driver no tiene la opción, se salta. Al aplicarlos la red se corta 1-2 segundos.
/// </summary>
public sealed class NicPropertyChange(string adapter, string setting) : IChange
{
    public const string PowerSaving = "power";
    public const string InterruptModeration = "irq";

    public string Kind => "nic";
    public string Params => $"{setting}|{adapter}";
    public string Group => "Red";
    public string Description => setting == PowerSaving
        ? $"{adapter}: sin ahorro de energía" : $"{adapter}: sin moderación de interrupciones";

    private static string Q(string s) => "'" + s.Replace("'", "''") + "'";

    public ChangeState Capture()
    {
        string script = setting == PowerSaving
            ? $"(Get-NetAdapterPowerManagement -Name {Q(adapter)} -ErrorAction Stop).AllowComputerToTurnOffDevice"
            : $"(Get-NetAdapterAdvancedProperty -Name {Q(adapter)} -RegistryKeyword '*InterruptModeration' -ErrorAction Stop).RegistryValue";
        var r = CommandRunner.PowerShell(script);
        string v = r.Output.Trim();
        if (r.ExitCode != 0 || v.Length == 0 || v.Equals("Unsupported", StringComparison.OrdinalIgnoreCase))
            throw new ChangeNotSupportedException("Tu tarjeta de red no tiene esta opción");
        return new ChangeState(JsonSerializer.Serialize(v));
    }

    public void Apply() => Set(setting == PowerSaving ? "Disabled" : "0");

    public void Revert(ChangeState before) => Set(JsonSerializer.Deserialize<string>(before.Json)!);

    private void Set(string value)
    {
        string script = setting == PowerSaving
            ? $"Set-NetAdapterPowerManagement -Name {Q(adapter)} -AllowComputerToTurnOffDevice {value} -ErrorAction Stop"
            : $"Set-NetAdapterAdvancedProperty -Name {Q(adapter)} -RegistryKeyword '*InterruptModeration' -RegistryValue {Q(value)} -ErrorAction Stop";
        var r = CommandRunner.PowerShell(script);
        if (r.ExitCode != 0) throw new InvalidOperationException(r.Output.Trim());
    }

    public static NicPropertyChange? FromParams(string p) => p.Split('|', 2) is [var s, var a] ? new NicPropertyChange(a, s) : null;
}

/// <summary>Mientras juegas: marca los paquetes del juego como prioritarios (DSCP 46) con una política QoS de Windows.</summary>
public sealed class GameQosChange(string exe) : IChange
{
    private string PolicyName => "Velkor_Juego_" + exe;

    public string Kind => "qos";
    public string Params => exe;
    public string Group => "Red";
    public string Description => "Paquetes del juego con prioridad (QoS)";

    public ChangeState Capture() => new("");

    public void Apply()
    {
        var r = CommandRunner.PowerShell(
            $"Remove-NetQosPolicy -Name '{PolicyName}' -PolicyStore ActiveStore -Confirm:$false -ErrorAction SilentlyContinue; " +
            $"New-NetQosPolicy -Name '{PolicyName}' -AppPathNameMatchCondition '{exe.Replace("'", "''")}' -DSCPAction 46 -PolicyStore ActiveStore -ErrorAction Stop | Out-Null");
        if (r.ExitCode != 0) throw new ChangeNotSupportedException("Tu Windows no permite prioridad por programa");
    }

    public void Revert(ChangeState before) =>
        CommandRunner.PowerShell($"Remove-NetQosPolicy -Name '{PolicyName}' -PolicyStore ActiveStore -Confirm:$false -ErrorAction SilentlyContinue");
}

/// <summary>Mientras juegas por Wi-Fi: Windows deja de buscar otras redes cada minuto (eso da picos de lag).</summary>
public sealed class WifiScanChange(string adapter) : IChange
{
    public string Kind => "wifiscan";
    public string Params => adapter;
    public string Group => "Red";
    public string Description => "Búsqueda de redes Wi-Fi en pausa";

    public ChangeState Capture() => new("");

    public void Apply() => Run("no");

    public void Revert(ChangeState before) => Run("yes");

    private void Run(string enabled)
    {
        var r = CommandRunner.Run(Path.Combine(Environment.SystemDirectory, "netsh.exe"),
            ["wlan", "set", "autoconfig", $"enabled={enabled}", $"interface={adapter}"]);
        if (r.ExitCode != 0) throw new ChangeNotSupportedException("No se pudo pausar la búsqueda de redes Wi-Fi");
    }

    public static string? WifiAdapter() => DnsService.ActiveAdapters().FirstOrDefault(a => a.Kind == "Wi-Fi")?.Name;
}

/// <summary>Vacía la caché DNS al abrir el juego. No hay nada que deshacer.</summary>
public sealed class FlushDnsChange : IChange
{
    public string Kind => "flushdns";
    public string Params => "";
    public string Group => "Red";
    public string Description => "Caché DNS vaciada";
    public ChangeState Capture() => new("");
    public void Apply() => CommandRunner.Run(Path.Combine(Environment.SystemDirectory, "ipconfig.exe"), ["/flushdns"]);
    public void Revert(ChangeState before) { }
}

/// <summary>El indicador lo muestra la app mientras el juego está abierto; en Windows no se cambia nada.</summary>
public sealed class OverlayChange : IChange
{
    public string Kind => "overlay";
    public string Params => "";
    public string Group => "Indicador";
    public string Description => "Indicador de ping y FPS";
    public ChangeState Capture() => new("");
    public void Apply() { }
    public void Revert(ChangeState before) { }
}
