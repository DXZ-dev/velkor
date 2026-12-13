using Velkor.Core.Dns;
using Velkor.Core.Journal;
using Velkor.Windows.Changes;
using Velkor.Windows.Dns;

namespace Velkor.App.Services;

/// <summary>Mide las DNS, aplica la elegida (persistente, se deshace con “Restaurar original”) y lleva el modo automático.</summary>
public sealed class DnsManager(AppServices app)
{
    public const string Session = ChangeJournal.PersistentPrefix + "dns";
    public const int QueriesPerServer = 50;

    private readonly DnsAutoPolicy _policy = new();
    private readonly SemaphoreSlim _busy = new(1, 1);
    private readonly object _applyGate = new(); // quitar la anterior + poner la nueva van juntos (auto y botón a la vez)

    public IReadOnlyList<DnsResult> LastRanking { get; private set; } = [];
    public int NearbyCount { get; private set; }
    public DateTimeOffset? LastRun { get; private set; }
    public event Action? Changed;

    /// <summary>La DNS que Velkor dejó puesta, si hay una.</summary>
    public string? AppliedName =>
        app.AdBlock.Active ? app.Settings.P.AdBlockUpstream
        : app.Journal.ActiveIn(Session).LastOrDefault() is { } r ? r.Params.Split('|').Last() : null;

    public DnsProvider Current() => DnsService.Current();

    public void NotifyChanged() => Changed?.Invoke();

    public async Task<IReadOnlyList<DnsResult>> BenchmarkAsync(int queries, bool includeNearby, CancellationToken ct)
    {
        await _busy.WaitAsync(ct);
        try
        {
            var current = Current();
            var list = DnsProviders.Known.ToList();
            if (current.Primary != "—" && DnsProviders.KnownByAddress(current.Primary) is null) list.Add(current);
            var nearby = includeNearby ? await DnsService.NearbyAsync(2, ct) : [];
            NearbyCount = nearby.Count;
            list.AddRange(nearby);

            var measured = await Task.WhenAll(list.Select(async p =>
                new DnsMeasurement(p, await DnsService.MeasureAsync(p.Primary, queries, ct))));
            LastRanking = DnsBenchmark.Rank(measured);
            LastRun = DateTimeOffset.Now;
            Changed?.Invoke();
            return LastRanking;
        }
        finally { _busy.Release(); }
    }

    /// <summary>Pone la DNS elegida en Ethernet y Wi-Fi. Primero se deshace la anterior de Velkor, así “Restaurar” vuelve a la tuya original.</summary>
    public ApplyResult Apply(DnsProvider p)
    {
        lock (_applyGate) return ApplyLocked(p);
    }

    private ApplyResult ApplyLocked(DnsProvider p)
    {
        // Con el bloqueador encendido los adaptadores apuntan a Velkor: la DNS elegida pasa a ser la de subida.
        if (app.AdBlock.Active)
        {
            app.AdBlock.SetUpstream(p);
            app.SaveSettings(app.Settings with { Prefs = app.Settings.P with { DnsLastChange = $"{DateTime.Now:dd/MM HH:mm} → {p.Name}" } });
            Changed?.Invoke();
            return new ApplyResult(!app.Settings.DryRun, app.Settings.DryRun, null);
        }
        // Si la DNS anterior de Velkor no se pudo quitar, no se encima otra: “Restaurar” perdería tu DNS original.
        var errors = app.Journal.RevertSession(Session);
        if (errors.Count > 0)
        {
            Changed?.Invoke();
            return new ApplyResult(false, false, "no se pudo quitar la DNS anterior de Velkor: " + string.Join("; ", errors));
        }
        var r = app.Journal.Apply(new DnsChange(p.Primary, p.Secondary, p.Name), Session);
        if (r.Applied || r.Simulated)
            app.SaveSettings(app.Settings with { Prefs = app.Settings.P with { DnsLastChange = $"{DateTime.Now:dd/MM HH:mm} → {p.Name}" } });
        Changed?.Invoke();
        return r;
    }

    /// <summary>netsh tarda: siempre fuera de la ventana.</summary>
    public Task<ApplyResult> ApplyAsync(DnsProvider p) => Task.Run(() => Apply(p));
    public Task<IReadOnlyList<string>> RestoreAsync() => Task.Run(Restore);

    public IReadOnlyList<string> Restore()
    {
        IReadOnlyList<string> errors;
        if (app.AdBlock.Active) { app.AdBlock.SetUpstream(null); Changed?.Invoke(); return []; }
        lock (_applyGate) errors = app.Journal.RevertSession(Session);
        Changed?.Invoke();
        return errors;
    }

    /// <summary>Cada 10 minutos, si el modo automático está encendido: 10 consultas por DNS conocida y la regla de 3 victorias.</summary>
    public async Task RunAutoAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(10));
        try
        {
            do
            {
                if (!app.Settings.GameMode.AutoDns) continue;
                try
                {
                    var ranking = await BenchmarkAsync(10, includeNearby: false, ct);
                    string currentName = AppliedName ?? (app.AdBlock.Active ? "Tu proveedor" : Current().Name);
                    if (_policy.Evaluate(currentName, ranking, gameOpen: app.Running.Current is not null) is { } pick)
                        await ApplyAsync(pick);
                }
                catch (Exception e) when (e is not OperationCanceledException) { /* se reintenta en 10 min */ }
            } while (await timer.WaitForNextTickAsync(ct));
        }
        catch (OperationCanceledException) { }
    }
}
