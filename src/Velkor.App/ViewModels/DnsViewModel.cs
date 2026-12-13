using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Velkor.Core.Dns;

namespace Velkor.App.ViewModels;

public sealed record DnsRow(int Rank, string Name, string Address, string MsText, double Bar, bool Fastest, bool Nearby, bool Current, bool Unreliable);

public sealed partial class DnsViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private DnsProvider? _recommended;

    public DnsViewModel(MainViewModel main)
    {
        _main = main;
        AutoMode = main.Services.Settings.GameMode.AutoDns;
        main.Services.DnsMgr.Changed += () => Application.Current?.Dispatcher.BeginInvoke(Load);
        Load();
        _ = MeasureAsync();
    }

    public ObservableCollection<DnsRow> Rows { get; } = [];

    [ObservableProperty] public partial bool AutoMode { get; set; }
    [ObservableProperty] public partial bool IsBusy { get; set; }
    [ObservableProperty] public partial string UsingText { get; set; } = "";
    [ObservableProperty] public partial string LastChangeText { get; set; } = "";
    [ObservableProperty] public partial string FooterText { get; set; } = "";
    [ObservableProperty] public partial string RecName { get; set; } = "—";
    [ObservableProperty] public partial string RecAddress { get; set; } = "";
    [ObservableProperty] public partial string RecText { get; set; } = "Midiendo…";
    [ObservableProperty] public partial bool CanApply { get; set; }
    [ObservableProperty] public partial string ApplyText { get; set; } = "Aplicar";
    [ObservableProperty] public partial string Message { get; set; } = "";
    [ObservableProperty] public partial bool HasApplied { get; set; }

    partial void OnAutoModeChanged(bool value)
    {
        // Es el mismo ajuste que “DNS automática” del Modo Juego.
        var g = _main.Services.Settings.GameMode;
        if (g.AutoDns != value) _main.Services.SaveGameMode(g with { AutoDns = value });
    }

    private void Load()
    {
        var mgr = _main.Services.DnsMgr;
        var current = mgr.Current();
        string applied = mgr.AppliedName ?? "";
        HasApplied = applied.Length > 0;
        string usingName = applied.Length > 0 ? applied : current.Name;
        var curResult = mgr.LastRanking.FirstOrDefault(r => r.Provider.Primary == current.Primary || r.Provider.Name == usingName);
        UsingText = curResult?.MedianMs is { } m ? $"Usando {usingName} · {m} ms" : $"Usando {usingName}";
        LastChangeText = _main.Services.Settings.P.DnsLastChange is { } c ? $"Último cambio: {c}" : "Último cambio: ninguno todavía";

        Rows.Clear();
        var ranking = mgr.LastRanking;
        int worst = ranking.Where(r => r.MedianMs is not null).Select(r => r.MedianMs!.Value).DefaultIfEmpty(1).Max();
        int i = 0;
        foreach (var r in ranking)
        {
            bool isCurrent = r.Provider.Primary == current.Primary;
            Rows.Add(new DnsRow(++i, r.Provider.Kind == DnsKind.Nearby ? $"{r.Provider.Name} · {r.Provider.Operator}" : r.Provider.Name,
                r.Provider.Secondary is null ? r.Provider.Primary : $"{r.Provider.Primary} · {r.Provider.Secondary}",
                r.MedianMs is { } ms ? $"{ms} ms" : "sin respuesta",
                r.MedianMs is { } v ? Math.Max(0.04, (double)v / Math.Max(worst, 1)) : 0,
                i == 1 && r.Reliable, r.Provider.Kind == DnsKind.Nearby, isCurrent, !r.Reliable && r.MedianMs is not null));
        }
        if (mgr.LastRun is { } run)
            FooterText = $"{DnsManagerConst.Queries} consultas por DNS · {ranking.Count(r => r.Provider.Kind != DnsKind.Nearby)} conocidas"
                         + (mgr.NearbyCount > 0 ? $" + {mgr.NearbyCount} cercanas a ti" : "") + $" · medido a las {run:HH:mm}";

        // Recomendada: la más rápida de las conocidas (las cercanas solo se muestran para comparar).
        var best = ranking.FirstOrDefault(r => r.Provider.Kind != DnsKind.Nearby && r.Reliable && r.MedianMs is not null
                                               && DnsProviders.KnownByAddress(r.Provider.Primary) is not null);
        _recommended = best is null ? null : DnsProviders.KnownByAddress(best.Provider.Primary);
        if (best is null || _recommended is null)
        {
            RecName = "—"; RecAddress = ""; CanApply = false; ApplyText = "Aplicar";
            RecText = ranking.Count == 0 ? "Midiendo las DNS…" : "Ninguna DNS respondió bien. Revisa tu conexión y prueba de nuevo.";
            return;
        }
        RecName = _recommended.Name;
        RecAddress = $"{_recommended.Primary} · {_recommended.Secondary}";
        ApplyText = $"Aplicar {_recommended.Name}";
        bool already = _recommended.Name == usingName || _recommended.Primary == current.Primary;
        CanApply = !already && !IsBusy;
        var cur = ranking.FirstOrDefault(r => r.Provider.Primary == current.Primary);
        RecText = already
            ? $"Ya estás usando la DNS más rápida: responde en {best.MedianMs} ms."
            : cur?.MedianMs is { } cm && cm > best.MedianMs
                ? $"Responde en {best.MedianMs} ms, {cm - best.MedianMs} ms más rápido que tu DNS actual."
                : $"Responde en {best.MedianMs} ms. Tu DNS actual no respondió bien a la prueba.";
    }

    [RelayCommand]
    private async Task MeasureAsync()
    {
        if (IsBusy) return;
        IsBusy = true; CanApply = false; Message = "";
        RecText = "Midiendo cada DNS con 50 consultas reales…";
        try { await _main.Services.DnsMgr.BenchmarkAsync(DnsManagerConst.Queries, includeNearby: true, CancellationToken.None); }
        catch (Exception e) { Message = "No se pudo medir: " + e.Message; }
        finally { IsBusy = false; Load(); }
    }

    [RelayCommand]
    private async Task ApplyAsync()
    {
        if (_recommended is null) return;
        IsBusy = true;
        var r = await _main.Services.DnsMgr.ApplyAsync(_recommended);
        IsBusy = false;
        Message = r.Applied ? $"Listo: Ethernet y Wi-Fi usan ahora {_recommended.Name}. Tu DNS original quedó guardada."
            : r.Simulated ? $"Modo prueba: se usaría {_recommended.Name} (no se cambió nada)."
            : $"No se pudo cambiar la DNS: {r.Error}";
        Load();
    }

    [RelayCommand]
    private async Task RestoreAsync()
    {
        IsBusy = true;
        var errors = await _main.Services.DnsMgr.RestoreAsync();
        IsBusy = false;
        Message = errors.Count == 0 ? "Listo: volviste a tu DNS original." : "No se pudo restaurar del todo: " + string.Join("; ", errors);
        Load();
    }
}

internal static class DnsManagerConst
{
    public const int Queries = Services.DnsManager.QueriesPerServer;
}
