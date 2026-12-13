using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Velkor.Core.GameMode;
using Velkor.Windows.Changes;

namespace Velkor.App.ViewModels;

public sealed partial class EnergyViewModel : ObservableObject
{
    private readonly MainViewModel _main;

    public EnergyViewModel(MainViewModel main)
    {
        _main = main;
        main.Services.StateChanged += () => Application.Current?.Dispatcher.BeginInvoke(Load);
        Selected = main.Services.Settings.PersistentPower ?? PowerLevel.Alto;
        Load();
    }

    [ObservableProperty] public partial string StatusTitle { get; set; } = "";
    [ObservableProperty] public partial string StatusText { get; set; } = "";
    [ObservableProperty] public partial bool IsPersistent { get; set; }
    [ObservableProperty] public partial PowerLevel Selected { get; set; }
    public bool HasBattery => _main.Services.Os.HasBattery;

    public bool IsMaximo { get => Selected == PowerLevel.Maximo; set { if (value) Selected = PowerLevel.Maximo; } }
    public bool IsAlto { get => Selected == PowerLevel.Alto; set { if (value) Selected = PowerLevel.Alto; } }
    public bool IsNormal { get => Selected == PowerLevel.Normal; set { if (value) Selected = PowerLevel.Normal; } }

    partial void OnSelectedChanged(PowerLevel value)
    {
        OnPropertyChanged(nameof(IsMaximo)); OnPropertyChanged(nameof(IsAlto)); OnPropertyChanged(nameof(IsNormal));
    }

    private void Load()
    {
        var p = _main.Services.Settings.PersistentPower;
        IsPersistent = p is not null;
        string scheme = _main.Services.ActivePowerScheme() switch
        {
            PowerPlanChange.HighGuid => "Alto rendimiento",
            PowerPlanChange.BalancedGuid => "Equilibrado",
            null => "desconocido",
            _ => "personalizado o Máximo rendimiento",
        };
        StatusTitle = p is { } l ? $"{(l == PowerLevel.Maximo ? "Máximo" : "Alto")} rendimiento hasta que lo detengas" : "Energía normal";
        StatusText = p is not null
            ? $"Plan activo ahora: {scheme}. Se mantiene aunque reinicies la PC."
            : $"Plan activo ahora: {scheme}. El Modo Juego sube la energía solo mientras juegas.";
    }

    [RelayCommand] private void SetLevel(string level) => Selected = Enum.Parse<PowerLevel>(level);

    [RelayCommand]
    private void KeepOn()
    {
        _main.Services.SetPersistentPower(Selected == PowerLevel.Normal ? null : Selected);
        Load();
    }

    [RelayCommand]
    private void Stop()
    {
        _main.Services.SetPersistentPower(null);
        Load();
    }
}
