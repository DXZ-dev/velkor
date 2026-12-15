using System.Diagnostics;
using System.Net;
using Velkor.Core.Network;

namespace Velkor.Windows.Network;

public enum BloatStage { Idle, Download, Upload, Done }
public sealed record BloatProgress(BloatStage Stage, double Fraction, int? LastPingMs, double? Mbps);

/// <summary>
/// Prueba de bufferbloat: 5 s de ping en reposo, 10 s bajando a tope y 10 s subiendo a tope (servidores de prueba de
/// velocidad de Cloudflare), con ping cada 200 ms todo el rato. No cambia nada del sistema.
/// </summary>
public sealed class BufferbloatTest(IPinger? pinger = null)
{
    // Nunca al mismo proveedor que la carga (Cloudflare): mientras le descargas, deja de contestar pings y parece pérdida.
    public static readonly IPAddress[] Targets = [IPAddress.Parse("8.8.8.8"), IPAddress.Parse("9.9.9.9")];
    private readonly IPinger _pinger = pinger ?? new AlternatingIcmp();
    private int _turn;
    private const string DownUrl = "https://speed.cloudflare.com/__down?bytes=50000000";
    private const string UpUrl = "https://speed.cloudflare.com/__up";
    private static readonly TimeSpan IdleTime = TimeSpan.FromSeconds(5), LoadTime = TimeSpan.FromSeconds(10);
    private static readonly HttpClient Http = MakeClient();

    private static HttpClient MakeClient()
    {
        var c = new HttpClient(new SocketsHttpHandler { MaxConnectionsPerServer = 16 }) { Timeout = Timeout.InfiniteTimeSpan };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Velkor-Bufferbloat/1.0");
        return c;
    }

    public async Task<BufferbloatResult> RunAsync(IProgress<BloatProgress> progress, CancellationToken ct)
    {
        var idle = await PingFor(IdleTime, BloatStage.Idle, () => null, progress, ct);
        var down = await LoadedAsync(BloatStage.Download, DownloadAsync, progress, ct);
        var up = await LoadedAsync(BloatStage.Upload, UploadAsync, progress, ct);
        progress.Report(new(BloatStage.Done, 1, null, null));
        return Bufferbloat.Analyze(idle, down, up);
    }

    private async Task<LoadedPhase> LoadedAsync(BloatStage stage, Func<Counter, CancellationToken, Task> load,
        IProgress<BloatProgress> progress, CancellationToken ct)
    {
        var counter = new Counter();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var sw = Stopwatch.StartNew();
        var workers = Enumerable.Range(0, stage == BloatStage.Download ? 6 : 4).Select(_ => load(counter, stop.Token)).ToArray();
        // 1 s para que la conexión se llene antes de contar pings.
        await Task.Delay(1000, ct);
        long bytesAtStart = counter.Bytes;
        var startClock = sw.Elapsed;
        double? Mbps() => (sw.Elapsed - startClock).TotalSeconds is var s && s > 0.5 ? (counter.Bytes - bytesAtStart) * 8 / s / 1e6 : null;
        var pings = await PingFor(LoadTime, stage, Mbps, progress, ct);
        double? mbps = Mbps();
        stop.Cancel();
        try { await Task.WhenAll(workers); } catch (Exception) { /* cortar las descargas a propósito lanza errores */ }
        if (counter.Errors > 0 && counter.Bytes == 0)
            throw new InvalidOperationException("No se pudo conectar con el servidor de prueba (speed.cloudflare.com): " + counter.LastError);
        return new LoadedPhase(pings, mbps is > 0 ? Math.Round(mbps.Value, 1) : null);
    }

    /// <summary>Un ping cada 200 ms sin esperar al anterior: un ping perdido (2 s) no deja huecos en la medición.</summary>
    private async Task<List<int?>> PingFor(TimeSpan time, BloatStage stage, Func<double?> mbps, IProgress<BloatProgress> progress, CancellationToken ct)
    {
        var pending = new List<Task<int?>>();
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < time)
        {
            var target = Targets[_turn++ % Targets.Length];
            var ping = _pinger.PingAsync(target, ct);
            pending.Add(ping);
            _ = ping.ContinueWith(t => progress.Report(new(stage, Math.Min(1, sw.Elapsed / time),
                t.IsCompletedSuccessfully ? t.Result : null, mbps())), TaskScheduler.Default);
            await Task.Delay(200, ct);
        }
        var results = await Task.WhenAll(pending);
        return [.. results];
    }

    private static async Task DownloadAsync(Counter c, CancellationToken ct)
    {
        var buf = new byte[64 * 1024];
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var resp = await Http.GetAsync(DownUrl, HttpCompletionOption.ResponseHeadersRead, ct);
                resp.EnsureSuccessStatusCode();
                await using var s = await resp.Content.ReadAsStreamAsync(ct);
                int n;
                while ((n = await s.ReadAsync(buf, ct)) > 0) c.Add(n);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception e) { c.Error(e); await Task.Delay(300, CancellationToken.None); }
        }
    }

    private static async Task UploadAsync(Counter c, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var content = new StreamContent(new UploadStream(c, 25_000_000));
                content.Headers.ContentLength = 25_000_000;
                using var resp = await Http.PostAsync(UpUrl, content, ct);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception e) { c.Error(e); await Task.Delay(300, CancellationToken.None); }
        }
    }

    /// <summary>Ping puro con 2 s de margen: con la línea llena una respuesta lenta sigue siendo dato, no pérdida.</summary>
    private sealed class AlternatingIcmp : IPinger
    {
        public async Task<int?> PingAsync(IPAddress ip, CancellationToken ct)
        {
            try
            {
                using var p = new System.Net.NetworkInformation.Ping();
                var r = await p.SendPingAsync(ip, 2000);
                return r.Status == System.Net.NetworkInformation.IPStatus.Success ? (int)Math.Max(1, r.RoundtripTime) : null;
            }
            catch (System.Net.NetworkInformation.PingException) { return null; }
        }
    }

    public sealed class Counter
    {
        private long _bytes, _errors;
        public long Bytes => Interlocked.Read(ref _bytes);
        public long Errors => Interlocked.Read(ref _errors);
        public void Add(long n) => Interlocked.Add(ref _bytes, n);
        public string? LastError { get; private set; }
        public void Error(Exception e) { Interlocked.Increment(ref _errors); LastError = e.Message; }
    }

    /// <summary>Datos de relleno que se van contando a medida que salen hacia el servidor.</summary>
    private sealed class UploadStream(Counter counter, long length) : Stream
    {
        private static readonly byte[] Junk = MakeJunk();
        private long _pos;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => length;
        public override long Position { get => _pos; set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count)
        {
            int n = (int)Math.Min(Math.Min(count, Junk.Length), length - _pos);
            if (n <= 0) return 0;
            Buffer.BlockCopy(Junk, 0, buffer, offset, n);
            _pos += n;
            counter.Add(n);
            return n;
        }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        private static byte[] MakeJunk() { var b = new byte[64 * 1024]; Random.Shared.NextBytes(b); return b; }
    }
}
