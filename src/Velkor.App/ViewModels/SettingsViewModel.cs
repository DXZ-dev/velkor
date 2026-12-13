using CommunityToolkit.Mvvm.ComponentModel;

namespace Velkor.App.ViewModels;

/// <summary>Ajustes de la fase 1: solo el Modo prueba. El resto llega en la próxima versión.</summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly MainViewModel _main;

    public SettingsViewModel(MainViewModel main)
    {
        _main = main;
        _dryRun = main.Services.Settings.DryRun;
    }

    private bool _dryRun;
    public bool DryRun
    {
        get => _dryRun;
        set
        {
            if (_dryRun == value) return;
            _dryRun = value;
            var svc = _main.Services;
            // Nunca se mezcla una sesión simulada con una real: se cierra la actual antes de cambiar.
            if (svc.GameModeActive) svc.Deactivate();
            svc.SaveSettings(svc.Settings with { DryRun = value });
            _main.RefreshFooter();
            OnPropertyChanged();
        }
    }
}
