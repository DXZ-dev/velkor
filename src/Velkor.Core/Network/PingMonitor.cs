using System.Net;

namespace Velkor.Core.Network;

/// <summary>Mide el ping cada segundo y publica las estadísticas de los últimos 60 s.</summary>
public sealed class PingMonitor(IPinger pinger, TimeProvider time)
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan WindowLength = TimeSpan.FromSeconds(60);

    private PingWindow _window = new(WindowLength);
    private IPAddress? _target;

    public event Action<PingStats>? Updated;
    public PingStats Stats => _window.Stats;
    public IReadOnlyCollection<PingSample> Samples => _window.Samples;
    public IPAddress? Target => _target;

    public async Task TickAsync(IPAddress target, CancellationToken ct)
    {
        if (!target.Equals(_target))
        {
            _target = target;
            _window = new PingWindow(WindowLength);
        }
        int? ms = await pinger.PingAsync(target, ct).ConfigureAwait(false);
        _window.Add(new PingSample(time.GetUtcNow(), ms));
        Updated?.Invoke(_window.Stats);
    }

    /// <summary>Bucle: un ping por segundo al destino que devuelva <paramref name="target"/>.</summary>
    public async Task RunAsync(Func<IPAddress> target, CancellationToken ct)
    {
        using var timer = new PeriodicTimer(Interval, time);
        do
        {
            try { await TickAsync(target(), ct).ConfigureAwait(false); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
        }
        while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false));
    }
}
