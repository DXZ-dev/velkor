using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using Velkor.Core.AdBlock;

namespace Velkor.Windows.AdBlock;

/// <summary>
/// Servidor DNS en 127.0.0.1:53 y [::1]:53 (UDP y TCP). Lo bloqueado se contesta al instante; el resto se pregunta a la
/// DNS de subida y se guarda en caché. Solo escucha en la propia PC: nadie de fuera puede usarlo.
/// </summary>
public sealed class LocalDnsServer(Func<DomainFilter> filter, AdBlockStats stats, Func<string, string?>? whoAsked = null) : IDisposable
{
    private readonly DnsCache _cache = new();
    private readonly List<UdpClient> _udp = [];
    private readonly List<TcpListener> _tcp = [];
    private CancellationTokenSource? _cts;
    private volatile IPEndPoint[] _upstreams = [];

    public DateTime PausedUntilUtc { get; set; }
    public bool Paused => DateTime.UtcNow < PausedUntilUtc;
    public bool Running => _cts is not null;

    /// <summary>DNS a las que se reenvía (nunca a sí mismo).</summary>
    public IReadOnlyList<IPAddress> Upstreams
    {
        get => _upstreams.Select(e => e.Address).ToList();
        set
        {
            _upstreams = value.Where(a => !IPAddress.IsLoopback(a) && !a.Equals(IPAddress.Any) && !a.Equals(IPAddress.IPv6Any))
                .Select(a => new IPEndPoint(a, 53)).ToArray();
            _cache.Clear();
        }
    }

    /// <summary>Arranca. Devuelve null si va bien o el motivo si no (puerto ocupado…).</summary>
    public string? Start()
    {
        if (_cts is not null) return null;
        try
        {
            _udp.Add(new UdpClient(new IPEndPoint(IPAddress.Loopback, 53)));
            var t4 = new TcpListener(IPAddress.Loopback, 53); t4.Start(); _tcp.Add(t4);
        }
        catch (SocketException e)
        {
            Stop();
            return e.SocketErrorCode == SocketError.AccessDenied
                ? "Hace falta abrir Velkor como administrador."
                : "Otro programa ya usa el puerto de DNS (53): suele ser “Conexión compartida a Internet”, Hyper-V/WSL u otro bloqueador.";
        }
        // IPv6 de la propia PC: si está quitado (Windows modificados) se sigue solo con IPv4.
        try
        {
            _udp.Add(new UdpClient(new IPEndPoint(IPAddress.IPv6Loopback, 53)));
            var t6 = new TcpListener(IPAddress.IPv6Loopback, 53); t6.Start(); _tcp.Add(t6);
        }
        catch (SocketException) { }

        foreach (var u in _udp)
        {
            // Sin esto, un cliente que se va provoca un error que corta la escucha UDP en Windows.
            try { u.Client.IOControl(-1744830452 /* SIO_UDP_CONNRESET */, [0, 0, 0, 0], null); } catch (SocketException) { }
        }
        _cts = new CancellationTokenSource();
        foreach (var u in _udp) _ = UdpLoopAsync(u, _cts.Token);
        foreach (var t in _tcp) _ = TcpLoopAsync(t, _cts.Token);
        return null;
    }

    public void Stop()
    {
        _cts?.Cancel();
        _cts = null;
        foreach (var u in _udp) u.Dispose();
        foreach (var t in _tcp) t.Stop();
        _udp.Clear(); _tcp.Clear();
        _cache.Clear();
    }

    public void ClearCache() => _cache.Clear();

