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
    public PcProfile DetectedProfile { get; }

    /// <summary>El perfil detectado, o el que el usuario eligió en Rendimiento.</summary>
    public PcProfile Profile => Enum.TryParse<PcProfile>(Settings.P.ProfileOverride, out var p) ? p : DetectedProfile;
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
        DetectedProfile = ProfileClassifier.Classify(Hardware);
        Settings = _settingsStore.Load();
        foreach (var g in Settings.CustomGames) Catalog.AddCustom(new GameEntry(g.Id, g.Name, [Path.GetFileName(g.ExePath)], "Agregado por ti"));

        Journal = new ChangeJournal(new JsonJournalStore(), Settings.DryRun, ChangeFactory.Rehydrate);
        var pinger = new IcmpTcpPinger();
        _pinger = pinger;
        var backup = Backup = new DryRunAwareBackup(
            new ThrottledBackup(new BackupService(Os.HasSystemRestore), new FileBackupStamp(), TimeProvider.System),
            () => Journal.DryRun);
        Orchestrator = new GameModeOrchestrator(Journal, backup, new ActivationProbe(Hardware, DetectedProfile, pinger, _locator), new ChangeFactory(Hardware));
        Monitor = new PingMonitor(pinger, TimeProvider.System);
        Recorder = new SessionRecorder(Sessions, TimeProvider.System);
        DnsMgr = new DnsManager(this);
        AdBlock = new AdBlocker(this);
    }

    public DnsManager DnsMgr { get; }
    public AdBlocker AdBlock { get; }
    public Updater Updates { get; } = new();

    /// <summary>Punto de restauración (como mucho uno al día, nada en modo prueba).</summary>
    public IBackupService Backup { get; }

    public DateTimeOffset? LastBackup => new FileBackupStamp().Last;

    public void Start()
    {
        StartupReverted = Journal.RevertPendingOnStartup(ChangeJournal.IsPersistentSession);
        if (Settings.PersistentPower is { } p) ApplyPersistentPower(p);

        _locator.Start();
        if (Settings.P.AdBlock) _ = Task.Run(() => AdBlock.EnableAsync(_cts.Token));
        Running.FirstGameStarted += OnFirstGameStarted;
        Running.LastGameExited += OnLastGameExited;
        _watcher = new ProcessWatcher(Os.HasWmiProcessTrace);
        _watcher.Started += (pid, name) => { if (Catalog.Match(name) is { } g) Running.OnStarted(pid, g); };
        _watcher.Exited += Running.OnExited;
        _watcher.Start();

        Monitor.Updated += s =>
        {
            if (Monitor.Target is { } target) _targets.Report(target, Monitor.LastResult);
            var last = Monitor.Samples.LastOrDefault();
            if (Recorder.Recording && last is not null && s.HasData) Recorder.Observe(last, s.MedianMs);
            PingUpdated?.Invoke(s);
        };
        _ = Monitor.RunAsync(PingTarget, _cts.Token);

        _ = Task.Run(() => DnsMgr.RunAutoAsync(_cts.Token)); // fuera de la ventana: netsh no la congela
        _ = Task.Run(() => CheckUpdatesLoopAsync(_cts.Token));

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
    /// <summary>La región elegida a mano para un juego cambió: se vuelve a decidir a dónde medir.</summary>
    public void ResetRegion(string gameId)
    {
        lock (_regions) _regions.Remove(gameId);
    }

    private async Task MeasureRegionsAsync(GameEntry game)
    {
        var measured = new List<RegionMeasurement>();
        // Elegida a mano (la misma que en el juego): solo esa. Si no, todas y se queda la más cercana.
        var regions = Settings.P.PingRegion?.GetValueOrDefault(game.Id) is { } chosen && game.PingRegions!.ContainsKey(chosen)
            ? game.PingRegions.Where(r => r.Key == chosen)
            : game.PingRegions!;
        foreach (var (name, host) in regions)
        {
            try
            {
                var ip = (await Dns.GetHostAddressesAsync(host, _cts.Token)).FirstOrDefault(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork);
                if (ip is null) continue;
                var samples = new List<int?>();
                for (int i = 0; i < 6; i++) samples.Add(await _pinger.PingAsync(ip, _cts.Token));
                measured.Add(new RegionMeasurement(name, ip, samples));
            }
            catch (Exception e) when (e is System.Net.Sockets.SocketException or OperationCanceledException) { }
        }
        var best = RegionPicker.Closest(measured);
        lock (_regions) _regions[game.Id] = best is null ? null : new RegionTarget(best.Name, best.Address);
    }

    /// <summary>Al minuto de abrir y luego cada 6 horas: ¿hay versión nueva en GitHub?</summary>
    private async Task CheckUpdatesLoopAsync(CancellationToken ct)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(30), ct);
            using var timer = new PeriodicTimer(TimeSpan.FromHours(6));
            do { await Updates.CheckAsync(ct); } while (await timer.WaitForNextTickAsync(ct));
        }
        catch (OperationCanceledException) { }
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
        // async void: cualquier error aquí tumbaría la app sin deshacer nada, así que se atrapa todo.
        try
        {
            Recorder.Start(game, ActivationProbe.ActiveConnection().Kind);
            var s = SettingsResolver.For(Settings, game.Id);
            if (s.AutoActivate || Orchestrator.IsActive)
            {
                await Task.Delay(TimeSpan.FromSeconds(3), _cts.Token); // deja que el juego arranque
                if (!Running.IsRunning(pid)) return; // se cerró en esos 3 s: no se activa nada
                await ActivateAsync(s, new Progress<ActivationStep>(), _cts.Token);
                if (Running.Current is null) Deactivate(); // se cerró mientras se activaba
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception)
        {
            try { Deactivate(); } catch (Exception) { /* ya se intentó dejarlo todo como estaba */ }
        }
        finally { StateChanged?.Invoke(); }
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
        // Si el Modo Juego tiene el plan de energía, se le quita primero: así la energía fija guarda
        // el plan de verdad de antes (no el del juego) y al cerrar el juego no se pierde.
        if (Orchestrator.SessionId is { } gameSession) Journal.RevertKind(gameSession, "power");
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
        AdBlock.Disable(remember: false); // la DNS vuelve a como estaba; al abrir Velkor se enciende otra vez
        if (Orchestrator.IsActive) Orchestrator.Deactivate();
    }

    public void Dispose()
    {
        AdBlock.Dispose();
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

/// <summary>Hora del último punto de restauración, en %LOCALAPPDATA%\Velkor\backups\ultimo-punto.txt.</summary>
internal sealed class FileBackupStamp : IBackupStamp
{
    private static string File => Path.Combine(AppPaths.Backups, "ultimo-punto.txt");

    public DateTimeOffset? Last
    {
        get
        {
            try { return DateTimeOffset.TryParse(System.IO.File.ReadAllText(File), out var t) ? t : null; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
        }
        set
        {
            try { AppPaths.WriteAtomic(File, value?.ToString("O") ?? ""); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }
}
