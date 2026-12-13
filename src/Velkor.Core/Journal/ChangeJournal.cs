namespace Velkor.Core.Journal;

/// <summary>
/// Registra cada cambio (estado anterior → nuevo) antes de aplicarlo y sabe deshacerlo.
/// En modo prueba solo anota.
/// </summary>
public sealed class ChangeJournal
{
    private readonly IJournalStore _store;
    private readonly Func<string, string, IChange?> _rehydrate;
    private readonly Dictionary<Guid, IChange> _live = new();
    private readonly List<ChangeRecord> _history;
    private readonly object _gate = new();
    private long _sequence;

    public ChangeJournal(IJournalStore store, bool dryRun, Func<string, string, IChange?> rehydrate)
    {
        _store = store;
        DryRun = dryRun;
        _rehydrate = rehydrate;
        _history = store.LoadAll().ToList();
        _sequence = _history.Count == 0 ? 0 : _history.Max(h => h.Sequence);
    }

    public bool DryRun { get; set; }

    public IReadOnlyList<ChangeRecord> History
    {
        get { lock (_gate) return _history.ToList(); }
    }

    public ApplyResult Apply(IChange change, string sessionId)
    {
        lock (_gate)
        {
            ChangeState before;
            try { before = change.Capture(); }
            catch (Exception ex)
            {
                // No se pudo leer el estado actual: no se toca nada (Windows modificado, powercfg ausente…).
                return new ApplyResult(false, false, ex.Message, ex is ChangeNotSupportedException);
            }
            var record = new ChangeRecord(Guid.NewGuid(), ++_sequence, sessionId, change.Kind, change.Params,
                change.Group, change.Description, before.Json, ChangeRecordState.Pending, DateTimeOffset.Now);
            Put(record);

            if (DryRun)
            {
                Put(record with { State = ChangeRecordState.Simulated });
                return new ApplyResult(false, true, null);
            }

            try
            {
                change.Apply();
            }
            catch (Exception ex)
            {
                try { change.Revert(before); } catch { /* se intentó dejarlo como estaba */ }
                Put(record with { State = ChangeRecordState.Failed, Error = ex.Message });
                return new ApplyResult(false, false, ex.Message, ex is ChangeNotSupportedException);
            }

            _live[record.Id] = change;
            Put(record with { State = ChangeRecordState.Active });
            return new ApplyResult(true, false, null);
        }
    }

    /// <summary>Deshace los cambios activos de una sesión, del último al primero. Devuelve los errores.</summary>
    public IReadOnlyList<string> RevertSession(string sessionId)
    {
        lock (_gate)
        {
            var targets = _history
                .Where(h => h.SessionId == sessionId && h.State is ChangeRecordState.Active or ChangeRecordState.Simulated or ChangeRecordState.Pending)
                .OrderByDescending(h => h.Sequence)
                .ToList();
            return RevertRecords(OnlySimulatedIfDryRun(targets));
        }
    }

    /// <summary>Deshace solo los cambios de un tipo (y parámetros) dentro de una sesión.</summary>
    public IReadOnlyList<string> RevertKind(string sessionId, string kind, string? parameters = null)
    {
        lock (_gate)
        {
            var targets = _history
                .Where(h => h.SessionId == sessionId && h.Kind == kind && (parameters is null || h.Params == parameters)
                            && h.State is ChangeRecordState.Active or ChangeRecordState.Simulated or ChangeRecordState.Pending)
                .OrderByDescending(h => h.Sequence)
                .ToList();
            return RevertRecords(OnlySimulatedIfDryRun(targets));
        }
    }

    /// <summary>Prefijo de las sesiones que el usuario dejó puestas a propósito (DNS, red, Windows): no se deshacen al arrancar.</summary>
    public const string PersistentPrefix = "persistente:";

    public static bool IsPersistentSession(string sessionId) => sessionId.StartsWith(PersistentPrefix, StringComparison.Ordinal);

    /// <summary>Cambios activos de una sesión, en el orden en que se aplicaron.</summary>
    public IReadOnlyList<ChangeRecord> ActiveIn(string sessionId)
    {
        lock (_gate)
            return _history.Where(h => h.SessionId == sessionId && h.State is ChangeRecordState.Active or ChangeRecordState.Simulated)
                .OrderBy(h => h.Sequence).ToList();
    }

    /// <summary>Al arrancar: deshace lo que quedó activo si la app se cerró de golpe (menos lo que <paramref name="keep"/> conserva).</summary>
    public int RevertPendingOnStartup(Func<string, bool>? keep = null)
    {
        lock (_gate)
        {
            var targets = _history
                .Where(h => h.State is ChangeRecordState.Active or ChangeRecordState.Pending)
                .Where(h => keep is null || h.State == ChangeRecordState.Pending || !keep(h.SessionId))
                .OrderByDescending(h => h.Sequence)
                .ToList();
            var errors = RevertRecords(targets);
            return targets.Count - errors.Count;
        }
    }

    /// <summary>Deshace todo lo que Velkor tenga activo.</summary>
    public IReadOnlyList<string> RevertAll()
    {
        lock (_gate)
        {
            var targets = _history
                .Where(h => h.State is ChangeRecordState.Active or ChangeRecordState.Pending or ChangeRecordState.Simulated)
                .OrderByDescending(h => h.Sequence)
                .ToList();
            return RevertRecords(OnlySimulatedIfDryRun(targets));
        }
    }

    /// <summary>En Modo prueba no se toca Windows: deshacer solo cierra lo simulado y deja los cambios reales como están.</summary>
    private List<ChangeRecord> OnlySimulatedIfDryRun(List<ChangeRecord> targets) =>
        DryRun ? targets.Where(t => t.State == ChangeRecordState.Simulated).ToList() : targets;

    /// <summary>Al entrar o salir del Modo prueba: lo simulado deja de contar como puesto. Devuelve cuántos se cerraron.</summary>
    public int DiscardSimulated()
    {
        lock (_gate)
        {
            var sim = _history.Where(h => h.State == ChangeRecordState.Simulated).ToList();
            foreach (var r in sim) Put(r with { State = ChangeRecordState.Reverted });
            return sim.Count;
        }
    }

    private List<string> RevertRecords(List<ChangeRecord> targets)
    {
        var errors = new List<string>();
        foreach (var rec in targets)
        {
            if (rec.State == ChangeRecordState.Simulated)
            {
                Put(rec with { State = ChangeRecordState.Reverted });
                continue;
            }

            var change = _live.GetValueOrDefault(rec.Id) ?? _rehydrate(rec.Kind, rec.Params);
            if (change is null)
            {
                errors.Add($"{rec.Description}: no se pudo recrear el cambio");
                Put(rec with { State = ChangeRecordState.RevertFailed, Error = "no se pudo recrear" });
                continue;
            }

            try
            {
                change.Revert(new ChangeState(rec.BeforeJson));
                _live.Remove(rec.Id);
                Put(rec with { State = ChangeRecordState.Reverted });
            }
            catch (Exception ex)
            {
                errors.Add($"{rec.Description}: {ex.Message}");
                Put(rec with { State = ChangeRecordState.RevertFailed, Error = ex.Message });
            }
        }
        return errors;
    }

    private void Put(ChangeRecord record)
    {
        int i = _history.FindIndex(h => h.Id == record.Id);
        if (i >= 0) _history[i] = record; else _history.Add(record);
        _store.Save(record);
    }
}
