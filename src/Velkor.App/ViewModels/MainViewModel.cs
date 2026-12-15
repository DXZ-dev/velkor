using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Velkor.App.Services;
using Velkor.App.Views;
using Velkor.Core.GameMode;

namespace Velkor.App.ViewModels;

public sealed record NavEntry(string Key, string Title, string Glyph, bool Ready);

public sealed partial class MainViewModel : ObservableObject
{
    private readonly Dictionary<string, object> _views = new();

    /// <summary>Tras deshacer todo o cambiar el Modo prueba: las pantallas se vuelven a crear con el estado real.</summary>
    public void ResetViews()
    {
        string? current = _views.FirstOrDefault(kv => kv.Value == CurrentView).Key;
        foreach (var key in _views.Keys.Where(k => k != current).ToList()) _views.Remove(key);
    }

    public MainViewModel(AppServices services)
    {
        Services = services;
        Nav =
        [
            new("inicio", "Inicio", "\uE80F", true),
            new("juego", "Modo Juego", "\uE7FC", true),
            new("rendimiento", "Rendimiento", "\uE950", true),
            new("energia", "Energía", "\uE945", true),
            new("limpieza", "Limpieza", "\uE74D", true),
            new("windows", "Windows", "\uEA18", true),
            new("red", "Red", "\uE701", true),
            new("dns", "DNS", "\uE774", true),
            new("bloqueador", "Bloqueador", "\uE72E", true),
            new("diagnostico", "Diagnóstico", "\uE9D9", true),
            new("actualizaciones", "Actualizaciones", "\uE895", true),
            new("ajustes", "Ajustes", "\uE713", true),
        ];
        Navigate("inicio");
    }

    public AppServices Services { get; }
    public ObservableCollection<NavEntry> Nav { get; }

    [ObservableProperty] public partial object? CurrentView { get; set; }
    [ObservableProperty] public partial string CurrentKey { get; set; } = "inicio";

    public string FooterTitle => Services.GameModeActive ? "Modo Juego activo" : "Modo Juego listo";
    public string FooterText => Services.Settings.GameMode.AutoActivate
        ? "Se activa solo al abrir cualquier juego."
        : "Actívalo con el botón de Inicio.";
    public bool DryRun => Services.Settings.DryRun;

    public void RefreshFooter()
    {
        OnPropertyChanged(nameof(FooterTitle));
        OnPropertyChanged(nameof(FooterText));
        OnPropertyChanged(nameof(DryRun));
    }

    [RelayCommand]
    public void Navigate(string key)
    {
        CurrentKey = key;
        if (!_views.TryGetValue(key, out var vm))
        {
            var entry = Nav.First(n => n.Key == key);
            vm = key switch
            {
                "inicio" => new InicioViewModel(this),
                "juego" => new GameModeViewModel(this),
                "energia" => new EnergyViewModel(this),
                "ajustes" => new SettingsViewModel(this),
                "dns" => new DnsViewModel(this),
                "red" => new RedViewModel(this),
                "rendimiento" => new RendimientoViewModel(this),
                "windows" => new WindowsViewModel(this),
                "limpieza" => new LimpiezaViewModel(this),
                "diagnostico" => new DiagnosticoViewModel(this),
                "bloqueador" => new BloqueadorViewModel(this),
                "actualizaciones" => new ActualizacionesViewModel(this),
                _ => throw new ArgumentOutOfRangeException(nameof(key), key, "Sección desconocida"),
            };
            _views[key] = vm;
        }
        CurrentView = vm;
    }

    /// <summary>Botón Activar Modo Juego: abre la ventana salvo que se marcara “No volver a mostrar”.</summary>
    public async Task RequestActivateAsync(ActivationSource source)
    {
        if (SettingsResolver.ShouldShowDialog(Services.Settings, source))
        {
            var dlg = new ActivateDialog(new ActivateDialogViewModel(Services)) { Owner = Application.Current.MainWindow };
            dlg.ShowDialog();
        }
        else
        {
            await Services.ActivateAsync(Services.CurrentGameSettings, new Progress<Core.GameMode.ActivationStep>(), CancellationToken.None);
        }
        RefreshFooter();
    }
}
