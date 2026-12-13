using Velkor.Core.Journal;

namespace Velkor.Core.GameMode;

/// <summary>
/// Activa el Modo Juego: copia de seguridad → diagnóstico → cambios. Si un cambio falla de verdad,
/// deshace todo lo aplicado. Al desactivar, deja todo como estaba.
/// </summary>
public sealed class GameModeOrchestrator(ChangeJournal journal, IBackupService backup, IActivationProbe probe, IChangeFactory factory)
{
    private const int Total = 5;
    private string? _sessionId;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public bool IsActive => _sessionId is not null;
    public string? SessionId => _sessionId;
    public ActivationReport? LastReport { get; private set; }

    public async Task<ActivationReport> ActivateAsync(GameModeContext ctx, IProgress<ActivationStep> progress, CancellationToken ct)
    {
        await _gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        try
        {
            if (_sessionId is not null) RevertCurrent(); // no se acumulan cambios
            string session = $"{DateTime.Now:yyyyMMdd-HHmmss}-{ctx.Game?.Id ?? "manual"}";
            var steps = new List<ActivationStep>();
            void Report(int i, string title, string detail, StepState st)
            {
                var s = new ActivationStep(i, Total, title, detail, st);
                steps.RemoveAll(x => x.Index == i);
                steps.Add(s);
                progress.Report(s);
            }

            string? backupMsg = null;
            try
            {
                var b = await backup.CreateAsync("Antes del Modo Juego", ct).ConfigureAwait(false);
                backupMsg = b.Message;

                (ProbeKind kind, string title)[] probes =
                    [(ProbeKind.Pc, "Tu equipo"), (ProbeKind.Connection, "Tu conexión"), (ProbeKind.Dns, "DNS"), (ProbeKind.Server, "Servidor del juego")];
                for (int i = 0; i < probes.Length; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    Report(i + 1, probes[i].title, "Revisando…", StepState.Running);
                    var r = await probe.ProbeAsync(probes[i].kind, ctx.Game, ctx.Pid, ct).ConfigureAwait(false);
                    Report(i + 1, probes[i].title, r.Detail, r.State);
                }

                ct.ThrowIfCancellationRequested();
                Report(5, "Aplicar mejoras", "Aplicando…", StepState.Running);
                var applied = new List<string>();
                var skipped = new List<string>();
                bool simulated = false;
                foreach (var p in factory.Build(ctx))
                {
                    ct.ThrowIfCancellationRequested();
                    if (p.Change is null) { skipped.Add($"{p.Title}: {p.SkippedReason}"); continue; }

                    var result = journal.Apply(p.Change, session);
                    if (result.Applied || result.Simulated)
                    {
                        applied.Add(p.Title);
                        simulated |= result.Simulated;
                        _sessionId = session;
                        continue;
                    }
                    if (result.NotSupported)
                    {
                        skipped.Add($"{p.Title}: {result.Error}");
                        continue;
                    }
                    journal.RevertSession(session);
                    _sessionId = null;
                    Report(5, "Aplicar mejoras", "Algo falló; se deshizo todo", StepState.Problem);
                    return LastReport = new ActivationReport([], skipped, backupMsg, simulated, false, result.Error, steps.ToList());
                }

                _sessionId = session; // activo aunque todo se haya omitido: el estado “Modo Juego” existe
                Report(5, "Aplicar mejoras", $"{applied.Count} mejoras aplicadas", StepState.Done);
                return LastReport = new ActivationReport(applied, skipped, backupMsg, simulated, false, null, steps.ToList());
            }
            catch (OperationCanceledException)
            {
                journal.RevertSession(session);
                _sessionId = null;
                return LastReport = new ActivationReport([], [], backupMsg, false, true, null, steps.ToList());
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public IReadOnlyList<string> Deactivate()
    {
        _gate.Wait();
        try { return RevertCurrent(); }
        finally { _gate.Release(); }
    }

    private IReadOnlyList<string> RevertCurrent()
    {
        if (_sessionId is null) return [];
        var errors = journal.RevertSession(_sessionId);
        _sessionId = null;
        return errors;
    }

}
