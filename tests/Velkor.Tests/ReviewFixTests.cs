using System.Net;
using Velkor.Core.Games;
using Velkor.Core.Journal;
using Velkor.Core.Network;

namespace Velkor.Tests;

/// <summary>Pruebas de los hallazgos importantes de la revisión final.</summary>
public class ReviewFixTests
{
    private sealed class CaptureThrows(Exception ex) : IChange
    {
        public string Kind => "x"; public string Params => ""; public string Group => "g"; public string Description => "d";
        public ChangeState Capture() => throw ex;
        public void Apply() { }
        public void Revert(ChangeState before) { }
    }

    // Hallazgo 4: Capture fuera del try tumbaba la app en Windows modificados.
    [Fact]
    public void Capture_NotSupported_IsReportedAsNotSupported_AndLeavesNothingPending()
    {
        var store = new InMemoryJournalStore();
        var j = new ChangeJournal(store, dryRun: false, rehydrate: (_, _) => null);
        var r = j.Apply(new CaptureThrows(new ChangeNotSupportedException("sin powercfg")), "s");
        Assert.True(r.NotSupported);
        Assert.False(r.Applied);
        Assert.DoesNotContain(store.Records.Values, x => x.State is ChangeRecordState.Pending or ChangeRecordState.Active);
    }

    [Fact]
    public void Capture_OtherError_IsAnError_NotACrash()
    {
        var j = new ChangeJournal(new InMemoryJournalStore(), dryRun: false, rehydrate: (_, _) => null);
        var r = j.Apply(new CaptureThrows(new TimeoutException("powercfg tardó")), "s");
        Assert.False(r.NotSupported);
        Assert.Equal("powercfg tardó", r.Error);
    }

    // Hallazgo 2: energía fija con el Modo Juego activo.
    [Fact]
    public void RevertKind_RevertsOnlyThatKindInThatSession()
    {
        var log = new List<string>();
        var j = new ChangeJournal(new InMemoryJournalStore(), dryRun: false, rehydrate: (_, _) => null);
        var power = new FakeChange("p", log);
        var other = new FakeChange("o", log);
        j.Apply(power, "juego");
        j.Apply(other, "juego");
        j.RevertKind("juego", "fake", "p");
        Assert.Equal(1, power.Value);
        Assert.Equal(2, other.Value);
        j.RevertSession("juego");
        Assert.Equal(1, other.Value);
        Assert.Single(log, l => l == "revert p");
    }

    // Hallazgo 1: el juego se cierra durante los 3 s de espera.
    [Fact]
    public void RunningGames_IsRunning_FalseAfterExit()
    {
        var g = new RunningGames();
        var game = new GameEntry("x", "X", ["x.exe"], "s");
        g.OnStarted(10, game);
        Assert.True(g.IsRunning(10));
        g.OnExited(10);
        Assert.False(g.IsRunning(10));
    }

    // Hallazgo 8: un servidor que nunca respondió no es “pérdida”.
    [Fact]
    public async Task TargetThatNeverAnswered_IsNoData_NotLoss()
    {
        var time = new ManualTime();
        var m = new PingMonitor(new FakePinger(null, null, null, 30, null), time);
        for (int i = 0; i < 3; i++) { await m.TickAsync(IPAddress.Loopback, default); time.Now = time.Now.AddSeconds(1); }
        Assert.Empty(m.Samples);
        Assert.False(m.Stats.HasData);
        Assert.Equal(0, m.Stats.LossPercent);
        Assert.Null(m.LastResult);
        await m.TickAsync(IPAddress.Loopback, default); time.Now = time.Now.AddSeconds(1);
        await m.TickAsync(IPAddress.Loopback, default);
        Assert.Equal(2, m.Samples.Count);
        Assert.Equal(50.0, m.Stats.LossPercent);
    }

    // Hallazgo 5: la UI lee las muestras mientras el hilo de ping las cambia.
    [Fact]
    public async Task Samples_IsASnapshot()
    {
        var time = new ManualTime();
        var m = new PingMonitor(new FakePinger(20), time);
        await m.TickAsync(IPAddress.Loopback, default);
        var snap = m.Samples;
        time.Now = time.Now.AddSeconds(1);
        await m.TickAsync(IPAddress.Loopback, default);
        Assert.Single(snap);
    }

    // Hallazgo 7: un punto de restauración como mucho cada 24 h.
    [Fact]
    public async Task Backup_AtMostOncePerDay()
    {
        var time = new ManualTime();
        var calls = new List<string>();
        var stamp = new MemoryStamp();
        var b = new ThrottledBackup(new FakeBackup(calls), stamp, time);
        var first = await b.CreateAsync("a");
        time.Now = time.Now.AddHours(5);
        var second = await b.CreateAsync("b");
        time.Now = time.Now.AddHours(20);
        await b.CreateAsync("c");
        Assert.Equal(2, calls.Count);
        Assert.True(second.Created);
        Assert.Contains("hoy", second.Message);
    }

    private sealed class MemoryStamp : IBackupStamp
    {
        public DateTimeOffset? Last { get; set; }
    }
}
