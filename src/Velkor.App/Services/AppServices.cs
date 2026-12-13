using System.Net;
using Velkor.Core.Capabilities;
using Velkor.Core.Games;
using Velkor.Core.GameMode;
using Velkor.Core.Hardware;
using Velkor.Core.Journal;
using Velkor.Core.Network;
using Velkor.Core.Sessions;
using Velkor.Windows;
using Velkor.Windows.Capabilities;
using Velkor.Windows.Changes;
using Velkor.Windows.Games;
using Velkor.Windows.Hardware;
using Velkor.Windows.Journal;
using Velkor.Windows.Network;

namespace Velkor.App.Services;

/// <summary>Une todas las piezas y reacciona a los juegos que se abren y cierran.</summary>
public sealed class AppServices : IDisposable
{
    private static readonly IPAddress InternetProbe = IPAddress.Parse("1.1.1.1");
    private const string EnergySession = "energia-persistente";

    private readonly ISettingsStore _settingsStore = new JsonSettingsStore(AppPaths.Settings);
    private readonly EtwGameServerLocator _locator = new();
    private readonly CancellationTokenSource _cts = new();
    private ProcessWatcher? _watcher;

    public OsInfo Os { get; }
    public HardwareInfo Hardware { get; }
    public PcProfile Profile { get; }
    public AppSettings Settings { get; private set; }
    public ChangeJournal Journal { get; }
    public GameCatalog Catalog { get; } = GameCatalog.LoadEmbedded();
    public RunningGames Running { get; } = new();
    public GameModeOrchestrator Orchestrator { get; }
    public PingMonitor Monitor { get; }
    public SessionRecorder Recorder { get; }
    public ISessionStore Sessions { get; } = new JsonSessionStore(AppPaths.Sessions);
    public SystemMeters Meters { get; } = new();
    public IReadOnlyList<GameEntry> Installed { get; private set; } = [];
    public IReadOnlyList<string> Launchers { get; private set; } = [];
    public int StartupReverted { get; private set; }

    public string PingTargetLabel { get; private set; } = "Internet";
    public bool GameModeActive => Orchestrator.IsActive;

    public event Action? StateChanged;
    public event Action<PingStats>? PingUpdated;

    public AppServices()
    {
        Os = new OsInfoReader().Read();
        Hardware = new WmiHardwareReader().Read();
        Profile = ProfileClassifier.Classify(Hardware);
        Settings = _settingsStore.Load();
        foreach (var g in Settings.CustomGames) Catalog.AddCustom(new GameEntry(g.Id, g.Name, [Path.GetFileName(g.ExePath)], "Agregado por ti"));

        Journal = new ChangeJournal(new JsonJournalStore(), Settings.DryRun, ChangeFactory.Rehydrate);
        var pinger = new IcmpTcpPinger();
        _pinger = pinger;
        var backup = new DryRunAwareBackup(new BackupService(Os.HasSystemRestore), () => Journal.DryRun);
        Orchestrator = new GameModeOrchestrator(Journal, backup, new ActivationProbe(Hardware, Profile, pinger, _locator), new ChangeFactory(Hardware));
        Monitor = new PingMonitor(pinger, TimeProvider.System);
        Recorder = new SessionRecorder(Sessions, TimeProvider.System);
    }

    public void Start()
    {
        StartupReverted = Journal.RevertPendingOnStartup();
        if (Settings.PersistentPower is { } p) ApplyPersistentPower(p);

        _locator.Start();
        Running.FirstGameStarted += OnFirstGameStarted;
        Running.LastGameExited += OnLastGameExited;
        _watcher = new ProcessWatcher(Os.HasWmiProcessTrace);
        _watcher.Started += (pid, name) => { if (Catalog.Match(name) is { } g) Running.OnStarted(pid, g); };
        _watcher.Exited += Running.OnExited;
        _watcher.Start();

        Monitor.Updated += s =>
        {
            var last = Monitor.Samples.LastOrDefault();
            if (last is not null && Monitor.Target is { } target) _targets.Report(target, last.Ms);
            if (Recorder.Recording && last is not null) Recorder.Observe(last, s.MedianMs);
            PingUpdated?.Invoke(s);
        };
        _ = Monitor.RunAsync(PingTarget, _cts.Token);

        _ = Task.Run(() =>
        {
            Installed = LibraryScanner.FindInstalled(Catalog);
            Launchers = LibraryScanner.Launchers();
            StateChanged?.Invoke();
        });
    }

    private readonly IPinger _pinger;
    private readonly PingTargetSelector _targets = new(InternetProbe);
    private readonly Dictionary<string, RegionTarget?> _regions = [];

    private IPAddress PingTarget()
    {
        var cur = Running.Current;
        IPAddress? server = cur is { } c ? _locator.FindServer(c.Pid) : null;
        RegionTarget? region = null;
        if (cur is { Game: { PingRegions.Count: > 0 } g })
        {
            lock (_regions)
                if (!_regions.TryGetValue(g.Id, out region)) { _regions[g.Id] = null; _ = MeasureRegionsAsync(g); }
        }
        var t = _targets.Choose(cur?.Game, server, region);
        PingTargetLabel = t.Label;
        return t.Address;
    }

