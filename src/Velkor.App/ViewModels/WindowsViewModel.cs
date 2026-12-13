using System.Collections.ObjectModel;
using System.ServiceProcess;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Velkor.Core.Cleanup;
using Velkor.Core.Hardware;
using Velkor.Core.Journal;
using Velkor.Core.Tweaks;
using Velkor.Windows.Changes;
using Velkor.Windows.Cleanup;

namespace Velkor.App.ViewModels;

public sealed partial class BloatRow(BloatItem item, long bytes, bool removed) : ObservableObject
{
    public BloatItem Item { get; } = item;
    public string Title => Item.Title;
    public string SizeText { get; } = bytes > 0 ? CleanupCatalog.Human(bytes) : "";
    public string? Note => Item.Note;
    public bool HasNote => Item.Note is not null;
    [ObservableProperty] public partial bool Removed { get; set; } = removed;
    [ObservableProperty] public partial bool IsChecked { get; set; } = !removed && item.DefaultOn;
}

/// <summary>Un interruptor que aplica o deshace en el registro de cambios al momento.</summary>
public sealed partial class OptToggle : ObservableObject
{
    private readonly WindowsViewModel _owner;
    internal bool Silent;

    public OptToggle(WindowsViewModel owner, string id, string title, string detail, bool recommended)
    {
        _owner = owner; Id = id; Title = title; Detail = detail; Recommended = recommended;
    }

    public string Id { get; }
    public string Title { get; }
    [ObservableProperty] public partial string Detail { get; set; }
    public bool Recommended { get; set; }
    [ObservableProperty] public partial bool IsOn { get; set; }
    [ObservableProperty] public partial bool Available { get; set; } = true;

    partial void OnIsOnChanged(bool value) { if (!Silent) _ = _owner.ToggleAsync(this, value); }
}

public sealed partial class WindowsViewModel : ObservableObject
{
    public const string Session = ChangeJournal.PersistentPrefix + "windows";
    private readonly MainViewModel _main;
    private bool _backupDone;
    private List<StartupEntry> _startup = [];

    public WindowsViewModel(MainViewModel main)
    {
        _main = main;
        Privacy =
        [
            new(this, "telemetry", "Telemetría al mínimo", "Envía solo lo obligatorio", true),
            new(this, "adid", "Quitar ID de publicidad", "Sin anuncios personalizados", true),
            new(this, "start-ads", "Sin anuncios en Inicio", "Ni apps sugeridas", true),
            new(this, "activity", "Sin historial de actividad", "No guarda lo que haces", true),
            new(this, "recall", "Sin Recall ni capturas de IA", "En Windows 11 que lo traen", true),
            new(this, "location", "Bloquear la ubicación a las apps", "Algunas apps la necesitan", false),
        ];
        bool basic = main.Services.Profile == PcProfile.Basico;
        SystemItems =
        [
            new(this, "startup", "Quitar programas al iniciar", "…", true),
            new(this, "bg-apps", "Sin apps en segundo plano", "No corren si no las abres", true),
            new(this, "services", "Servicios que no usas en manual", "Fax, mapas, demo de tienda…", true),
            new(this, "do-p2p", "No compartir actualizaciones", "No sube datos a otras PCs", true),
            new(this, "visual", "Efectos visuales ligeros", basic ? "Recomendado en PC básica" : "Solo hace falta en PC básica", basic),
            new(this, "hibernate", "Apagar la hibernación", "…", false),
        ];
        _ = LoadAsync();
    }

    public ObservableCollection<BloatRow> Bloat { get; } = [];
    public ObservableCollection<OptToggle> Privacy { get; }
    public ObservableCollection<OptToggle> SystemItems { get; }

    [ObservableProperty] public partial bool IsBusy { get; set; }
    [ObservableProperty] public partial string Message { get; set; } = "";
    [ObservableProperty] public partial string BackupText { get; set; } = "";
    [ObservableProperty] public partial bool HasChanges { get; set; }
    [ObservableProperty] public partial bool BloatLoading { get; set; } = true;