    private async Task UdpLoopAsync(UdpClient u, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            UdpReceiveResult r;
            try { r = await u.ReceiveAsync(ct); }
            catch (OperationCanceledException) { return; }
            catch (ObjectDisposedException) { return; }
            catch (SocketException) { continue; }
            _ = Task.Run(async () =>
            {
                var resp = await AnswerAsync(r.Buffer, ct);
                if (resp is null) return;
                try { await u.SendAsync(resp, r.RemoteEndPoint, ct); }
                catch (Exception e) when (e is SocketException or ObjectDisposedException or OperationCanceledException) { }
            }, ct);
        }
    }

    private async Task TcpLoopAsync(TcpListener l, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient c;
            try { c = await l.AcceptTcpClientAsync(ct); }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException or SocketException) { return; }
            _ = Task.Run(() => ServeTcpAsync(c, ct), ct);
        }
    }

    private async Task ServeTcpAsync(TcpClient c, CancellationToken ct)
    {
        using (c)
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            try
            {
                var s = c.GetStream();
                while (await ReadFramedAsync(s, timeout.Token) is { } q)
                {
                    var resp = await AnswerAsync(q, timeout.Token);
                    if (resp is null) return;
                    await WriteFramedAsync(s, resp, timeout.Token);
                }
            }
            catch (Exception e) when (e is IOException or SocketException or OperationCanceledException or ObjectDisposedException) { }
        }
    }

    /// <summary>La respuesta a una consulta; null si no es una consulta DNS válida (se ignora).</summary>
    public async Task<byte[]?> AnswerAsync(byte[] query, CancellationToken ct)
    {
        if (!DnsWire.TryParseQuery(query, out var q)) return null;
        var decision = Paused ? AdDecision.Allow : filter().Decide(q.Name);
        if (decision == AdDecision.Canary) { stats.Record(q.Name, blocked: false); return DnsWire.Error(query, q, DnsWire.NxDomain); }
        if (decision == AdDecision.Block)
        {
            stats.Record(q.Name, blocked: true, whoAsked?.Invoke(q.Name));
            return DnsWire.Blocked(query, q);
        }
        stats.Record(q.Name, blocked: false);

        string key = $"{q.Name}|{q.Type}|{q.Class}";
        if (_cache.Get(key, DateTime.UtcNow) is { } cached) return DnsWire.WithId(cached, q.Id);

        var resp = await ForwardAsync(query, ct);
        if (resp is null) return DnsWire.Error(query, q, DnsWire.ServFail);
        int rcode = resp[3] & 0x0F;
        if (rcode is 0 or 3) _cache.Put(key, resp, DnsWire.MinTtl(resp) ?? (rcode == 3 ? 60u : 30u), DateTime.UtcNow);
        return resp;
    }

    private async Task<byte[]?> ForwardAsync(byte[] query, CancellationToken ct)
    {
        foreach (var up in _upstreams)
        {
            try
            {
                using var udp = new UdpClient(up.AddressFamily);
                using var t = CancellationTokenSource.CreateLinkedTokenSource(ct);
                t.CancelAfter(TimeSpan.FromSeconds(2));
                await udp.SendAsync(query, up, t.Token);
                while (true)
                {
                    var r = await udp.ReceiveAsync(t.Token);
                    if (r.Buffer.Length < 12 || r.Buffer[0] != query[0] || r.Buffer[1] != query[1]) continue; // no es nuestra
                    if ((r.Buffer[2] & 0x02) != 0) return await ForwardTcpAsync(query, up, ct) ?? r.Buffer; // truncada: por TCP
                    return r.Buffer;
                }
            }
            catch (Exception e) when (e is SocketException or OperationCanceledException && !ct.IsCancellationRequested) { }
        }
        return null;
    }

    private static async Task<byte[]?> ForwardTcpAsync(byte[] query, IPEndPoint up, CancellationToken ct)
    {
        try
        {
            using var t = CancellationTokenSource.CreateLinkedTokenSource(ct);
            t.CancelAfter(TimeSpan.FromSeconds(3));
            using var c = new TcpClient(up.AddressFamily);
            await c.ConnectAsync(up, t.Token);
            var s = c.GetStream();
            await WriteFramedAsync(s, query, t.Token);
            return await ReadFramedAsync(s, t.Token);
        }
        catch (Exception e) when (e is SocketException or IOException or OperationCanceledException) { return null; }
    }

    private static async Task<byte[]?> ReadFramedAsync(Stream s, CancellationToken ct)
    {
        var len = new byte[2];
        if (!await ReadExactAsync(s, len, ct)) return null;
        var msg = new byte[BinaryPrimitives.ReadUInt16BigEndian(len)];
        return msg.Length > 0 && await ReadExactAsync(s, msg, ct) ? msg : null;
    }

    private static async Task<bool> ReadExactAsync(Stream s, byte[] buf, CancellationToken ct)
    {
        int read = 0;
        while (read < buf.Length)
        {
            int n = await s.ReadAsync(buf.AsMemory(read), ct);
            if (n == 0) return false;
            read += n;
        }
        return true;
    }

    private static async Task WriteFramedAsync(Stream s, byte[] msg, CancellationToken ct)
    {
        var frame = new byte[msg.Length + 2];
        BinaryPrimitives.WriteUInt16BigEndian(frame, (ushort)msg.Length);
        msg.CopyTo(frame, 2);
        await s.WriteAsync(frame, ct);
    }

    public void Dispose() => Stop();
}
