namespace Velkor.Core.Journal;

public enum ChangeRecordState { Pending, Active, Simulated, Failed, Reverted, RevertFailed }

public sealed record ChangeRecord(
    Guid Id,
    long Sequence,
    string SessionId,
    string Kind,
    string Params,
    string Group,
    string Description,
    string BeforeJson,
    ChangeRecordState State,
    DateTimeOffset At,
    string? Error = null);

public sealed record ApplyResult(bool Applied, bool Simulated, string? Error);