    private ChangeJournal Journal => _main.Services.Journal;
    private IReadOnlyList<ChangeRecord> Active => Journal.ActiveIn(Session);

    private async Task LoadAsync()
    {
        RefreshBackupText();
        var apps = await Task.Run(AppxRemoveChange.Installed);
        var removedIds = Active.Where(r => r.Kind == "appx").Select(r => r.Params).ToHashSet();
        Bloat.Clear();
        foreach (var item in BloatCatalog.Items)
        {
            var mine = apps.Where(a => BloatCatalog.Match(a.Name)?.Id == item.Id).ToList();
            if (mine.Count == 0 && !removedIds.Contains(item.Id)) continue;
            long bytes = await Task.Run(() => mine.Sum(a => CleanupEngine.FolderSize(a.InstallLocation, "*")));
            Bloat.Add(new BloatRow(item, bytes, removedIds.Contains(item.Id)));
        }
        BloatLoading = false;
        await Task.Run(() => _startup = StartupDisableChange.List().ToList());
        RefreshToggles();
    }

    private void RefreshBackupText() =>
        BackupText = _main.Services.LastBackup is { } t
            ? $"Última copia: {t.LocalDateTime:dd/MM HH:mm} · cada cambio se puede deshacer por separado"
            : "Aún no hay copias · cada cambio se puede deshacer por separado";

    /// <summary>Pone cada interruptor según lo que hay de verdad (cambiado por Velkor o ya así en Windows).</summary>
    private void RefreshToggles()
    {
        var active = Active;
        HasChanges = active.Count > 0;
        foreach (var t in Privacy.Concat(SystemItems))
        {
            t.Silent = true;
            switch (t.Id)
            {
                case "startup":
                    var removable = _startup.Where(s => StartupCatalog.IsNonEssential(s.Name)).ToList();
                    var stillOn = removable.Where(s => s.Enabled).ToList();
                    t.IsOn = removable.Count > 0 && stillOn.Count == 0;
                    t.Available = removable.Count > 0;
                    t.Detail = removable.Count == 0 ? "No hay programas de sobra al iniciar"
                        : stillOn.Count == 0 ? $"Quitados {removable.Count} de {_startup.Count}: {string.Join(", ", removable.Take(3).Select(s => s.Name))}"
                        : $"Quita {stillOn.Count} de {_startup.Count}: {string.Join(", ", stillOn.Take(3).Select(s => s.Name))}";
                    break;
                case "services":
                    t.IsOn = ServicesCatalog.ToManual.All(s => !IsAuto(s));
                    break;
                case "visual":
                    t.IsOn = active.Any(r => r.Kind == "visual");
                    break;
                case "hibernate":
                    bool hib = HibernateChange.Enabled();
                    t.IsOn = !hib;
                    long size = HibernateChange.FileBytes();
                    t.Detail = hib && size > 0 ? $"Libera {CleanupCatalog.Human(size)} de disco" : hib ? "Libera espacio en disco" : "Ya está apagada";
                    break;
                default:
                    var tw = RegistryTweaks.ById(t.Id);
                    t.Available = tw is null || tw.MinBuild <= Environment.OSVersion.Version.Build;
                    if (!t.Available) t.Detail = "Tu Windows no lo trae";
                    t.IsOn = active.Any(r => r.Kind == "reg" && r.Params == t.Id) || RegistryTweakChange.IsSet(t.Id);
                    break;
            }
            t.Silent = false;
        }
    }

    private static bool IsAuto(string service)
    {
        try { using var sc = new ServiceController(service); return sc.StartType == ServiceStartMode.Automatic; }
        catch (InvalidOperationException) { return false; }
    }

    private async Task EnsureBackupAsync()
    {
        if (_backupDone) return;
        Message = "Creando un punto de restauración antes de cambiar nada…";
        await _main.Services.Backup.CreateAsync("Antes de Optimizar Windows");
        _backupDone = true;
        RefreshBackupText();
    }

