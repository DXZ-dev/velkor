using System.Runtime.InteropServices;
using Velkor.Core.Capabilities;
using Velkor.Core.Games;
using Velkor.Core.GameMode;
using Velkor.Core.Hardware;
using Velkor.Core.Journal;

namespace Velkor.Tests;

public sealed class FakeBackup(List<string> log) : IBackupService
{
    public Task<BackupResult> CreateAsync(string label, CancellationToken ct = default)
    {
        log.Add("backup");
        return Task.FromResult(new BackupResult(true, "Punto de restauración", "ok"));
    }
}

public sealed class FakeProbe : IActivationProbe
{
    public Func<ProbeKind, CancellationToken, Task>? OnProbe;
    public async Task<ProbeResult> ProbeAsync(ProbeKind kind, GameEntry? game, int? pid, CancellationToken ct)
    {
        if (OnProbe is not null) await OnProbe(kind, ct);
        return new ProbeResult(StepState.Done, "ok " + kind);
    }
}

public sealed class FakeFactory(params PlannedChange[] planned) : IChangeFactory
{
    public IReadOnlyList<PlannedChange> Build(GameModeContext ctx) => planned;
}

public sealed class UnsupportedChange : IChange
{
    public string Kind => "u"; public string Params => ""; public string Group => "t"; public string Description => "no soportado";
    public ChangeState Capture() => new("");
    public void Apply() => throw new ChangeNotSupportedException("El anticheat no lo permite");
    public void Revert(ChangeState before) { }
}

public class GameModeOrchestratorTests
{
    private static readonly OsInfo Os = new(26200, "Professional", Architecture.X64, true, false, true, true, true, true, false);
    private static readonly GameEntry Fn = new("fortnite", "Fortnite", ["f.exe"], "Epic");

    private static (GameModeOrchestrator o, ChangeJournal j, List<string> log) Make(bool dryRun, params PlannedChange[] planned)
    {
        var log = new List<string>();
        var j = new ChangeJournal(new InMemoryJournalStore(), dryRun, (_, _) => null);
        var o = new GameModeOrchestrator(j, new FakeBackup(log), new FakeProbe(), new FakeFactory(planned));
        return (o, j, log);
    }

    private static Task<ActivationReport> Go(GameModeOrchestrator o, CancellationToken ct = default) =>
        o.ActivateAsync(new GameModeContext(GameModeSettings.Default, true, Fn, 7, PcProfile.Basico, Os), new Progress<ActivationStep>(), ct);

    [Fact]
    public async Task Activate_CreatesBackupFirst()
    {
        var log = new List<string>();
        var c = new FakeChange("a", log);
        var j = new ChangeJournal(new InMemoryJournalStore(), false, (_, _) => null);
        var o = new GameModeOrchestrator(j, new FakeBackup(log), new FakeProbe(), new FakeFactory(PlannedChange.Of(c, "Prioridad")));
        var r = await Go(o);
        Assert.Equal("backup", log[0]);
        Assert.Contains("Prioridad", r.Applied);
        Assert.True(o.IsActive);
    }

    [Fact]
    public async Task Activate_WhenOneChangeFails_RevertsAppliedOnes()
    {
        var a = new FakeChange("a");
        var bad = new FakeChange("b", throwOnApply: true);
        var (o, _, _) = Make(false, PlannedChange.Of(a, "A"), PlannedChange.Of(bad, "B"));
        var r = await Go(o);
        Assert.Equal(1, a.Value);
        Assert.Equal("falló b", r.Error);
        Assert.Empty(r.Applied);
        Assert.False(o.IsActive);
    }

    [Fact]
    public async Task NotSupportedChange_IsSkippedNotFailed()
    {
        var a = new FakeChange("a");
        var (o, _, _) = Make(false, PlannedChange.Of(a, "A"), PlannedChange.Of(new UnsupportedChange(), "Prioridad alta"));
        var r = await Go(o);
        Assert.Null(r.Error);
        Assert.Contains("A", r.Applied);
        Assert.Contains("Prioridad alta: El anticheat no lo permite", r.Skipped);
    }

    [Fact]
    public async Task Deactivate_RevertsSession()
    {
        var a = new FakeChange("a");
        var (o, _, _) = Make(false, PlannedChange.Of(a, "A"));
        await Go(o);
        Assert.Equal(2, a.Value);
        o.Deactivate();
        Assert.Equal(1, a.Value);
        Assert.False(o.IsActive);
    }

    [Fact]
    public async Task Cancel_DuringActivation_RevertsAndReportsCancelled()
    {
        var a = new FakeChange("a");
        var log = new List<string>();
        var j = new ChangeJournal(new InMemoryJournalStore(), false, (_, _) => null);
        using var cts = new CancellationTokenSource();
        var probe = new FakeProbe { OnProbe = (k, ct) => { if (k == ProbeKind.Server) cts.Cancel(); ct.ThrowIfCancellationRequested(); return Task.CompletedTask; } };
        var o = new GameModeOrchestrator(j, new FakeBackup(log), probe, new FakeFactory(PlannedChange.Of(a, "A")));
        var r = await Go(o, cts.Token);
        Assert.True(r.Cancelled);
        Assert.Equal(1, a.Value);
        Assert.False(o.IsActive);
    }

    [Fact]
    public async Task SkippedReasons_AppearInReport()
    {
        var (o, _, _) = Make(false, PlannedChange.Skip("Gráfica dedicada", "tu PC usa gráficos integrados"));
        var r = await Go(o);
        Assert.Contains("Gráfica dedicada: tu PC usa gráficos integrados", r.Skipped);
    }

    [Fact]
    public async Task DryRun_ReportsSimulated()
    {
        var a = new FakeChange("a");
        var (o, _, _) = Make(true, PlannedChange.Of(a, "A"));
        var r = await Go(o);
        Assert.True(r.Simulated);
        Assert.Contains("A", r.Applied);
        Assert.False(a.Applied);
    }

    [Fact]
    public async Task Progress_ReportsFiveSteps()
    {
        var (o, _, _) = Make(false);
        var steps = new List<ActivationStep>();
        var sync = new SyncProgress<ActivationStep>(steps.Add);
        await o.ActivateAsync(new GameModeContext(GameModeSettings.Default, true, Fn, 7, PcProfile.Basico, Os), sync, default);
        Assert.Equal(5, steps.Select(s => s.Index).Distinct().Count());
        Assert.All(steps, s => Assert.Equal(5, s.Total));
    }

    [Fact]
    public async Task ActivatingTwice_DoesNotStackChanges()
    {
        var a = new FakeChange("a");
        var (o, j, _) = Make(false, PlannedChange.Of(a, "A"));
        await Go(o);
        await Go(o);
        Assert.Single(j.History, h => h.State == ChangeRecordState.Active);
    }

    private sealed class SyncProgress<T>(Action<T> a) : IProgress<T> { public void Report(T v) => a(v); }
}