    /// <summary>Una sola vez por juego: mide cada región oficial y se queda con la más cercana.</summary>
    private async Task MeasureRegionsAsync(GameEntry game)
    {
        var measured = new List<RegionMeasurement>();
        foreach (var (name, host) in game.PingRegions!)
        {
            try
            {
                var ip = (await Dns.GetHostAddressesAsync(host, _cts.Token)).FirstOrDefault(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork);
                if (ip is null) continue;
                var samples = new List<int?>();
                for (int i = 0; i < 3; i++) samples.Add(await _pinger.PingAsync(ip, _cts.Token));
                measured.Add(new RegionMeasurement(name, ip, samples));
            }
            catch (Exception e) when (e is System.Net.Sockets.SocketException or OperationCanceledException) { }
        }
        var best = RegionPicker.Closest(measured);
        lock (_regions) _regions[game.Id] = best is null ? null : new RegionTarget(best.Name, best.Address);
    }

    public GameModeSettings CurrentGameSettings => SettingsResolver.For(Settings, Running.Current?.Game.Id);

    public GameModeContext Context(GameModeSettings s) =>
        new(s, SettingsResolver.GameModeOwnsPower(Settings), Running.Current?.Game, Running.Current?.Pid, Profile, Os);

    public async Task<ActivationReport> ActivateAsync(GameModeSettings s, IProgress<ActivationStep> progress, CancellationToken ct)
    {
        var r = await Orchestrator.ActivateAsync(Context(s), progress, ct);
        StateChanged?.Invoke();
        return r;
    }

    public void Deactivate()
    {
        Orchestrator.Deactivate();
        StateChanged?.Invoke();
    }

    private async void OnFirstGameStarted(GameEntry game, int pid)
    {
        Recorder.Start(game, ActivationProbe.ActiveConnection().Kind);
        var s = SettingsResolver.For(Settings, game.Id);
        if (s.AutoActivate || Orchestrator.IsActive)
        {
            await Task.Delay(TimeSpan.FromSeconds(3)); // deja que el juego arranque
            await ActivateAsync(s, new Progress<ActivationStep>(), CancellationToken.None);
        }
        StateChanged?.Invoke();
    }

    private void OnLastGameExited()
    {
        Recorder.Stop();
        Deactivate(); // todo vuelve a como estaba
    }

    public void SaveSettings(AppSettings s)
    {
        Settings = s;
        Journal.DryRun = s.DryRun;
        _settingsStore.Save(s);
        StateChanged?.Invoke();
    }

    public void SaveGameMode(GameModeSettings g) => SaveSettings(Settings with { GameMode = g });

    /// <summary>Energía “hasta que yo lo detenga”. null = detener y volver al plan anterior.</summary>
    public void SetPersistentPower(PowerLevel? level)
    {
        Journal.RevertSession(EnergySession);
        if (level is { } l && l != PowerLevel.Normal) ApplyPersistentPower(l);
        SaveSettings(Settings with { PersistentPower = level is PowerLevel.Normal ? null : level });
    }

    private void ApplyPersistentPower(PowerLevel level) =>
        Journal.Apply(new PowerPlanChange(level), EnergySession);

    public string? ActivePowerScheme()
    {
        try { return PowerPlanChange.ActiveScheme(); } catch (Exception) { return null; }
    }

    public void AddCustomGame(string exePath)
    {
        string name = Path.GetFileNameWithoutExtension(exePath);
        var g = new CustomGame("custom-" + name.ToLowerInvariant(), name, exePath);
        Catalog.AddCustom(new GameEntry(g.Id, g.Name, [Path.GetFileName(exePath)], "Agregado por ti"));
        SaveSettings(Settings with { CustomGames = [.. Settings.CustomGames.Where(c => c.Id != g.Id), g] });
    }

    /// <summary>Al salir de Velkor se deshace el Modo Juego (la energía persistente se queda).</summary>
    public void Shutdown()
    {
        _cts.Cancel();
        if (Orchestrator.IsActive) Orchestrator.Deactivate();
    }

    public void Dispose()
    {
        _watcher?.Dispose();
        _locator.Dispose();
        Meters.Dispose();
        _cts.Dispose();
    }
}

/// <summary>En modo prueba no se toca nada, así que tampoco se crea un punto de restauración.</summary>
internal sealed class DryRunAwareBackup(IBackupService inner, Func<bool> dryRun) : IBackupService
{
    public Task<BackupResult> CreateAsync(string label, CancellationToken ct = default) => dryRun()
        ? Task.FromResult(new BackupResult(true, "Modo prueba", "Modo prueba: no se cambió nada, no hizo falta copia"))
        : inner.CreateAsync(label, ct);
}
