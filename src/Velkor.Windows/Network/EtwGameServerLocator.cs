using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using Microsoft.Diagnostics.Tracing.Parsers;
using Microsoft.Diagnostics.Tracing.Session;
using Velkor.Core.Network;

namespace Velkor.Windows.Network;

/// <summary>
/// Descubre el servidor del juego mirando con ETW (sin tocar el juego) a qué IP pública
/// envía y recibe más datos UDP/TCP el proceso en los últimos 10 s.
/// </summary>
public sealed class EtwGameServerLocator : IGameServerLocator, IDisposable
{
    private static readonly TimeSpan Recent = TimeSpan.FromSeconds(10);
    private readonly ConcurrentDictionary<(int Pid, IPAddress Ip), Traffic> _traffic = new();
    private TraceEventSession? _session;

    private sealed class Traffic { public long Bytes; public DateTime LastSeenUtc; }

    public bool Running => _session is not null;

    public bool Start()
    {
        if (_session is not null) return true;
        try
        {
            var session = new TraceEventSession("VelkorNet") { StopOnDispose = true };
            session.EnableKernelProvider(KernelTraceEventParser.Keywords.NetworkTCPIP);
            var k = session.Source.Kernel;
            k.UdpIpSend += e => Add(e.ProcessID, e.daddr, e.size);
            k.UdpIpRecv += e => Add(e.ProcessID, e.saddr, e.size);
            k.UdpIpSendIPV6 += e => Add(e.ProcessID, e.daddr, e.size);
            k.UdpIpRecvIPV6 += e => Add(e.ProcessID, e.saddr, e.size);
            k.TcpIpSend += e => Add(e.ProcessID, e.daddr, e.size);
            k.TcpIpRecv += e => Add(e.ProcessID, e.saddr, e.size);
            var thread = new Thread(() => { try { session.Source.Process(); } catch (Exception) { } })
            { IsBackground = true, Name = "Velkor ETW" };
            thread.Start();
            _session = session;
            return true;
        }
        catch (Exception)
        {
            return false; // sin ETW (Windows modificado o sin permisos): el ping irá a Internet
        }
    }

    private void Add(int pid, IPAddress ip, int size)
    {
        if (!IsPublic(ip)) return;
        var t = _traffic.GetOrAdd((pid, ip), _ => new Traffic());
        Interlocked.Add(ref t.Bytes, size);
        t.LastSeenUtc = DateTime.UtcNow;
    }

    public IPAddress? FindServer(int processId)
    {
        var cutoff = DateTime.UtcNow - Recent;
        foreach (var key in _traffic.Keys.Where(k => _traffic[k].LastSeenUtc < cutoff - Recent)) _traffic.TryRemove(key, out _);
        return _traffic
            .Where(kv => kv.Key.Pid == processId && kv.Value.LastSeenUtc >= cutoff)
            .OrderByDescending(kv => kv.Value.Bytes)
            .Select(kv => kv.Key.Ip)
            .FirstOrDefault();
    }

    public static bool IsPublic(IPAddress ip)
    {
        if (IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any)) return false;
        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
            return !(ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6Multicast || ip.IsIPv6UniqueLocal);
        var b = ip.GetAddressBytes();
        return !(b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168)
                 || (b[0] == 169 && b[1] == 254) || b[0] >= 224 || (b[0] == 100 && b[1] is >= 64 and <= 127));
    }

    public void Dispose()
    {
        _session?.Dispose();
        _session = null;
    }
}
