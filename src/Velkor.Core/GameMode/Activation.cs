using Velkor.Core.Capabilities;
using Velkor.Core.Games;
using Velkor.Core.Hardware;
using Velkor.Core.Journal;

namespace Velkor.Core.GameMode;

public enum StepState { Pending, Running, Done, Skipped, Problem }

public enum ProbeKind { Pc, Connection, Dns, Server }

public sealed record ProbeResult(StepState State, string Detail);

public interface IActivationProbe
{
    Task<ProbeResult> ProbeAsync(ProbeKind kind, GameEntry? game, int? pid, CancellationToken ct);
}

public sealed record ActivationStep(int Index, int Total, string Title, string Detail, StepState State);

public sealed record GameModeContext(GameModeSettings Settings, bool OwnsPower, GameEntry? Game, int? Pid, PcProfile Profile, OsInfo Os);

/// <summary>Un cambio previsto, o el motivo por el que no se hará.</summary>
public sealed record PlannedChange(IChange? Change, string Title, string? SkippedReason)
{
    public static PlannedChange Of(IChange change, string title) => new(change, title, null);
    public static PlannedChange Skip(string title, string reason) => new(null, title, reason);
}

public interface IChangeFactory
{
    IReadOnlyList<PlannedChange> Build(GameModeContext ctx);
}

public sealed record ActivationReport(
    IReadOnlyList<string> Applied,
    IReadOnlyList<string> Skipped,
    string? BackupMessage,
    bool Simulated,
    bool Cancelled,
    string? Error,
    IReadOnlyList<ActivationStep> Steps);
