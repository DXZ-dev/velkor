using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Velkor.App.Services;

namespace Velkor.App.ViewModels;

public sealed record BlockedRow(string Domain, string Detail);
public sealed record CountRow(string Name, string Count);

/// <summary>Una lista de bloqueo: las conocidas se encienden/apagan; las tuyas (https) se pueden quitar.</summary>
public sealed partial class ListRow(BloqueadorViewModel owner, string id, string name, string detail, bool on, bool custom) : ObservableObject
{
    public string Id { get; } = id;
    public string Name { get; } = name;
    public string Detail { get; } = detail;
    public bool Custom { get; } = custom;
    [ObservableProperty] public partial bool On { get; set; } = on;
    partial void OnOnChanged(bool value) => owner.ListToggled(this, value);
}

/// <summary>Bloqueador de anuncios: un interruptor, pausa, lo bloqueado hoy y “Permitir” con un clic.</summary>
public sealed partial class BloqueadorViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };
    private bool _loading;

    public BloqueadorViewModel(MainViewModel main)
    {
        _main = main;
        AdBlock.Changed += () => Application.Current?.Dispatcher.BeginInvoke(Load);
        _timer.Tick += (_, _) => Load();
        _timer.Start();
        Load();
    }

    private AdBlocker AdBlock => _main.Services.AdBlock;

    public ObservableCollection<BlockedRow> Recent { get; } = [];
    public ObservableCollection<CountRow> TopDomains { get; } = [];
    public ObservableCollection<CountRow> TopApps { get; } = [];
    public ObservableCollection<string> Allowed { get; } = [];
    public ObservableCollection<string> MyBlocked { get; } = [];
    public ObservableCollection<ListRow> Lists { get; } = [];
    [ObservableProperty] public partial string NewListUrl { get; set; } = "";
    [ObservableProperty] public partial string NewBlocked { get; set; } = "";
    [ObservableProperty] public partial bool HasMyBlocked { get; set; }

    [ObservableProperty] public partial bool IsOn { get; set; }
    [ObservableProperty] public partial bool IsBusy { get; set; }
    [ObservableProperty] public partial string StatusText { get; set; } = "";
    [ObservableProperty] public partial Controls.ChipTone StatusTone { get; set; }
    [ObservableProperty] public partial string Queries { get; set; } = "—";
    [ObservableProperty] public partial string Blocked { get; set; } = "—";
    [ObservableProperty] public partial string Percent { get; set; } = "—";
    [ObservableProperty] public partial string ListText { get; set; } = "";
    [ObservableProperty] public partial string UpstreamText { get; set; } = "";
    [ObservableProperty] public partial string PauseText { get; set; } = "Pausar 5 min";
    [ObservableProperty] public partial bool IsPaused { get; set; }
    [ObservableProperty] public partial string Message { get; set; } = "";
    [ObservableProperty] public partial string NewAllowed { get; set; } = "";
    [ObservableProperty] public partial bool HasRecent { get; set; }
    [ObservableProperty] public partial bool HasAllowed { get; set; }
    [ObservableProperty] public partial bool HasApps { get; set; }

    private void Load()
    {
        _loading = true;
        var s = AdBlock.Stats;
        IsOn = AdBlock.Active;
        bool dry = _main.Services.Settings.DryRun;
        IsPaused = AdBlock.Active && DateTime.UtcNow < AdBlock.PausedUntilUtc;
        StatusText = !AdBlock.Active ? "Apagado"
            : AdBlock.Simulated ? "Modo prueba: no bloquea de verdad"
            : IsPaused ? $"En pausa hasta las {AdBlock.PausedUntilUtc.ToLocalTime():HH:mm}"
            : "Bloqueando";
        StatusTone = !AdBlock.Active ? Controls.ChipTone.Neutral : AdBlock.Simulated || IsPaused ? Controls.ChipTone.Warn : Controls.ChipTone.Good;
        PauseText = IsPaused ? "Reanudar" : "Pausar 5 min";
        bool real = AdBlock.Active && !AdBlock.Simulated;
        Queries = real ? s.Queries.ToString("N0") : "—";
        Blocked = real ? s.Blocked.ToString("N0") : "—";
        Percent = real && s.Queries > 0 ? $"{100.0 * s.Blocked / s.Queries:0.#} %" : "—";
        ListText = AdBlock.ListCount > 0
            ? $"{AdBlock.ListCount:N0} dominios bloqueados · {AdBlock.Sources.Count} listas · actualizadas {AdBlock.ListsUpdatedUtc?.ToLocalTime():dd/MM HH:mm}"
            : "Las listas se descargan al encenderlo y se renuevan cada día";
        UpstreamText = $"Lo que no se bloquea se resuelve con: {(_main.Services.Settings.P.AdBlockUpstream ?? "la DNS de tu proveedor")}. Cámbiala en la sección DNS."
                       + (dry ? "" : "");

        Recent.Clear();
        foreach (var r in s.Recent(30))
            Recent.Add(new(r.Domain, $"{r.When.ToLocalTime():HH:mm:ss}" + (r.Process is { } p ? $" · {p}" : "")));
        HasRecent = Recent.Count > 0;
        TopDomains.Clear();
        foreach (var d in s.TopBlocked(5)) TopDomains.Add(new(d.Domain, d.Count.ToString("N0")));
        TopApps.Clear();
        foreach (var a in s.TopProcesses(5)) TopApps.Add(new(a.Name, a.Count.ToString("N0")));
        HasApps = TopApps.Count > 0;
        Allowed.Clear();
        foreach (var a in _main.Services.Settings.P.AdBlockAllowed ?? []) Allowed.Add(a);
        HasAllowed = Allowed.Count > 0;
        MyBlocked.Clear();
        foreach (var b in _main.Services.Settings.P.AdBlockBlocked ?? []) MyBlocked.Add(b);
        HasMyBlocked = MyBlocked.Count > 0;
        LoadLists();
        _loading = false;
    }

    private void LoadLists()
    {
        var enabled = AdBlock.Sources.Select(x => x.Url).ToHashSet();
        var rows = Core.AdBlock.BlockListCatalog.Presets
            .Select(p => (p.Id, p.Name, p.Detail, On: enabled.Contains(p.Url), Custom: false))
            .Concat(AdBlock.Sources.Where(x => x.Id.StartsWith("url-", StringComparison.Ordinal))
                .Select(x => (Id: x.Url, x.Name, Detail: "Lista tuya", On: true, Custom: true)))
            .ToList();
        // Solo se rehace si cambió (el temporizador refresca cada 2 s y no debe pisar un clic).
        if (Lists.Select(l => (l.Id, l.On)).SequenceEqual(rows.Select(r => (r.Id, r.On)))) return;
        Lists.Clear();
        foreach (var r in rows) Lists.Add(new ListRow(this, r.Id, r.Name, r.Detail, r.On, r.Custom));
    }

    internal async void ListToggled(ListRow row, bool on)
    {
        if (_loading) return;
        IsBusy = true;
        Message = on ? $"Descargando {row.Name}…" : $"{row.Name} apagada.";
        try { Message = await AdBlock.SetListAsync(row.Id, on) ?? (on ? $"{row.Name} activada." : Message); }
        catch (Exception e) { Message = "Algo falló: " + e.Message; }
        finally { IsBusy = false; Load(); }
    }

    [RelayCommand]
    private async Task AddList()
    {
        string url = NewListUrl.Trim();
        if (!Core.AdBlock.BlockListCatalog.IsValidUrl(url)) { Message = "Pega una dirección que empiece por https://"; return; }
        IsBusy = true;
        Message = "Descargando la lista…";
        try
        {
            Message = await AdBlock.SetListAsync(url, true) ?? "Lista añadida.";
            NewListUrl = "";
        }
        finally { IsBusy = false; Load(); }
    }

    [RelayCommand]
    private async Task RemoveList(string url)
    {
        IsBusy = true;
        try { await AdBlock.SetListAsync(url, false); Message = "Lista quitada."; }
        finally { IsBusy = false; Load(); }
    }

    [RelayCommand]
    private void AddBlocked()
    {
        string d = Core.AdBlock.BlockListParser.Normalize(NewBlocked.Trim()) ?? "";
        if (d.Length == 0 || !d.Contains('.')) { Message = "Escribe un dominio, por ejemplo: tiktok.com"; return; }
        if (Core.AdBlock.GameSafeList.Domains.Any(g => d == g || d.EndsWith("." + g, StringComparison.Ordinal)))
        { Message = $"{d} es de un juego o anti-trampas: Velkor nunca lo bloquea para no romper tus partidas."; return; }
        AdBlock.Block(d);
        NewBlocked = "";
        Message = $"{d} y sus subdominios quedan bloqueados.";
        Load();
    }

    [RelayCommand]
    private void RemoveBlocked(string domain)
    {
        AdBlock.Unblock(domain);
        Message = $"{domain} ya no está en tus bloqueados.";
        Load();
    }

    partial void OnIsOnChanged(bool value)
    {
        if (_loading || value == AdBlock.Active) return;
        _ = ToggleAsync(value);
    }

    private async Task ToggleAsync(bool on)
    {
        IsBusy = true;
        Message = on ? "Descargando la lista y cambiando la DNS…" : "Devolviendo la DNS a como estaba…";
        try
        {
            if (on)
            {
                string? err = await Task.Run(() => AdBlock.EnableAsync());
                Message = err ?? (AdBlock.Simulated
                    ? "Modo prueba: se simuló, tu DNS no cambió."
                    : "Listo. Los anuncios se bloquean en navegadores, apps y juegos mientras Velkor esté abierto.");
            }
            else
            {
                var errors = await Task.Run(() => AdBlock.Disable());
                Message = errors.Count == 0 ? "Apagado. Tu DNS volvió a como estaba." : "No se pudo deshacer todo: " + string.Join("; ", errors);
            }
        }
        catch (Exception e) { Message = "Algo falló: " + e.Message; }
        finally { IsBusy = false; Load(); }
    }

    [RelayCommand]
    private void Pause()
    {
        AdBlock.Pause(IsPaused ? TimeSpan.Zero : TimeSpan.FromMinutes(5));
        Message = IsPaused ? "Reanudado." : "En pausa 5 minutos: todo pasa sin bloquear. Recarga la página que fallaba.";
        Load();
    }

    [RelayCommand]
    private void Allow(string domain)
    {
        AdBlock.Allow(domain);
        Message = $"{domain} ya no se bloquea. Recarga la página o la app.";
        Load();
    }

    [RelayCommand]
    private void AddAllowed()
    {
        string d = Core.AdBlock.BlockListParser.Normalize(NewAllowed.Trim()) ?? "";
        if (d.Length == 0 || !d.Contains('.')) { Message = "Escribe un dominio, por ejemplo: ejemplo.com"; return; }
        AdBlock.Allow(d);
        NewAllowed = "";
        Message = $"{d} añadido a permitidos.";
        Load();
    }

    [RelayCommand]
    private void RemoveAllowed(string domain)
    {
        AdBlock.Disallow(domain);
        Message = $"{domain} vuelve a bloquearse si está en la lista.";
        Load();
    }

    [RelayCommand]
    private async Task UpdateLists()
    {
        IsBusy = true;
        Message = "Actualizando la lista…";
        Message = await AdBlock.RefreshListsAsync(force: true) ?? "Lista actualizada.";
        IsBusy = false;
        Load();
    }
}
