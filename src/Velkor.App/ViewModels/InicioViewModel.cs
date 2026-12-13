using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Velkor.App.Controls;
using Velkor.Core.GameMode;
using Velkor.Core.Hardware;
using Velkor.Core.Network;
using Velkor.Windows;

namespace Velkor.App.ViewModels;

public sealed record StatusRow(string Glyph, string Title, string Detail, string Chip, ChipTone Tone);
public sealed record SessionRow(string Title, string Detail, string Chip, ChipTone Tone);

public sealed partial class InicioViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };

    public InicioViewModel(MainViewModel main)
    {
        _main = main;
        var s = main.Services;
        s.PingUpdated += stats => Application.Current?.Dispatcher.BeginInvoke(() => OnPing(stats));
        s.StateChanged += () => Application.Current?.Dispatcher.BeginInvoke(Refresh);
        _timer.Tick += (_, _) => ReadMeters();
        _timer.Start();
        ReadMeters();
        Refresh();
    }

    [ObservableProperty] public partial string PingValue { get; set; } = "—";
    [ObservableProperty] public partial string PingTarget { get; set; } = "PING EN VIVO";
    [ObservableProperty] public partial string Jitter { get; set; } = "—";
    [ObservableProperty] public partial string Loss { get; set; } = "—";
    [ObservableProperty] public partial string Spikes { get; set; } = "0";
    [ObservableProperty] public partial bool HasSpikes { get; set; }
    [ObservableProperty] public partial string PingChip { get; set; } = "Midiendo…";
    [ObservableProperty] public partial ChipTone PingTone { get; set; } = ChipTone.Neutral;
    [ObservableProperty] public partial IReadOnlyList<int?> Samples { get; set; } = [];

    [ObservableProperty] public partial string Subtitle { get; set; } = "";
    [ObservableProperty] public partial string CpuLabel { get; set; } = "Procesador";
    [ObservableProperty] public partial double CpuPercent { get; set; }
    [ObservableProperty] public partial string RamLabel { get; set; } = "RAM";
    [ObservableProperty] public partial double RamPercent { get; set; }
    [ObservableProperty] public partial string RamValue { get; set; } = "";
    [ObservableProperty] public partial string GpuLabel { get; set; } = "Gráfica";
    [ObservableProperty] public partial double? GpuPercent { get; set; }
    [ObservableProperty] public partial string DiskValue { get; set; } = "";
    [ObservableProperty] public partial double DiskPercent { get; set; }

    [ObservableProperty] public partial string ActivateText { get; set; } = "Activar Modo Juego";
    [ObservableProperty] public partial string? LastReport { get; set; }

    public ObservableCollection<StatusRow> Status { get; } = [];
    public ObservableCollection<SessionRow> RecentSessions { get; } = [];
    public bool HasSessions => RecentSessions.Count > 0;

    private void OnPing(PingStats s)
    {
        var svc = _main.Services;
        PingTarget = $"PING EN VIVO · {svc.PingTargetLabel.ToUpperInvariant()}";
        PingValue = s.CurrentMs?.ToString() ?? "—";
        Jitter = s.JitterMs is { } j ? $"{j} ms" : "—";
        Loss = s.HasData || s.LossPercent > 0 ? $"{s.LossPercent:0.#} %" : "—";
        Spikes = s.Spikes.ToString();
        HasSpikes = s.Spikes > 0;
        (PingChip, PingTone) = !s.HasData ? ("Sin datos", ChipTone.Neutral)
            : s.LossPercent >= 2 || s.Spikes >= 3 ? ("Inestable", ChipTone.Bad)
            : s.Spikes > 0 || s.LossPercent > 0 ? ("Algún pico", ChipTone.Warn)
            : ("Estable", ChipTone.Good);
        Samples = svc.Monitor.Samples.Select(x => x.Ms).ToList();
    }

    private void ReadMeters()
    {
        var svc = _main.Services;
        var m = svc.Meters.Read();
        var hw = svc.Hardware;
        CpuLabel = $"Procesador · {ActivationProbe.ShortCpu(hw.Cpu)}";
        CpuPercent = m.CpuPercent;
        RamLabel = $"RAM · {Math.Round(m.RamTotalGb)} GB";
        RamValue = $"{m.RamUsedGb:0.0} GB";
        RamPercent = m.RamTotalGb > 0 ? 100 * m.RamUsedGb / m.RamTotalGb : 0;
        GpuLabel = $"Gráfica · {hw.Gpu}";
        GpuPercent = m.GpuPercent;
        DiskValue = $"{m.DiskFreeGb:0} GB";
        DiskPercent = 100 - Math.Min(100, m.DiskFreeGb / 5); // barra orientativa: < 500 GB libres
    }

    public void Refresh()
    {
        var svc = _main.Services;
        string profile = svc.Profile switch { PcProfile.Basico => "perfil Básico", PcProfile.Potente => "perfil Potente", _ => "perfil Equilibrado" };
        string game = svc.Running.Current is { } c ? $"jugando {c.Game.Name}" : "sin juego abierto";
        Subtitle = $"{ActivationProbe.ActiveConnection().Kind} · {profile} · {game}" + (svc.Settings.DryRun ? " · MODO PRUEBA" : "");
        ActivateText = svc.GameModeActive ? "Desactivar Modo Juego" : "Activar Modo Juego";

        Status.Clear();
        Status.Add(svc.GameModeActive
            ? new("\uE7FC", "Modo Juego", svc.Running.Current is { } g ? $"Activo con {g.Game.Name}" : "Activo", "Activo", ChipTone.Good)
            : new("\uE7FC", "Modo Juego", svc.Settings.GameMode.AutoActivate ? "Se activa solo al abrir un juego" : "Desactivado", "Listo", ChipTone.Info));
        Status.Add(svc.Settings.PersistentPower is { } p
            ? new("\uE945", "Energía", p == PowerLevel.Maximo ? "Máximo rendimiento fijo" : "Alto rendimiento fijo", "Fijo", ChipTone.Good)
            : new("\uE945", "Energía", "Cambia solo mientras juegas", "OK", ChipTone.Good));
        Status.Add(new("\uE701", "Red y DNS", "Próxima versión", "Pronto", ChipTone.Neutral));
        Status.Add(new("\uE74D", "Limpieza", "Próxima versión", "Pronto", ChipTone.Neutral));
        Status.Add(new("\uEA18", "Windows", "Próxima versión", "Pronto", ChipTone.Neutral));

        RecentSessions.Clear();
        foreach (var s in svc.Sessions.Recent(5).Reverse())
        {
            string name = svc.Catalog.Games.FirstOrDefault(x => x.Id == s.GameId)?.Name ?? s.GameId;
            var tone = s.Spikes >= 10 || s.LossPercent >= 2 ? ChipTone.Bad : s.Spikes > 0 ? ChipTone.Warn : ChipTone.Good;
            string chip = tone switch { ChipTone.Bad => "Malo", ChipTone.Warn => "Regular", _ => "Bueno" };
            string ping = s.AvgPingMs is { } a ? $"{a} ms" : "sin datos";
            RecentSessions.Add(new($"{name} · {s.Start.ToLocalTime():ddd HH:mm}",
                $"{s.Connection} · {ping} · {s.Spikes} picos · {s.LossPercent:0.#} % pérdida", chip, tone));
        }
        OnPropertyChanged(nameof(HasSessions));

        if (svc.Orchestrator.LastReport is { } r)
            LastReport = r.Cancelled ? "Activación cancelada"
                : r.Error is not null ? $"No se pudo activar: {r.Error}. Se deshizo todo."
                : $"{(r.Simulated ? "Modo prueba: se simularon" : "Se aplicaron")} {r.Applied.Count} mejoras · {r.Skipped.Count} no aplicadas";
        _main.RefreshFooter();
    }

    [RelayCommand]
    private async Task ToggleGameMode()
    {
        if (_main.Services.GameModeActive) _main.Services.Deactivate();
        else await _main.RequestActivateAsync(ActivationSource.Button);
        Refresh();
    }
}
