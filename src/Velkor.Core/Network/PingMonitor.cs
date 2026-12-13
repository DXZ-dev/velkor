using System.Net;

namespace Velkor.Core.Network;

/// <summary>Mide el ping cada segundo y publica las estadísticas de los últimos 60 s.</summary>
public sealed class PingMonitor(IPinger pinger, TimeProvider time)
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan WindowLength = TimeSpan.FromSeconds(60);

    private PingWindow _window = new(WindowLength);
    private IPAddress? _target;
    private bool _answered;
    private readonly object _sync = new();

    public event Action<PingStats>? Updated;
    public PingStats Stats { get { lock (_sync) return _window.Stats; } }

    /// <summary>Copia de las muestras: se puede leer desde la UI mientras el hilo de ping sigue midiendo.</summary>
    public IReadOnlyList<PingSample> Samples { get { lock (_sync) return _window.Samples.ToArray(); } }

    public IPAddress? Target => _target;

    /// <summary>Resultado crudo del último ping (también cuando el destino aún no ha respondido nunca).</summary>
    public int? LastResult { get; private set; }

    public async Task TickAsync(IPAddress target, CancellationToken ct)
    {
        lock (_sync)
        {
            if (!target.Equals(_target))
            {
                _target = target;
                _answered = false;
                _window = new PingWindow(WindowLength);
            }
        }
        int? ms = await pinger.PingAsync(target, ct).ConfigureAwait(false);
        LastResult = ms;
        PingStats stats;
        lock (_sync)
        {
            // Un destino que nunca ha respondido (ping bloqueado) es “sin datos”, no pérdida.
            if (ms is not null) _answered = true;
            if (_answered) _window.Add(new PingSample(time.GetUtcNow(), ms));
            stats = _window.Stats;
        }
        Updated?.Invoke(stats);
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
