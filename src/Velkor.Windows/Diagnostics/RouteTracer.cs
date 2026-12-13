using System.Net;
using System.Net.NetworkInformation;
using Velkor.Core.Diagnostics;
using Velkor.Core.Journal;
using Velkor.Windows.Changes;

namespace Velkor.Windows.Diagnostics;

/// <summary>Traceroute propio: pings con TTL creciente para ver el camino y luego 30 s de pings a cada salto (como pathping).</summary>
public static class RouteTracer
{
    public const int MaxHops = 30;

    public static async Task<IReadOnlyList<HopStats>> TraceAsync(IPAddress target, TimeSpan duration, IProgress<string>? progress, CancellationToken ct)
    {
        progress?.Report("Buscando el camino hasta el servidor…");
        var route = new List<IPAddress?>();
        using (var p = new Ping())
        {
            for (int ttl = 1; ttl <= MaxHops; ttl++)
            {
                ct.ThrowIfCancellationRequested();
                IPAddress? hop = null;
                bool reached = false;
                for (int attempt = 0; attempt < 2 && hop is null; attempt++)
                {
                    try
                    {
                        var r = await p.SendPingAsync(target, TimeSpan.FromMilliseconds(1000), new byte[32], new PingOptions(ttl, true), ct);
                        if (r.Status is IPStatus.TtlExpired or IPStatus.Success) hop = r.Address;
                        reached = r.Status == IPStatus.Success;
                    }
                    catch (PingException) { }
                }
                route.Add(hop);
                if (reached) break;
            }
        }
        // Si el servidor nunca contestó, el último salto es él aunque sea “*”.
        if (route.Count == 0 || !Equals(route[^1], target))
        {
            while (route.Count > 0 && route[^1] is null) route.RemoveAt(route.Count - 1);
            route.Add(null);
        }

        var samples = route.Select(_ => new List<int?>()).ToArray();
        var end = DateTime.UtcNow + duration;
        while (DateTime.UtcNow < end)
        {
            ct.ThrowIfCancellationRequested();
            int left = (int)Math.Max(0, (end - DateTime.UtcNow).TotalSeconds);
            progress?.Report($"Midiendo {route.Count} saltos · quedan {left} s");
            var tasks = route.Select(async (addr, i) =>
            {
                var a = i == route.Count - 1 && addr is null ? target : addr;
                if (a is null) return (i, (int?)null);
                using var p = new Ping();
                try
                {
                    var r = await p.SendPingAsync(a, TimeSpan.FromMilliseconds(1000), new byte[32], null, ct);
                    return (i, r.Status == IPStatus.Success ? (int?)Math.Max(1, (int)r.RoundtripTime) : null);
                }
                catch (PingException) { return (i, (int?)null); }
            });
            foreach (var (i, ms) in await Task.WhenAll(tasks)) samples[i].Add(ms);
            await Task.Delay(TimeSpan.FromMilliseconds(1000), ct);
        }
        return route.Select((a, i) => new HopStats(i + 1, i == route.Count - 1 ? a ?? (samples[i].Any(s => s is not null) ? target : null) : a, samples[i])).ToList();
    }

    public static WifiInfo? Wifi()
    {
        try
        {
            var r = CommandRunner.Run(Path.Combine(Environment.SystemDirectory, "netsh.exe"), ["wlan", "show", "interfaces"], 10000);
            return r.ExitCode == 0 ? WifiInfo.ParseNetsh(r.Output) : null;
        }
        catch (Exception e) when (e is ChangeNotSupportedException or TimeoutException) { return null; }
    }
}
