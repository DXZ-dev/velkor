using Velkor.Core.Games;
using Velkor.Core.Network;
using Velkor.Core.Sessions;

namespace Velkor.Tests;

public sealed class MemorySessionStore : ISessionStore
{
    public List<GameSession> Saved = [];
    public void Add(GameSession s) => Saved.Add(s);
    public IReadOnlyList<GameSession> Recent(int count) => Saved.TakeLast(count).ToList();
}

public class SessionRecorderTests
{
    private static readonly GameEntry Fn = new("fortnite", "Fortnite", ["f.exe"], "Epic");

    [Fact]
    public void Stop_ComputesAverageIgnoringNoData()
    {
        var time = new ManualTime();
        var store = new MemorySessionStore();
        var r = new SessionRecorder(store, time);
        r.Start(Fn, "Wi-Fi");
        r.Observe(new PingSample(time.Now, 20), 20);
        r.Observe(new PingSample(time.Now, null), 20);
        r.Observe(new PingSample(time.Now, 40), 20);
        time.Now = time.Now.AddMinutes(30);
        var s = r.Stop()!;
        Assert.Equal(30, s.AvgPingMs);
        Assert.Equal(33.3, s.LossPercent);
        Assert.Equal(TimeSpan.FromMinutes(30), s.End - s.Start);
        Assert.Equal("Wi-Fi", s.Connection);
        Assert.Single(store.Saved);
    }

    [Fact]
    public void Spikes_AreCountedOncePerSample()
    {
        var time = new ManualTime();
        var r = new SessionRecorder(new MemorySessionStore(), time);
        r.Start(Fn, "Ethernet");
        r.Observe(new PingSample(time.Now, 120), 20);
        r.Observe(new PingSample(time.Now, 20), 20);
        r.Observe(new PingSample(time.Now, 95), 20);
        Assert.Equal(2, r.Stop()!.Spikes);
    }

    [Fact]
    public void Stop_WithoutStart_ReturnsNull() =>
        Assert.Null(new SessionRecorder(new MemorySessionStore(), new ManualTime()).Stop());

    [Fact]
    public void AllNoData_AverageIsNull()
    {
        var time = new ManualTime();
        var r = new SessionRecorder(new MemorySessionStore(), time);
        r.Start(Fn, "Wi-Fi");
        r.Observe(new PingSample(time.Now, null), null);
        Assert.Null(r.Stop()!.AvgPingMs);
    }

    [Fact]
    public void JsonStore_KeepsRecentSessions()
    {
        var dir = Directory.CreateTempSubdirectory();
        var store = new JsonSessionStore(dir.FullName);
        var t = DateTimeOffset.Now;
        for (int i = 0; i < 3; i++) store.Add(new GameSession("fortnite", t.AddHours(i), t.AddHours(i).AddMinutes(10), 30, i, 0, "Wi-Fi"));
        var back = new JsonSessionStore(dir.FullName).Recent(2);
        Assert.Equal([1, 2], back.Select(s => s.Spikes));
    }
}
