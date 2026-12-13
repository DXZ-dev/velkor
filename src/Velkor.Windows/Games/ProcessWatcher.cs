using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using Velkor.Core.Games;

namespace Velkor.Windows.Games;

/// <summary>
/// Avisa cuando se abre o cierra un programa. Usa eventos WMI; si el Windows no los tiene
/// (Windows modificado) revisa la lista de procesos cada 3 segundos. Solo lee nombres de procesos.
/// </summary>
public sealed class ProcessWatcher(bool useWmi) : IProcessWatcher, IDisposable
{
    private ManagementEventWatcher? _start, _stop;
    private Timer? _poll;
    private HashSet<int> _known = [];

    public event Action<int, string>? Started;
    public event Action<int>? Exited;

    public void Start()
    {
        // Programas que ya estaban abiertos al arrancar Velkor.
        foreach (var p in Snapshot()) Started?.Invoke(p.Key, p.Value);
        _known = Snapshot().Keys.ToHashSet();

        if (useWmi && TryStartWmi()) return;
        _poll = new Timer(_ => Poll(), null, TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(3));
    }

    private bool TryStartWmi()
    {
        try
        {
            _start = new ManagementEventWatcher(new WqlEventQuery("SELECT ProcessID, ProcessName FROM Win32_ProcessStartTrace"));
            _start.EventArrived += (_, e) =>
                Started?.Invoke(Convert.ToInt32(e.NewEvent["ProcessID"]), e.NewEvent["ProcessName"]?.ToString() ?? "");
            _stop = new ManagementEventWatcher(new WqlEventQuery("SELECT ProcessID FROM Win32_ProcessStopTrace"));
            _stop.EventArrived += (_, e) => Exited?.Invoke(Convert.ToInt32(e.NewEvent["ProcessID"]));
            _start.Start();
            _stop.Start();
            return true;
        }
        catch (Exception ex) when (ex is ManagementException or COMException or UnauthorizedAccessException)
        {
            _start?.Dispose(); _stop?.Dispose();
            _start = _stop = null;
            return false;
        }
    }

    private void Poll()
    {
        var now = Snapshot();
        foreach (var (pid, name) in now.Where(p => !_known.Contains(p.Key))) Started?.Invoke(pid, name);
        foreach (var pid in _known.Where(k => !now.ContainsKey(k))) Exited?.Invoke(pid);
        _known = now.Keys.ToHashSet();
    }

    private static Dictionary<int, string> Snapshot()
    {
        var d = new Dictionary<int, string>();
        foreach (var p in Process.GetProcesses())
        {
            using (p) d[p.Id] = p.ProcessName + ".exe";
        }
        return d;
    }

    public void Dispose()
    {
        _start?.Stop(); _start?.Dispose();
        _stop?.Stop(); _stop?.Dispose();
        _poll?.Dispose();
    }
}
