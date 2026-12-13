using Velkor.Core.Network;

namespace Velkor.Tests;

public class PingWindowTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 13, 20, 0, 0, TimeSpan.Zero);

    private static PingWindow With(params int?[] ms)
    {
        var w = new PingWindow(TimeSpan.FromSeconds(60));
        for (int i = 0; i < ms.Length; i++) w.Add(new PingSample(T0.AddSeconds(i), ms[i]));
        return w;
    }

    [Fact]
    public void Jitter_IsMeanAbsDiffOfConsecutive() => Assert.Equal(10, With(20, 30, 20).Stats.JitterMs);

    [Fact]
    public void Loss_CountsNulls() => Assert.Equal(25.0, With(20, null, 20, 20).Stats.LossPercent);

    [Fact]
    public void Spike_Over80ms() => Assert.Equal(1, With(20, 20, 95).Stats.Spikes);

    [Fact]
    public void Spike_Over2xMedian() => Assert.Equal(1, With(20, 20, 20, 20, 45).Stats.Spikes);

    [Fact]
    public void Below2xMedian_IsNotSpike() => Assert.Equal(0, With(20, 20, 20, 20, 39).Stats.Spikes);

    [Fact]
    public void AllTimeouts_ReportsNoData()
    {
        var s = With(null, null, null).Stats;
        Assert.False(s.HasData);
        Assert.Null(s.CurrentMs);
        Assert.Null(s.MedianMs);
        Assert.Equal(0, s.Spikes);
        Assert.Equal(100.0, s.LossPercent);
    }

    [Fact]
    public void OldSamples_FallOutOfWindow()
    {
        var w = new PingWindow(TimeSpan.FromSeconds(60));
        w.Add(new PingSample(T0, 200));
        w.Add(new PingSample(T0.AddSeconds(61), 20));
        Assert.Equal(0, w.Stats.Spikes);
        Assert.Equal(20, w.Stats.MedianMs);
    }

    [Fact]
    public void Current_IsLastSample_EvenWhenNull()
    {
        var s = With(20, null).Stats;
        Assert.Null(s.CurrentMs);
        Assert.True(s.HasData);
    }

    [Fact]
    public void Samples_ExposeWindowForChart() => Assert.Equal(3, With(1, 2, 3).Samples.Count);
}
