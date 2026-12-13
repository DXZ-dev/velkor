namespace Velkor.Core.Network;

/// <summary>Una medición. <see cref="Ms"/> null = sin respuesta.</summary>
public sealed record PingSample(DateTimeOffset At, int? Ms);

public sealed record PingStats(int? CurrentMs, int? MedianMs, int? JitterMs, double LossPercent, int Spikes, bool HasData)
{
    public static readonly PingStats Empty = new(null, null, null, 0, 0, false);
}
