using Velkor.Core.Journal;

namespace Velkor.Tests;

public sealed class FakeChange(string id, List<string>? log = null, bool throwOnApply = false) : IChange
{
    public int Value { get; private set; } = 1;
    public bool Applied { get; private set; }
    public string Kind => "fake";
    public string Params => id;
    public string Group => "test";
    public string Description => "cambio " + id;

    public ChangeState Capture() { log?.Add("capture " + id); return new ChangeState(Value.ToString()); }
    public void Apply()
    {
        log?.Add("apply " + id);
        if (throwOnApply) { Value = 99; throw new InvalidOperationException("falló " + id); }
        Value = 2; Applied = true;
    }
    public void Revert(ChangeState before) { log?.Add("revert " + id); Value = int.Parse(before.Json); Applied = false; }
}

public sealed class InMemoryJournalStore : IJournalStore
{
    public readonly Dictionary<Guid, ChangeRecord> Records = new();
    public List<string>? Log;
    public void Save(ChangeRecord r) { Log?.Add($"save {r.Params} {r.State}"); Records[r.Id] = r; }
    public IReadOnlyList<ChangeRecord> LoadAll() => Records.Values.OrderBy(r => r.Sequence).ToList();
}

public class ChangeJournalTests
{
    [Fact]
    public void Apply_StoresBeforeStateBeforeApplying()
    {
        var log = new List<string>();
        var store = new InMemoryJournalStore { Log = log };
        var j = new ChangeJournal(store, dryRun: false, rehydrate: (_, _) => null);
        var r = j.Apply(new FakeChange("a", log), "s1");
        Assert.True(r.Applied);
        Assert.Equal(["capture a", "save a Pending", "apply a", "save a Active"], log);
        Assert.Equal("1", store.Records.Values.Single().BeforeJson);
    }

    [Fact]
    public void DryRun_RecordsButDoesNotApply()
    {
        var store = new InMemoryJournalStore();
        var c = new FakeChange("a");
        var r = new ChangeJournal(store, dryRun: true, rehydrate: (_, _) => null).Apply(c, "s1");
        Assert.True(r.Simulated);
        Assert.False(c.Applied);
        Assert.Equal(ChangeRecordState.Simulated, store.Records.Values.Single().State);
    }

    [Fact]
    public void RevertSession_RevertsInReverseOrder()
    {
        var log = new List<string>();
        var j = new ChangeJournal(new InMemoryJournalStore(), false, (_, _) => null);
        var a = new FakeChange("a", log); var b = new FakeChange("b", log);
        j.Apply(a, "s1"); j.Apply(b, "s1");
        log.Clear();
        j.RevertSession("s1");
        Assert.Equal(["revert b", "revert a"], log);
        Assert.Equal(1, a.Value);
        Assert.All(j.History, h => Assert.Equal(ChangeRecordState.Reverted, h.State));
    }

    [Fact]
    public void PendingChanges_AreRevertedOnStartup()
    {
        var store = new InMemoryJournalStore();
        var first = new ChangeJournal(store, false, (_, _) => null);
        first.Apply(new FakeChange("a"), "s1");
        // La app se cierra sin revertir. Al volver a abrir:
        var revived = new FakeChange("a");
        var second = new ChangeJournal(store, false, (kind, p) => kind == "fake" && p == "a" ? revived : null);
        int n = second.RevertPendingOnStartup();
        Assert.Equal(1, n);
        Assert.Equal(1, revived.Value);
        Assert.Equal(ChangeRecordState.Reverted, store.Records.Values.Single().State);
    }

    [Fact]
    public void Apply_WhenChangeThrows_ReturnsErrorAndKeepsNothingActive()
    {
        var store = new InMemoryJournalStore();
        var c = new FakeChange("a", throwOnApply: true);
        var r = new ChangeJournal(store, false, (_, _) => null).Apply(c, "s1");
        Assert.False(r.Applied);
        Assert.Equal("falló a", r.Error);
        Assert.Equal(1, c.Value); // se deshizo lo que alcanzó a cambiar
        Assert.Equal(ChangeRecordState.Failed, store.Records.Values.Single().State);
    }

    [Fact]
    public void RevertSession_ContinuesWhenOneRevertFails()
    {
        var store = new InMemoryJournalStore();
        var j = new ChangeJournal(store, false, (_, _) => null);
        var bad = new ThrowingRevertChange();
        var a = new FakeChange("a");
        j.Apply(a, "s1"); j.Apply(bad, "s1");
        var errors = j.RevertSession("s1");
        Assert.Single(errors);
        Assert.Equal(1, a.Value);
    }

    private sealed class ThrowingRevertChange : IChange
    {
        public string Kind => "bad"; public string Params => "x"; public string Group => "t"; public string Description => "malo";
        public ChangeState Capture() => new("0");
        public void Apply() { }
        public void Revert(ChangeState before) => throw new InvalidOperationException("no se pudo");
    }
}
