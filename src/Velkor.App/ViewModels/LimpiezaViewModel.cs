using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Velkor.Core.Cleanup;
using Velkor.Windows.Cleanup;

namespace Velkor.App.ViewModels;

public sealed partial class CleanItemVm : ObservableObject
{
    private readonly Action _changed;

    public CleanItemVm(CleanItem item, Action changed)
    {
        Item = item; _changed = changed;
        IsChecked = item.DefaultOn;
    }

    public CleanItem Item { get; }
    public string Title => Item.Title;
    public string Detail => Item.Detail;
    public string SafetyText => Item.Safety switch { CleanSafety.Seguro => "Seguro", CleanSafety.RevisaAntes => "Revisa antes", _ => "No recomendado" };
    public string SafetyTone => Item.Safety switch { CleanSafety.Seguro => "Good", CleanSafety.RevisaAntes => "Info", _ => "Warn" };

    [ObservableProperty] public partial long Bytes { get; set; }
    [ObservableProperty] public partial string SizeText { get; set; } = "…";
    [ObservableProperty] public partial bool IsChecked { get; set; }

    partial void OnIsCheckedChanged(bool value) => _changed();
}

public sealed partial class CleanGroupVm : ObservableObject
{
    public CleanGroupVm(string title, string glyph, IEnumerable<CleanItemVm> items)
    {
        Title = title; Glyph = glyph; Items = [.. items];
        IsExpanded = title is CleanupCatalog.Updates or CleanupCatalog.Drivers;
    }

    public string Title { get; }
    public string Glyph { get; }
    public ObservableCollection<CleanItemVm> Items { get; }
    public bool Risky => Title == CleanupCatalog.Risky;

    [ObservableProperty] public partial bool IsExpanded { get; set; }

    public bool? IsChecked
    {
        get => Items.All(i => i.IsChecked) ? true : Items.Any(i => i.IsChecked) ? null : false;
        set { bool on = value ?? false; foreach (var i in Items) i.IsChecked = on; }
    }

    public string Subtitle
    {
        get
        {
            int n = Items.Count(i => i.IsChecked);
            string lead = n == Items.Count ? $"{Items.Count} elementos" : $"{n} de {Items.Count} marcados";
            return lead + " · " + string.Join(", ", Items.Select(i => i.Title.ToLowerInvariant()).Take(3));
        }
    }

    public string SizeText => Items.Any(i => i.Bytes < 0) && Items.Where(i => i.Bytes > 0).Sum(i => i.Bytes) == 0 ? "—"
        : CleanupCatalog.Human(Items.Where(i => i.Bytes > 0).Sum(i => i.Bytes));

    public void Refresh()
    {
        OnPropertyChanged(nameof(IsChecked)); OnPropertyChanged(nameof(Subtitle)); OnPropertyChanged(nameof(SizeText));
    }

    [RelayCommand] private void Toggle() => IsExpanded = !IsExpanded;
}

public sealed partial class LimpiezaViewModel : ObservableObject
{
    private readonly MainViewModel _main;

    public LimpiezaViewModel(MainViewModel main)
    {
        _main = main;
        var glyphs = new Dictionary<string, string>
        {
            [CleanupCatalog.Temp] = "\uE74D", [CleanupCatalog.Updates] = "\uE896", [CleanupCatalog.Drivers] = "\uE950",
            [CleanupCatalog.Logs] = "\uE8B7", [CleanupCatalog.Risky] = "\uE7BA",
        };
        foreach (var g in CleanupCatalog.Items.GroupBy(i => i.Group))
            Groups.Add(new CleanGroupVm(g.Key, glyphs[g.Key], g.Select(i => new CleanItemVm(i, Recalc))));
        _ = ScanAsync();
    }

    public ObservableCollection<CleanGroupVm> Groups { get; } = [];

    [ObservableProperty] public partial bool IsBusy { get; set; }
    [ObservableProperty] public partial string TotalNumber { get; set; } = "…";
    [ObservableProperty] public partial string TotalUnit { get; set; } = "";
    [ObservableProperty] public partial string CleanText { get; set; } = "Limpiar";
    [ObservableProperty] public partial bool CanClean { get; set; }
    [ObservableProperty] public partial string Message { get; set; } = "";

    private IEnumerable<CleanItemVm> All => Groups.SelectMany(g => g.Items);

    private void Recalc()
    {
        foreach (var g in Groups) g.Refresh();
        long total = All.Where(i => i.IsChecked && i.Bytes > 0).Sum(i => i.Bytes);
        string human = CleanupCatalog.Human(total);
        var parts = human.Split(' ');
        TotalNumber = parts[0]; TotalUnit = parts[1];
        bool any = All.Any(i => i.IsChecked);
        CanClean = any && !IsBusy;
        CleanText = total > 0 ? $"Limpiar {human}" : "Limpiar";
    }

    [RelayCommand]
    private async Task ScanAsync()
    {
        IsBusy = true; CanClean = false; TotalNumber = "…"; TotalUnit = "";
        foreach (var i in All) { i.SizeText = "…"; }
        await Task.Run(() => Parallel.ForEach(All.ToList(), i =>
        {
            var s = CleanupEngine.Scan(i.Item);
            Application.Current?.Dispatcher.Invoke(() =>
            {
                i.Bytes = s.Bytes;
                i.SizeText = s.Bytes == CleanupEngine.Unknown ? "—" : s.Bytes < 0 ? "al limpiar" : CleanupCatalog.Human(s.Bytes);
                if (s.Bytes == CleanupEngine.Unknown) i.IsChecked = false; // sin medida no se limpia por defecto
            });
        }));
        IsBusy = false;
        Recalc();
    }

    [RelayCommand]
    private async Task CleanAsync()
    {
        var chosen = All.Where(i => i.IsChecked).ToList();
        if (chosen.Count == 0) return;
        if (chosen.Any(c => c.Item.Id == "windows-old") &&
            MessageBox.Show("Al borrar Windows.old ya no podrás volver a tu versión anterior de Windows. ¿Seguir?", "Velkor",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        if (_main.Services.Journal.DryRun)
        {
            Message = $"Modo prueba: se limpiarían {chosen.Count} elementos ({CleanupCatalog.Human(chosen.Where(c => c.Bytes > 0).Sum(c => c.Bytes))}). No se borró nada.";
            return;
        }
        IsBusy = true; CanClean = false;
        var progress = new Progress<string>(p => Message = p);
        long freed = 0;
        var errors = new List<string>();
        foreach (var c in chosen)
        {
            try { freed += await Task.Run(() => CleanupEngine.Clean(c.Item, progress)); }
            catch (Exception e) { errors.Add($"{c.Title}: {e.Message}"); }
        }
        Message = $"Listo: se liberaron {CleanupCatalog.Human(freed)}. Lo que estaba en uso se dejó como estaba."
                  + (errors.Count > 0 ? " · " + string.Join(" · ", errors) : "");
        IsBusy = false;
        await ScanAsync();
    }
}
