using Velkor.Windows.Changes;

namespace Velkor.Windows;

/// <summary>
/// “Iniciar con Windows”: Velkor necesita permisos de administrador, así que se usa una tarea programada al iniciar
/// sesión con privilegios altos (sin la ventana de permisos en cada arranque).
/// </summary>
public static class StartupTask
{
    private const string Name = "Velkor";
    private static string Schtasks => Path.Combine(Environment.SystemDirectory, "schtasks.exe");

    public static bool IsEnabled()
    {
        try { return CommandRunner.Run(Schtasks, ["/Query", "/TN", Name], 15000).ExitCode == 0; }
        catch (Exception) { return false; }
    }

    /// <summary>Devuelve null si salió bien, o el error.</summary>
    public static string? Set(bool on, string exePath)
    {
        if (!on) { var d = CommandRunner.Run(Schtasks, ["/Delete", "/TN", Name, "/F"], 15000); return d.ExitCode == 0 ? null : d.Output.Trim(); }
        // Con PowerShell para que arranque también con batería y no se pare a las 72 h (lo que hace schtasks por defecto).
        string exe = exePath.Replace("'", "''");
        var r = CommandRunner.PowerShell(
            $"$a=New-ScheduledTaskAction -Execute '{exe}' -Argument '--minimized'; " +
            "$t=New-ScheduledTaskTrigger -AtLogOn -User $env:USERNAME; " +
            "$p=New-ScheduledTaskPrincipal -UserId $env:USERNAME -RunLevel Highest -LogonType Interactive; " +
            "$s=New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit ([TimeSpan]::Zero) -MultipleInstances IgnoreNew; " +
            $"Register-ScheduledTask -TaskName '{Name}' -Action $a -Trigger $t -Principal $p -Settings $s -Force -ErrorAction Stop | Out-Null");
        if (r.ExitCode == 0) return null;
        // Windows sin el módulo de tareas (algunos modificados): schtasks clásico.
        var f = CommandRunner.Run(Schtasks, ["/Create", "/TN", Name, "/TR", $"\"{exePath}\" --minimized", "/SC", "ONLOGON", "/RL", "HIGHEST", "/F"], 15000);
        return f.ExitCode == 0 ? null : f.Output.Trim();
    }
}
