using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Diagnostics.Tracing.Session;

namespace Velkor.Windows.AdBlock;

/// <summary>
/// Qué programa pidió cada nombre: el cliente DNS de Windows lo anota por ETW (Microsoft-Windows-DNS-Client) con el
/// proceso que preguntó. Solo se lee ese registro de Windows, no se toca ningún programa. Si ETW no está, devuelve null.
/// </summary>
public sealed class DnsClientWatcher : IDisposable
{
    private static readonly Guid Provider = new("1C95126E-7EEA-49A9-A3FE-A378B03DDB4D");
    private readonly ConcurrentDictionary<string, (int Pid, DateTime When)> _recent = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<int, string> _names = new();
    private TraceEventSession? _session;

    public bool Start()
    {
        if (_session is not null) return true;
        try
        {
            var s = new TraceEventSession("VelkorDnsClient") { StopOnDispose = true };
            s.EnableProvider(Provider);
            s.Source.Dynamic.All += e =>
            {
                if ((int)e.ID != 3006) return; // consulta iniciada: trae el nombre y el proceso
                if (e.PayloadByName("QueryName") is string name && e.ProcessID > 0)
                {
                    _recent[name.TrimEnd('.')] = (e.ProcessID, DateTime.UtcNow);
                    if (_recent.Count > 5000) Prune();
                }
            };
            new Thread(() => { try { s.Source.Process(); } catch (Exception) { } }) { IsBackground = true, Name = "Velkor DNS ETW" }.Start();
            _session = s;
            return true;
        }
        catch (Exception) { return false; }
    }

    /// <summary>El programa que pidió ese nombre en los últimos 10 s, o null.</summary>
    public string? WhoAsked(string name)
    {
        if (!_recent.TryGetValue(name, out var r) || DateTime.UtcNow - r.When > TimeSpan.FromSeconds(10)) return null;
        return _names.GetOrAdd(r.Pid, pid =>
        {
            try { using var p = Process.GetProcessById(pid); return p.ProcessName; }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return "desconocido"; }
        }) is var n && n != "desconocido" ? n : null;
    }

    private void Prune()
    {
        var cutoff = DateTime.UtcNow.AddSeconds(-30);
        foreach (var kv in _recent) if (kv.Value.When < cutoff) _recent.TryRemove(kv.Key, out _);
        if (_names.Count > 500) _names.Clear();
    }

    public void Dispose()
    {
        _session?.Dispose();
        _session = null;
    }
}
