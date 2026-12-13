using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Velkor.Core.GameMode;

namespace Velkor.App.ViewModels;

public sealed record GameTile(string Name, string Detail, bool Live);

public sealed partial class GameModeViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private bool _loading;

    public GameModeViewModel(MainViewModel main)
    {
        _main = main;
        main.Services.StateChanged += () => Application.Current?.Dispatcher.BeginInvoke(Load);
        Load();
    }

    public ObservableCollection<GameTile> Games { get; } = [];
    [ObservableProperty] public partial string DetectedText { get; set; } = "";
    [ObservableProperty] public partial string LaunchersText { get; set; } = "";
    [ObservableProperty] public partial bool AutoActivate { get; set; }
    [ObservableProperty] public partial bool FocusPc { get; set; }
    [ObservableProperty] public partial bool PauseDownloads { get; set; }
    [ObservableProperty] public partial bool MaxPower { get; set; }
    [ObservableProperty] public partial bool OptimizeNetwork { get; set; }
    [ObservableProperty] public partial bool CloseBackgroundApps { get; set; }
    [ObservableProperty] public partial bool IsActive { get; set; }

    private void Load()
    {
        _loading = true;
        var svc = _main.Services;
        var g = svc.Settings.GameMode;
        AutoActivate = g.AutoActivate; FocusPc = g.FocusPc; PauseDownloads = g.PauseDownloads;
        MaxPower = g.Power != PowerLevel.Normal; OptimizeNetwork = g.OptimizeNetwork; CloseBackgroundApps = g.CloseBackgroundApps;
        IsActive = svc.GameModeActive;
        _loading = false;

        Games.Clear();
        var live = svc.Running.Current?.Game;
        var shown = new List<Core.Games.GameEntry>();
        if (live is not null) shown.Add(live);
        shown.AddRange(svc.Installed.Where(x => x.Id != live?.Id));
        shown.AddRange(svc.Catalog.Games.Where(x => x.Store == "Agregado por ti" && shown.All(s => s.Id != x.Id)));
        if (shown.Count == 0) shown.AddRange(svc.Catalog.Games.Take(12));
        foreach (var x in shown.Take(12)) Games.Add(new GameTile(x.Name, x.Id == live?.Id ? "En partida" : x.Store, x.Id == live?.Id));
        DetectedText = svc.Installed.Count > 0 ? $"{svc.Installed.Count} detectados" : $"{svc.Catalog.Games.Count} compatibles";
        LaunchersText = string.Join(" · ", svc.Launchers);
    }

    partial void OnAutoActivateChanged(bool value) => Save();
    partial void OnFocusPcChanged(bool value) => Save();
    partial void OnPauseDownloadsChanged(bool value) => Save();
    partial void OnMaxPowerChanged(bool value) => Save();
    partial void OnOptimizeNetworkChanged(bool value) => Save();
    partial void OnCloseBackgroundAppsChanged(bool value) => Save();

    private void Save()
    {
        if (_loading) return;
        var g = _main.Services.Settings.GameMode;
        var power = MaxPower ? (g.Power == PowerLevel.Normal ? PowerLevel.Maximo : g.Power) : PowerLevel.Normal;
        _main.Services.SaveGameMode(g with
        {
            AutoActivate = AutoActivate, FocusPc = FocusPc, PauseDownloads = PauseDownloads,
            Power = power, OptimizeNetwork = OptimizeNetwork, CloseBackgroundApps = CloseBackgroundApps,
        });
    }

    [RelayCommand] private Task Options() => _main.RequestActivateAsync(ActivationSource.OptionsButton);

    [RelayCommand] private void RestoreNow() => _main.Services.Deactivate();

    [RelayCommand]
    private void AddGame()
    {
        var dlg = new OpenFileDialog { Filter = "Juegos (*.exe)|*.exe", Title = "Elige el ejecutable del juego" };
        if (dlg.ShowDialog() == true) { _main.Services.AddCustomGame(dlg.FileName); Load(); }
    }
}
