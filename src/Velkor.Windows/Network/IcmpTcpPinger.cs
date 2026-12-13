using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Velkor.Core.Network;

namespace Velkor.Windows.Network;

/// <summary>
/// Ping ICMP. Si un destino no responde a ICMP 3 veces seguidas (muchos servidores de juegos
/// lo bloquean), prueba a medir la conexión TCP al puerto 443. Si nada responde: null ("sin datos").
/// </summary>
public sealed class IcmpTcpPinger : IPinger
{
    private const int TimeoutMs = 1000;
    private readonly ConcurrentDictionary<IPAddress, int> _icmpFailures = new();

    public async Task<int?> PingAsync(IPAddress ip, CancellationToken ct)
    {
        int failures = _icmpFailures.GetValueOrDefault(ip);
        if (failures < 3)
        {
            int? icmp = await IcmpAsync(ip).ConfigureAwait(false);
            if (icmp.HasValue) { _icmpFailures[ip] = 0; return icmp; }
            _icmpFailures[ip] = failures + 1;
            return null;
        }
        int? tcp = await TcpAsync(ip, ct).ConfigureAwait(false);
        if (tcp is null && failures++ % 30 == 0) _icmpFailures[ip] = 0; // reintenta ICMP de vez en cuando
        else _icmpFailures[ip] = failures;
        return tcp;
    }

    private static async Task<int?> IcmpAsync(IPAddress ip)
    {
        try
        {
            using var p = new Ping();
            var r = await p.SendPingAsync(ip, TimeoutMs).ConfigureAwait(false);
            return r.Status == IPStatus.Success ? (int)Math.Max(1, r.RoundtripTime) : null;
        }
        catch (PingException) { return null; }
    }

    private static async Task<int?> TcpAsync(IPAddress ip, CancellationToken ct)
    {
        using var s = new Socket(ip.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeoutMs);
        var sw = Stopwatch.StartNew();
        try
        {
            await s.ConnectAsync(new IPEndPoint(ip, 443), cts.Token).ConfigureAwait(false);
            return (int)Math.Max(1, sw.ElapsedMilliseconds);
        }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException) { return null; }
    }
}
