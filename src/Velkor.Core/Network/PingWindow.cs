namespace Velkor.Core.Network;

/// <summary>Ventana deslizante de mediciones (60 s) con ping, jitter, pérdida y picos.</summary>
public sealed class PingWindow(TimeSpan length)
{
    public const int SpikeAbsoluteMs = 80;
    private const int MinSamplesForMedianRule = 5;
    private readonly LinkedList<PingSample> _samples = new();

    public IReadOnlyCollection<PingSample> Samples => _samples;

    public void Add(PingSample sample)
    {
        _samples.AddLast(sample);
        var cutoff = sample.At - length;
        while (_samples.First is { } f && f.Value.At <= cutoff) _samples.RemoveFirst();
        Stats = Compute();
    }

    public PingStats Stats { get; private set; } = PingStats.Empty;

    /// <summary>Un pico: más de 80 ms, o más del doble de la mediana de la ventana.</summary>
    public static bool IsSpike(int ms, int? median, int sampleCount) =>
        ms > SpikeAbsoluteMs || (median is { } m && sampleCount >= MinSamplesForMedianRule && ms > 2 * m);

    private PingStats Compute()
    {
        if (_samples.Count == 0) return PingStats.Empty;
        var ok = _samples.Where(s => s.Ms.HasValue).Select(s => s.Ms!.Value).ToList();
        double loss = Math.Round(100.0 * (_samples.Count - ok.Count) / _samples.Count, 1);
        if (ok.Count == 0) return new PingStats(null, null, null, loss, 0, false);

        var sorted = ok.Order().ToList();
        int median = sorted.Count % 2 == 1
            ? sorted[sorted.Count / 2]
            : (int)Math.Round((sorted[sorted.Count / 2 - 1] + sorted[sorted.Count / 2]) / 2.0);

        int? jitter = null;
        if (ok.Count >= 2)
        {
            double sum = 0;
            for (int i = 1; i < ok.Count; i++) sum += Math.Abs(ok[i] - ok[i - 1]);
            jitter = (int)Math.Round(sum / (ok.Count - 1));
        }

        int spikes = ok.Count(ms => IsSpike(ms, median, ok.Count));
        return new PingStats(_samples.Last!.Value.Ms, median, jitter, loss, spikes, true);
    }
}
