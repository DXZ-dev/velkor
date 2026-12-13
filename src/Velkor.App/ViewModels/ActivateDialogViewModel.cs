using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Velkor.App.Controls;
using Velkor.App.Services;
using Velkor.Core.GameMode;

namespace Velkor.App.ViewModels;

public sealed partial class StepRow : ObservableObject
{
    public required int Index { get; init; }
    [ObservableProperty] public partial string Title { get; set; } = "";
    [ObservableProperty] public partial string Detail { get; set; } = "";
    [ObservableProperty] public partial string Chip { get; set; } = "Pendiente";
    [ObservableProperty] public partial ChipTone Tone { get; set; } = ChipTone.Neutral;
    [ObservableProperty] public partial bool IsPending { get; set; } = true;
}

/// <summary>Ventana Activar Modo Juego: 0 Opciones · 1 Diagnóstico · 2 Listo.</summary>
public sealed partial class ActivateDialogViewModel : ObservableObject
{
    private readonly AppServices _services;
    private CancellationTokenSource? _cts;

    public ActivateDialogViewModel(AppServices services)
    {
        _services = services;
        var g = services.CurrentGameSettings;
        Power = g.Power; FocusPc = g.FocusPc; OptimizeNetwork = g.OptimizeNetwork; AutoDns = g.AutoDns;
        PauseDownloads = g.PauseDownloads; CloseBackgroundApps = g.CloseBackgroundApps; Overlay = g.Overlay;
        SkipDialog = g.SkipDialog;
        PowerFixed = !SettingsResolver.GameModeOwnsPower(services.Settings);
        string[] titles = ["Tu equipo", "Tu conexión", "DNS", "Servidor del juego", "Aplicar mejoras"];
        for (int i = 0; i < titles.Length; i++) Steps.Add(new StepRow { Index = i + 1, Title = titles[i], Detail = i == 4 ? "Se aplican según lo que encontremos" : "" });
    }

    public event Action? CloseRequested;

    [ObservableProperty] public partial int Stage { get; set; }
    [ObservableProperty] public partial PowerLevel Power { get; set; }
    [ObservableProperty] public partial bool FocusPc { get; set; }
    [ObservableProperty] public partial bool OptimizeNetwork { get; set; }
    [ObservableProperty] public partial bool AutoDns { get; set; }
    [ObservableProperty] public partial bool PauseDownloads { get; set; }
    [ObservableProperty] public partial bool CloseBackgroundApps { get; set; }
    [ObservableProperty] public partial bool Overlay { get; set; }
    [ObservableProperty] public partial bool SkipDialog { get; set; }
    [ObservableProperty] public partial double Progress { get; set; }
    [ObservableProperty] public partial string ProgressText { get; set; } = "";
    [ObservableProperty] public partial string Summary { get; set; } = "";
    [ObservableProperty] public partial string BackupText { get; set; } = "Se crea una copia de seguridad antes de empezar";
    [ObservableProperty] public partial string PingStat { get; set; } = "—";
    [ObservableProperty] public partial string SpikesStat { get; set; } = "—";
    [ObservableProperty] public partial string ResultTitle { get; set; } = "Modo Juego activado";

    public bool PowerFixed { get; }
    public string PowerFixedText => "Tu energía ya está fija desde Energía; no se cambia.";
    public ObservableCollection<StepRow> Steps { get; } = [];
    public ObservableCollection<string> Applied { get; } = [];
    public ObservableCollection<string> Skipped { get; } = [];
    public bool IsMaximo { get => Power == PowerLevel.Maximo; set { if (value) Power = PowerLevel.Maximo; } }
    public bool IsAlto { get => Power == PowerLevel.Alto; set { if (value) Power = PowerLevel.Alto; } }
    public bool IsNormal { get => Power == PowerLevel.Normal; set { if (value) Power = PowerLevel.Normal; } }

    partial void OnPowerChanged(PowerLevel value)
    {
        OnPropertyChanged(nameof(IsMaximo)); OnPropertyChanged(nameof(IsAlto)); OnPropertyChanged(nameof(IsNormal));
    }

    [RelayCommand] private void SetPower(string level) => Power = Enum.Parse<PowerLevel>(level);

    [RelayCommand]
    private async Task Continue()
    {
        var g = new GameModeSettings(Power, FocusPc, OptimizeNetwork, AutoDns, PauseDownloads, CloseBackgroundApps, Overlay,
            SkipDialog, _services.Settings.GameMode.AutoActivate);
        _services.SaveGameMode(g); // misma configuración que la pantalla Modo Juego
        Stage = 1;
        _cts = new CancellationTokenSource();
        var progress = new Progress<ActivationStep>(OnStep);
        var report = await _services.ActivateAsync(g, progress, _cts.Token);
        ShowResult(report);
    }

    private void OnStep(ActivationStep s)
    {
        var row = Steps[s.Index - 1];
        row.Title = s.Title;
        row.Detail = s.Detail;
        row.IsPending = false;
        (row.Chip, row.Tone) = s.State switch
        {
            StepState.Running => ("En curso", ChipTone.Info),
            StepState.Done => ("Listo", ChipTone.Good),
            StepState.Skipped => ("Omitido", ChipTone.Neutral),
            StepState.Problem => ("Revisar", ChipTone.Warn),
            _ => ("Pendiente", ChipTone.Neutral),
        };
        int done = Steps.Count(r => r.Chip is "Listo" or "Omitido" or "Revisar");
        Progress = 100.0 * (done + (s.State == StepState.Running ? 0.5 : 0)) / s.Total;
        ProgressText = $"Paso {Math.Min(s.Index, s.Total)} de {s.Total}";
        BackupText = "Copia de seguridad creada antes de empezar";
    }

    private void ShowResult(ActivationReport r)
    {
        if (r.Cancelled) { CloseRequested?.Invoke(); return; }
        Applied.Clear(); Skipped.Clear();
        foreach (var a in r.Applied) Applied.Add(a);
        foreach (var s in r.Skipped) Skipped.Add(s);
        string game = _services.Running.Current?.Game.Name ?? "tus juegos";
        if (r.Error is not null)
        {
            ResultTitle = "No se pudo activar";
            Summary = $"Algo falló ({r.Error}) y se deshizo todo. Tu PC quedó como estaba.";
        }
        else
        {
            ResultTitle = r.Simulated ? "Modo prueba: nada se cambió" : "Modo Juego activado";
            Summary = r.Simulated
                ? $"Se simularon {r.Applied.Count} mejoras para {game}. Desactiva el modo prueba en Ajustes para aplicarlas."
                : $"Se aplicaron {r.Applied.Count} mejoras para {game}. Al cerrar el juego todo vuelve a la normalidad.";
        }
        var stats = _services.Monitor.Stats;
        PingStat = stats.CurrentMs is { } ms ? $"{ms} ms" : "sin datos";
        SpikesStat = stats.HasData ? stats.Spikes.ToString() : "—";
        BackupText = r.BackupMessage ?? "Sin copia de seguridad";
        Stage = 2;
    }

    [RelayCommand]
    private void Cancel()
    {
        if (Stage == 1) _cts?.Cancel();
        else CloseRequested?.Invoke();
    }

    [RelayCommand] private void Close() => CloseRequested?.Invoke();
}
