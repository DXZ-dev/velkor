using System.Net;
using Velkor.Core.Network;

namespace Velkor.Tests;

public sealed class FakePinger(params int?[] results) : IPinger
{
    private int _i;
    public Task<int?> PingAsync(IPAddress ip, CancellationToken ct) => Task.FromResult(results[_i++ % results.Length]);
}

public sealed class ManualTime : TimeProvider
{
    public DateTimeOffset Now = new(2026, 12, 13, 20, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => Now;
}

public class PingMonitorTests
{
    [Fact]
    public async Task Tick_EmitsUpdatedStats()
    {
        var time = new ManualTime();
        var m = new PingMonitor(new FakePinger(20, 30), time);
        var got = new List<PingStats>();
        m.Updated += got.Add;
        await m.TickAsync(IPAddress.Loopback, default);
        time.Now = time.Now.AddSeconds(1);
        await m.TickAsync(IPAddress.Loopback, default);
        Assert.Equal(2, got.Count);
        Assert.Equal(30, got[^1].CurrentMs);
        Assert.Equal(10, got[^1].JitterMs);
    }

    [Fact]
    public async Task NullPings_AfterFirstAnswer_ProduceLossNotSpikes()
    {
        var time = new ManualTime();
        var m = new PingMonitor(new FakePinger(30, null, null, null, null), time);
        for (int i = 0; i < 5; i++) { await m.TickAsync(IPAddress.Loopback, default); time.Now = time.Now.AddSeconds(1); }
        Assert.Equal(80.0, m.Stats.LossPercent);
        Assert.Equal(0, m.Stats.Spikes);
        Assert.Null(m.Stats.CurrentMs);
    }

    [Fact]
    public async Task ChangingTarget_ResetsWindow()
    {
        var time = new ManualTime();
        var m = new PingMonitor(new FakePinger(200), time);
        await m.TickAsync(IPAddress.Loopback, default);
        time.Now = time.Now.AddSeconds(1);
        await m.TickAsync(IPAddress.Parse("1.1.1.1"), default);
        Assert.Single(m.Samples);
    }
}
