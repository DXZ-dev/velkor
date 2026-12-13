using System.Diagnostics;
using System.Text;
using Velkor.Core.Journal;

namespace Velkor.Windows.Changes;

/// <summary>Ejecuta herramientas oficiales de Windows (powercfg, powershell, sc) sin ventana.</summary>
public static class CommandRunner
{
    public sealed record Result(int ExitCode, string Output);

    public static Result Run(string exe, IEnumerable<string> args, int timeoutMs = 30000)
    {
        var psi = new ProcessStartInfo(exe, args)
        {
            CreateNoWindow = true, UseShellExecute = false,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        try
        {
            using var p = Process.Start(psi) ?? throw new ChangeNotSupportedException($"No se pudo abrir {exe}");
            var outTask = p.StandardOutput.ReadToEndAsync();
            var errTask = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(timeoutMs))
            {
                try { p.Kill(true); } catch (InvalidOperationException) { }
                throw new TimeoutException($"{exe} tardó demasiado");
            }
            return new Result(p.ExitCode, outTask.Result + errTask.Result);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            throw new ChangeNotSupportedException($"{Path.GetFileNameWithoutExtension(exe)} no está en tu Windows");
        }
    }

    public static Result PowerShell(string script, int timeoutMs = 60000) =>
        Run(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
            ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", script], timeoutMs);
}
