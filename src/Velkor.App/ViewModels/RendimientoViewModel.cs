using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Velkor.Core.Hardware;
using Velkor.Windows;
using Velkor.Windows.Changes;

namespace Velkor.App.ViewModels;

public sealed partial class FocusOption : ObservableObject
{
    private readonly RendimientoViewModel _owner;
    internal bool Silent;

    public FocusOption(RendimientoViewModel owner, string id, string glyph, string title, string detail)
    {
        _owner = owner; Id = id; Glyph = glyph; Title = title; Detail = detail;
    }

    public string Id { get; }
    public string Glyph { get; }
    public string Title { get; }
    [ObservableProperty] public partial string Detail { get; set; }
    [ObservableProperty] public partial bool IsOn { get; set; }

    partial void OnIsOnChanged(bool value) { if (!Silent) _owner.SetOption(Id, value); }
}

public sealed partial class BgApp(string name, string title) : ObservableObject
{
    public string Name { get; } = name;
    public string Title { get; } = title;
    public bool Stays => RendimientoViewModel.IsDiscord(Name);
    [ObservableProperty] public partial string Detail { get; set; } = "";
}

public sealed partial class RendimientoViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly Dictionary<int, TimeSpan> _cpuPrev = [];
    private DateTime _prevAt = DateTime.UtcNow;
    private bool _loading;

    private static readonly (string Name, string Title)[] Watched =
    [
        ("chrome", "Google Chrome"), ("msedge", "Microsoft Edge"), ("firefox", "Firefox"), ("opera", "Opera"), ("brave", "Brave"),
        ("Spotify", "Spotify"), ("OneDrive", "OneDrive"), ("steamwebhelper", "Steam"), ("EpicWebHelper", "Epic Games"),
        ("ms-teams", "Teams"), ("Discord", "Discord"),
    ];

    public RendimientoViewModel(MainViewModel main)
    {
        _main = main;
        Options =
        [
            new(this, "priority", "\uE945", "Prioridad alta del procesador para el juego", "El juego va primero en la fila"),
            new(this, "gpu", "\uE7F4", "Usar la tarjeta gráfica potente", "En portátiles con dos gráficas, fuerza la dedicada"),
            new(this, "win-gamemode", "\uE7FC", "Modo Juego de Windows", "Windows deja de hacer tareas pesadas en segundo plano"),
            new(this, "game-dvr", "\uE9D9", "Apagar la grabación de Xbox Game Bar", "Graba en segundo plano y quita FPS sin que lo notes"),
            new(this, "others", "\uE9E9", "Bajar la prioridad de los demás programas", "Siguen abiertos, pero usan menos potencia"),
            new(this, "standby", "\uE950", "Liberar memoria en espera", ""),
        ];
        LoadSettings();
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
        Tick();
    }

    public ObservableCollection<FocusOption> Options { get; }
    public ObservableCollection<BgApp> Background { get; } = [];

    [ObservableProperty] public partial bool FocusPc { get; set; }
    [ObservableProperty] public partial string ProfileTitle { get; set; } = "";
    [ObservableProperty] public partial string ProfileSub { get; set; } = "";
    [ObservableProperty] public partial string SelectedProfile { get; set; } = "";
    [ObservableProperty] public partial double Cpu { get; set; }
    [ObservableProperty] public partial string CpuSub { get; set; } = "";
    [ObservableProperty] public partial double RamUsed { get; set; }
    [ObservableProperty] public partial double RamTotal { get; set; } = 1;
    [ObservableProperty] public partial string RamText { get; set; } = "";
    [ObservableProperty] public partial string RamSub { get; set; } = "";
    [ObservableProperty] public partial double Gpu { get; set; }
    [ObservableProperty] public partial string GpuText { get; set; } = "—";
    [ObservableProperty] public partial string GpuSub { get; set; } = "";
    [ObservableProperty] public partial string Message { get; set; } = "";

    public static bool IsDiscord(string n) => n.StartsWith("Discord", StringComparison.OrdinalIgnoreCase);

    private void LoadSettings()
    {
        _loading = true;
        var svc = _main.Services;
        var g = svc.Settings.GameMode;
        FocusPc = g.FocusPc;
        foreach (var o in Options) { o.Silent = true; o.IsOn = !(g.FocusOff ?? []).Contains(o.Id); o.Silent = false; }
        var standby = Options.Single(o => o.Id == "standby");
        standby.Detail = svc.Profile == PcProfile.Basico
            ? $"Activado por tu perfil Básico: con {Math.Round(svc.Hardware.RamGb)} GB de RAM sí ayuda"
            : "Solo se usa en el perfil Básico (con poca RAM)";
        if (!svc.Hardware.DedicatedGpu) Options.Single(o => o.Id == "gpu").Detail = "Tu PC usa gráficos integrados: no hace falta";
        SelectedProfile = svc.Profile.ToString();
        string p = svc.DetectedProfile switch { PcProfile.Basico => "PC básica", PcProfile.Potente => "PC potente", _ => "PC equilibrada" };
        string gpu = svc.Hardware.DedicatedGpu ? svc.Hardware.Gpu : "gráficos integrados";
        ProfileTitle = $"{p}: {ActivationProbe.ShortCpu(svc.Hardware.Cpu)} · {Math.Round(svc.Hardware.RamGb)} GB RAM · {gpu}";
        _loading = false;
    }

    partial void OnFocusPcChanged(bool value)
    {
        if (_loading) return;
        _main.Services.SaveGameMode(_main.Services.Settings.GameMode with { FocusPc = value });
    }

    internal void SetOption(string id, bool on)
    {
        var g = _main.Services.Settings.GameMode;
        var off = (g.FocusOff ?? []).Where(x => x != id).ToList();
        if (!on) off.Add(id);
        _main.Services.SaveGameMode(g with { FocusOff = off });
        Message = "Guardado: se aplica la próxima vez que se active el Modo Juego.";
    }

    [RelayCommand]
    private void SetProfile(string profile)
    {
        var svc = _main.Services;
        string? value = profile == svc.DetectedProfile.ToString() ? null : profile;
        svc.SaveSettings(svc.Settings with { Prefs = svc.Settings.P with { ProfileOverride = value } });
        LoadSettings();
        Message = value is null ? "Vuelves al perfil que Velkor detectó." : "Perfil cambiado a mano: Velkor ajusta el Modo Juego a ese perfil.";
    }

    private void Tick()
    {
        if (_main.CurrentView != this || Application.Current?.MainWindow is not { IsVisible: true }) return;
        var svc = _main.Services;
        var snap = svc.Meters.Read();
        Cpu = snap.CpuPercent; RamUsed = snap.RamUsedGb; RamTotal = Math.Max(1, snap.RamTotalGb);
        RamText = $"{snap.RamUsedGb:0.0}";
        RamSub = $"/ {snap.RamTotalGb:0} GB";
        Gpu = snap.GpuPercent ?? 0;
        GpuText = snap.GpuPercent is { } gp ? $"{gp:0}" : "—";

        double secs = Math.Max(0.5, (DateTime.UtcNow - _prevAt).TotalSeconds);
        _prevAt = DateTime.UtcNow;
        var cur = svc.Running.Current;
        if (cur is { } c && ProcCpu(c.Pid, secs) is var (cpu, mem))
        {
            CpuSub = $"{c.Game.Name} usa {cpu:0} %";
            RamSub = $"/ {snap.RamTotalGb:0} GB · {c.Game.Name} usa {mem / 1073741824.0:0.0} GB";
            GpuSub = "mientras juegas";
        }
        else
        {
            CpuSub = "sin juego abierto";
            GpuSub = snap.GpuPercent is null ? "tu Windows no da este dato" : "sin juego abierto";
        }
        ProfileSub = $"Velkor ocupa {OwnMemoryMb()} MB de RAM, así que no le quita potencia al juego";
        RefreshBackground(secs);
    }

    private (double Cpu, long Mem)? ProcCpu(int pid, double secs)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            var t = p.TotalProcessorTime;
            double cpu = _cpuPrev.TryGetValue(pid, out var prev) ? (t - prev).TotalSeconds / secs / Environment.ProcessorCount * 100 : 0;
            _cpuPrev[pid] = t;
            return (Math.Clamp(cpu, 0, 100), p.WorkingSet64);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return null; }
    }

    private void RefreshBackground(double secs)
    {
        var rows = new List<(string Name, string Title, long Mem, double Cpu)>();
        foreach (var (name, title) in Watched)
        {
            var procs = Process.GetProcessesByName(name);
            if (procs.Length == 0) continue;
            long mem = 0; double cpu = 0;
            foreach (var p in procs)
                using (p)
                {
                    try { mem += p.WorkingSet64; } catch (InvalidOperationException) { }
                    if (ProcCpu(p.Id, secs) is var (c, _)) cpu += c;
                }
            rows.Add((name, title, mem, cpu));
        }
        var top = rows.OrderByDescending(r => IsDiscord(r.Name)).ThenByDescending(r => r.Mem).Take(5).ToList();
        foreach (var gone in Background.Where(b => top.All(t => t.Name != b.Name)).ToList()) Background.Remove(gone);
        foreach (var r in top)
        {
            var row = Background.FirstOrDefault(b => b.Name == r.Name);
            if (row is null) { row = new BgApp(r.Name, r.Title); Background.Add(row); }
            row.Detail = $"{(r.Mem >= 1073741824 ? $"{r.Mem / 1073741824.0:0.0} GB" : $"{r.Mem / 1048576} MB")} · {r.Cpu:0} % CPU";
        }
    }

    private static long OwnMemoryMb()
    {
        try
        {
            using var me = Process.GetCurrentProcess();
            using var pc = new PerformanceCounter("Process", "Working Set - Private", me.ProcessName, readOnly: true);
            return (long)pc.NextValue() / 1048576;
        }
        catch (Exception e) when (e is InvalidOperationException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            using var me = Process.GetCurrentProcess();
            return me.PrivateMemorySize64 / 1048576;
        }
    }

    [RelayCommand]
    private void CloseApp(BgApp app)
    {
        if (app.Stays) return;
        try { CloseAppCore(app); }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        { Message = $"{app.Title} no se pudo cerrar: {e.Message}"; }
    }

    private void CloseAppCore(BgApp app)
    {
        int closed = 0;
        if (app.Name == "OneDrive")
        {
            var exe = Process.GetProcessesByName("OneDrive").Select(p => { try { return p.MainModule?.FileName; } catch (Exception) { return null; } finally { p.Dispose(); } })
                .FirstOrDefault(f => f is not null);
            if (exe is not null) { Process.Start(new ProcessStartInfo(exe, "/shutdown") { UseShellExecute = false })?.Dispose(); closed = 1; }
        }
        else
        {
            foreach (var p in Process.GetProcessesByName(app.Name))
                using (p)
                {
                    try { if (p.MainWindowHandle != 0 && p.CloseMainWindow()) closed++; } catch (InvalidOperationException) { }
                }
        }
        Message = closed > 0 ? $"{app.Title}: se le pidió cerrarse (como pulsar la X)." : $"{app.Title} no tiene ventana abierta; ciérralo desde su icono de la bandeja.";
    }
}
