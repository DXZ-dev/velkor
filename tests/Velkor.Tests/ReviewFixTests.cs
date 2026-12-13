using System.Net;
using Velkor.Core.GameMode;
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

public class PersistentSessionTests
{
    [Fact]
    public void Startup_KeepsPersistentSessions_RevertsGameSessions()
    {
        var store = new InMemoryJournalStore();
        var j1 = new ChangeJournal(store, false, (_, _) => null);
        var dns = new FakeChange("dns"); var game = new FakeChange("game");
        j1.Apply(dns, "persistente:dns");
        j1.Apply(game, "20261213-juego");
        var revived = new List<string>();
        var j2 = new ChangeJournal(store, false, (k, p) => { revived.Add(p); return new FakeChange(p); });
        int n = j2.RevertPendingOnStartup(ChangeJournal.IsPersistentSession);
        Assert.Equal(1, n);
        Assert.Equal(["game"], revived);
        Assert.Contains(j2.History, h => h.SessionId == "persistente:dns" && h.State == ChangeRecordState.Active);
    }

    [Fact]
    public void ActiveIn_ListsActiveRecordsOfASession()
    {
        var j = new ChangeJournal(new InMemoryJournalStore(), false, (_, _) => null);
        j.Apply(new FakeChange("a"), "persistente:red");
        j.Apply(new FakeChange("b"), "persistente:red");
        j.RevertKind("persistente:red", "fake", "a");
        Assert.Equal(["b"], j.ActiveIn("persistente:red").Select(r => r.Params));
    }
}

public class PrefsTests
{
    [Fact]
    public void OldSettingsFile_WithoutPrefs_LoadsDefaults()
    {
        string dir = Path.Combine(Path.GetTempPath(), "velkor-prefs-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "settings.json");
        var old = AppSettings.Default with { Prefs = null };
        new JsonSettingsStore(path).Save(old);
        File.WriteAllText(path, File.ReadAllText(path).Replace("\"Prefs\": null", "\"X\": 1"));
        var loaded = new JsonSettingsStore(path).Load();
        Assert.NotNull(loaded.Prefs);
        Assert.Null(loaded.P.DnsLastChange);
        Assert.True(loaded.P.CloseToTray);
    }
}

public class FinalReviewFixTests
{
    [Fact]
    public void DryRun_RevertSession_NeverTouchesRealChanges()
    {
        var log = new List<string>();
        var j = new ChangeJournal(new InMemoryJournalStore(), false, (_, _) => null);
        var real = new FakeChange("dns", log);
        j.Apply(real, "persistente:dns");
        j.DryRun = true;
        var errors = j.RevertSession("persistente:dns");
        Assert.Empty(errors);
        Assert.True(real.Applied);
        Assert.DoesNotContain("revert dns", log);
        Assert.Single(j.ActiveIn("persistente:dns"));
    }

    [Fact]
    public void DryRun_RevertAllAndKind_OnlyClearSimulated()
    {
        var j = new ChangeJournal(new InMemoryJournalStore(), false, (_, _) => null);
        var real = new FakeChange("a");
        j.Apply(real, "s");
        j.DryRun = true;
        j.Apply(new FakeChange("b"), "s");
        j.RevertKind("s", "fake");
        j.RevertAll();
        Assert.True(real.Applied);
        Assert.Equal("a", Assert.Single(j.ActiveIn("s")).Params);
    }

    [Fact]
    public void Startup_StillRevertsRealLeftovers_EvenInDryRun()
    {
        var store = new InMemoryJournalStore();
        var real = new FakeChange("a");
        new ChangeJournal(store, false, (_, _) => null).Apply(real, "juego-1");
        var j2 = new ChangeJournal(store, true, (_, _) => real);
        Assert.Equal(1, j2.RevertPendingOnStartup(ChangeJournal.IsPersistentSession));
        Assert.False(real.Applied);
    }

    [Fact]
    public void DiscardSimulated_ClearsOnlySimulated()
    {
        var j = new ChangeJournal(new InMemoryJournalStore(), false, (_, _) => null);
        j.Apply(new FakeChange("real"), "persistente:windows");
        j.DryRun = true;
        j.Apply(new FakeChange("sim"), "persistente:windows");
        Assert.Equal(1, j.DiscardSimulated());
        Assert.Equal("real", Assert.Single(j.ActiveIn("persistente:windows")).Params);
    }

    [Fact]
    public void TempCleanup_SkipsRecentFiles()
    {
        foreach (var id in new[] { "user-temp", "win-temp", "wu-download" })
            Assert.True(Velkor.Core.Cleanup.CleanupCatalog.Items.Single(i => i.Id == id).MinAgeHours >= 24, id);
    }
}