    internal async Task ToggleAsync(OptToggle t, bool on)
    {
        if (IsBusy) { t.Silent = true; t.IsOn = !on; t.Silent = false; return; }
        IsBusy = true;
        try
        {
            if (on) await EnsureBackupAsync();
            var errors = await Task.Run(() => on ? ApplyOne(t.Id) : RevertOne(t.Id));
            Message = errors.Count > 0 ? string.Join(" · ", errors)
                : Journal.DryRun ? "Modo prueba: no se cambió nada de verdad."
                : on ? $"Listo: {t.Title.ToLowerInvariant()}. Se puede deshacer cuando quieras." : $"Deshecho: {t.Title.ToLowerInvariant()}.";
        }
        finally
        {
            _startup = StartupDisableChange.List().ToList();
            IsBusy = false;
            RefreshToggles();
        }
    }

    private List<string> ApplyOne(string id)
    {
        var errors = new List<string>();
        void Do(IChange c) { var r = Journal.Apply(c, Session); if (r.Error is { } e && !r.NotSupported) errors.Add($"{c.Description}: {e}"); }
        switch (id)
        {
            case "startup":
                foreach (var s in _startup.Where(s => s.Enabled && StartupCatalog.IsNonEssential(s.Name))) Do(new StartupDisableChange(s.Hive, s.Kind, s.Name));
                break;
            case "services":
                foreach (var s in ServicesCatalog.ToManual) Do(new ServiceManualChange(s));
                break;
            case "visual": Do(new VisualEffectsChange()); break;
            case "hibernate": Do(new HibernateChange()); break;
            default: Do(new RegistryTweakChange(id)); break;
        }
        return errors;
    }

    private List<string> RevertOne(string id)
    {
        var (kind, param) = id switch
        {
            "startup" => ("startup", (string?)null),
            "services" => ("service", null),
            "visual" => ("visual", null),
            "hibernate" => ("hibernate", null),
            _ => ("reg", id),
        };
        if (!Active.Any(r => r.Kind == kind && (param is null || r.Params == param)))
            return ["Eso ya estaba así en tu Windows; Velkor no lo cambió, así que no hay nada que deshacer"];
        return [.. Journal.RevertKind(Session, kind, param)];
    }

    [RelayCommand]
    private async Task OptimizeAllAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            await EnsureBackupAsync();
            Message = "Optimizando…";
            var errors = new List<string>();
            var toggles = Privacy.Concat(SystemItems).Where(t => t.Recommended && t.Available && !t.IsOn).ToList();
            var bloat = Bloat.Where(b => b.IsChecked && !b.Removed).ToList();
            await Task.Run(() =>
            {
                foreach (var t in toggles) errors.AddRange(ApplyOne(t.Id));
                foreach (var b in bloat)
                {
                    var r = Journal.Apply(new AppxRemoveChange(b.Item.Id), Session);
                    if (r.Error is { } e && !r.NotSupported) errors.Add($"{b.Title}: {e}");
                }
            });
            foreach (var b in bloat) { b.Removed = Active.Any(r => r.Kind == "appx" && r.Params == b.Item.Id); b.IsChecked = !b.Removed; }
            Message = errors.Count > 0 ? "Hecho, con avisos: " + string.Join(" · ", errors)
                : Journal.DryRun ? "Modo prueba: se aplicaría todo lo recomendado (no se cambió nada)."
                : "Listo: Windows optimizado. Todo se puede deshacer con “Deshacer todo”.";
        }
        finally
        {
            _startup = StartupDisableChange.List().ToList();
            IsBusy = false;
            RefreshToggles();
        }
    }

    [RelayCommand]
    private async Task UndoAllAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        var errors = await Task.Run(() => Journal.RevertSession(Session));
        foreach (var b in Bloat) { b.Removed = false; }
        Message = errors.Count == 0 ? "Listo: todo volvió a como estaba." : "Se deshizo casi todo: " + string.Join(" · ", errors);
        _startup = StartupDisableChange.List().ToList();
        IsBusy = false;
        RefreshToggles();
    }

    [RelayCommand] private void ShowBackups() => _main.Navigate("ajustes");
}
