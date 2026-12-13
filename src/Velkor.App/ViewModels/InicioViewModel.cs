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
    [ObservableProperty] public partial string PingNote { get; set; } = "";

    public const string AutoRegion = "Región automática";
    public ObservableCollection<string> Regions { get; } = [];
    [ObservableProperty] public partial string? SelectedRegion { get; set; }
    [ObservableProperty] public partial bool HasRegions { get; set; }
    private string? _regionGame;
    private bool _loadingRegions;

    /// <summary>Si el juego abierto publica regiones de ping, se puede elegir la misma que en el juego.</summary>
    private void LoadRegions()
    {
        var game = _main.Services.Running.Current?.Game;
        if (game?.Id == _regionGame) return;
        _regionGame = game?.Id;
        _loadingRegions = true;
        Regions.Clear();
        HasRegions = game?.PingRegions is { Count: > 0 };
        if (HasRegions)
        {
            Regions.Add(AutoRegion);
            foreach (var r in game!.PingRegions!.Keys) Regions.Add(r);
            SelectedRegion = _main.Services.Settings.P.PingRegion?.GetValueOrDefault(game.Id) ?? AutoRegion;
        }
        _loadingRegions = false;
    }

    partial void OnSelectedRegionChanged(string? value)
    {
        if (_loadingRegions || _regionGame is null || value is null) return;
        var svc = _main.Services;
        var map = new Dictionary<string, string>(svc.Settings.P.PingRegion ?? []);
        if (value == AutoRegion) map.Remove(_regionGame); else map[_regionGame] = value;
        svc.SaveSettings(svc.Settings with { Prefs = svc.Settings.P with { PingRegion = map } });
        svc.ResetRegion(_regionGame);
    }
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
        LoadRegions();
        PingTarget = $"PING EN VIVO · {svc.PingTargetLabel.ToUpperInvariant()}";
        // Cuando el servidor de la partida no responde al ping (Fortnite en AWS) se mide la red hasta la región del juego:
        // el juego enseña algo más porque suma lo que tarda su servidor en procesar cada paquete.
        PingNote = svc.PingTargetLabel.Contains("· región", StringComparison.Ordinal)
            ? "Ping de red hasta la región. El juego suele marcar unos ms más (suma lo que tarda su servidor). Elige la misma región que en el juego."
            : "";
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
        // Estado real de cada sección (lo que Velkor tiene puesto ahora mismo en Windows).
        string? dns = svc.DnsMgr.AppliedName;
        int red = svc.Journal.ActiveIn(RedViewModel.Session).Count;
        string redDetail = (dns is null ? "DNS de tu proveedor" : $"DNS {dns}") + (red > 0 ? $" · {red} ajustes de red" : "")
                           + (svc.Settings.GameMode.AutoDns ? " · automática" : "");
        Status.Add(dns is not null || red > 0
            ? new("\uE701", "Red y DNS", redDetail, "Activo", ChipTone.Good)
            : new("\uE701", "Red y DNS", redDetail, svc.Settings.GameMode.AutoDns ? "Auto" : "Revisar", ChipTone.Info));
        Status.Add(new("\uE74D", "Limpieza", "Mira cuánto espacio puedes liberar", "Ver", ChipTone.Info));
        int win = svc.Journal.ActiveIn(WindowsViewModel.Session).Count;
        Status.Add(win > 0
            ? new("\uEA18", "Windows", $"{win} mejoras aplicadas", "Activo", ChipTone.Good)
            : new("\uEA18", "Windows", "Telemetría y apps sin optimizar todavía", "Revisar", ChipTone.Warn));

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
