using System.ServiceProcess;
using System.Text.Json;
using Velkor.Core.Journal;

namespace Velkor.Windows.Changes;

/// <summary>
/// Frena las descargas mientras juegas: limita a ~1 Mb/s a los programas de descargas con
/// políticas QoS de Windows (no en Home) y pausa la Optimización de entrega.
/// </summary>
public sealed class DownloadThrottleChange(bool useQos) : IChange
{
    public static readonly string[] Downloaders =
        ["steam.exe", "steamwebhelper.exe", "EpicGamesLauncher.exe", "EpicWebHelper.exe", "Battle.net.exe",
         "Agent.exe", "EADesktop.exe", "upc.exe", "OneDrive.exe", "RiotClientServices.exe"];
    private const string Prefix = "Velkor_";

    private sealed record State(bool DoSvcWasRunning);

    public string Kind => "downloads";
    public string Params => useQos ? "qos" : "noqos";
    public string Group => "Modo Juego";
    public string Description => "Descargas y actualizaciones en pausa";

    public ChangeState Capture() => new(JsonSerializer.Serialize(new State(IsRunning("DoSvc"))));

    public void Apply()
    {
        if (useQos)
        {
            string apps = string.Join(",", Downloaders.Select(d => $"'{d}'"));
            var r = CommandRunner.PowerShell(
                $"foreach($a in @({apps})){{ Remove-NetQosPolicy -Name ('{Prefix}'+$a) -Confirm:$false -ErrorAction SilentlyContinue; " +
                $"New-NetQosPolicy -Name ('{Prefix}'+$a) -AppPathNameMatchCondition $a -ThrottleRateActionBitsPerSecond 1MB -PolicyStore ActiveStore -ErrorAction Stop | Out-Null }}");
            if (r.ExitCode != 0) throw new ChangeNotSupportedException("Tu Windows no permite limitar las descargas por programa");
        }
        Stop("DoSvc");
    }

    public void Revert(ChangeState before)
    {
        if (useQos)
            CommandRunner.PowerShell($"Get-NetQosPolicy -PolicyStore ActiveStore -ErrorAction SilentlyContinue | Where-Object {{ $_.Name -like '{Prefix}*' }} | Remove-NetQosPolicy -PolicyStore ActiveStore -Confirm:$false");
        var s = JsonSerializer.Deserialize<State>(before.Json);
        if (s?.DoSvcWasRunning == true) StartService("DoSvc");
    }

    private static bool IsRunning(string name)
    {
        try { using var sc = new ServiceController(name); return sc.Status == ServiceControllerStatus.Running; }
        catch (InvalidOperationException) { return false; }
    }

    private static void Stop(string name)
    {
        try
        {
            using var sc = new ServiceController(name);
            if (sc.Status == ServiceControllerStatus.Running && sc.CanStop)
            {
                sc.Stop();
                sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(10));
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ServiceProcess.TimeoutException) { }
    }

    private static void StartService(string name)
    {
        try { using var sc = new ServiceController(name); if (sc.Status == ServiceControllerStatus.Stopped) sc.Start(); }
        catch (InvalidOperationException) { }
    }
}
