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

public sealed record ApplyResult(bool Applied, bool Simulated, string? Error, bool NotSupported = false);

/// <summary>Lo lanza un cambio que no se puede hacer en este equipo: se informa como “no aplicado”, no como error.</summary>
public sealed class ChangeNotSupportedException(string reason) : Exception(reason);
