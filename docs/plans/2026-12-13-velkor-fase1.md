# Velkor Fase 1 (Núcleo) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Una app WPF que mide ping/jitter/pérdida en vivo, detecta juegos, activa el Modo Juego (botón con ventana de 3 pasos o automático), gestiona Energía, guarda copia de cada cambio y lo deshace al cerrar el juego.

**Architecture:** `Velkor.Core` (lógica pura, sin Windows, 100 % testeable) · `Velkor.Windows` (adaptadores al sistema detrás de interfaces de Core) · `Velkor.App` (WPF MVVM, CommunityToolkit.Mvvm) · `Velkor.Tests` (xUnit, solo Core + fakes). Todo cambio al sistema es un `IChange` registrado en el `ChangeJournal` antes de aplicarse.

**Tech Stack:** C# 14, .NET 10, WPF, CommunityToolkit.Mvvm, System.Management (WMI), xUnit.

**Spec:** `E:\Claude\velkor\docs\specs\2026-12-13-velkor-diseno.md`

## Global Constraints
- `net10.0` (Core) y `net10.0-windows10.0.17763.0` con `SupportedOSPlatformVersion` **10.0.14393.0** (App/Windows).
- Publicación autocontenida para `win-x64`, `win-x86`, `win-arm64`.
- Manifiesto `requireAdministrator`; `supportedOS` Windows 10/11.
- Datos en `%LOCALAPPDATA%\Velkor\` (settings.json, journal\, sessions\).
- Nunca inyectar en juegos, leer su memoria ni tocar sus archivos.
- Prioridad máxima permitida: `High` (nunca `RealTime`). Discord nunca se cierra.
- Pico = ping > 80 ms **o** > 2 × mediana de la ventana de 60 s.
- Perfil: Básico si RAM ≤ 8 GB, o gráficos integrados, o ≤ 4 hilos; Potente si RAM ≥ 16 GB y gráfica dedicada; si no, Equilibrado.
- Medición imposible → “sin datos”, nunca un número inventado.
- Modo prueba (`DryRun`): el journal anota, `IChange.Apply` no se llama. Activado por defecto en Debug.
- Textos de la UI en español (de los frames de Figma), colores: bg/app #0B0F17, surface #121826, surface-2 #1A2233, border #243049, text #E8EDF7, text-2 #8A96AD, accent #22E5A0, blue #3B82F6, warn #F5B841, danger #FF5470.

## Review Focus
1. **La app se cierra o se cuelga con el juego abierto** → al reiniciar, el journal tiene cambios “activos” sin revertir: se revierten al arrancar (Task 3, test `PendingChanges_AreRevertedOnStartup`).
6. **Windows modificado sin una pieza** (sin Restaurar sistema, sin WMI de procesos, sin servicio DoSvc) → la opción se marca no disponible con motivo y lo demás funciona (Tasks 2, 3, 7, 9).
2. **Un cambio falla a mitad** (p. ej. powercfg devuelve error) → los ya aplicados se revierten y el informe lo dice (Task 9, `Activate_WhenOneChangeFails_RevertsAppliedOnes`).
3. **Servidor que no responde a ICMP** → ping “sin datos”, no 0 ms ni pico (Task 4, `AllTimeouts_ReportsNoData`).
4. **Dos juegos abiertos / el mismo exe dos veces** → Modo Juego se desactiva solo cuando se cierra el último (Task 7, `Deactivates_OnlyAfterLastGameExits`).
5. **Energía persistente activa** → al cerrar el juego no se revierte el plan (Task 8, `PersistentEnergy_IsNotRevertedOnGameExit`).

---

### Task 1: Solución, proyectos y git

**Files:**
- Create: `E:\Claude\velkor\Velkor.slnx`, `Directory.Build.props`, `.gitignore`, `src\Velkor.Core\Velkor.Core.csproj`, `src\Velkor.Windows\Velkor.Windows.csproj`, `src\Velkor.App\Velkor.App.csproj`, `src\Velkor.App\app.manifest`, `tests\Velkor.Tests\Velkor.Tests.csproj`

- [ ] `git init`; `dotnet new` classlib ×2, wpf, xunit; referencias App→Windows→Core, Tests→Core.
- [ ] `Directory.Build.props`: `Nullable enable`, `ImplicitUsings enable`, `TreatWarningsAsErrors true`, `LangVersion latest`.
- [ ] App: `UseWindowsForms true` (NotifyIcon), `ApplicationManifest app.manifest`, `RuntimeIdentifiers win-x64;win-x86;win-arm64`, `SelfContained true` solo al publicar.
- [ ] Run `dotnet build` → `Build succeeded. 0 Warning(s)`; `dotnet test` → pasa la prueba de plantilla.
- [ ] Commit `chore: estructura de la solución`.

### Task 2: Capacidades del sistema

**Files:** Create `src\Velkor.Core\Capabilities\OsInfo.cs`, `Capability.cs`, `CapabilityRules.cs`; `src\Velkor.Windows\Capabilities\OsInfoReader.cs`; Test `tests\Velkor.Tests\CapabilityRulesTests.cs`

**Interfaces:**
- Produces: `record OsInfo(int Build, string Edition, Architecture Arch, bool HasWifi, bool HasBattery, bool IsAdmin)`; `enum Capability { UltimatePowerPlan, QosPerAppPolicy, Recall, WifiTweaks, BatteryWarning, SystemRestore, WmiProcessTrace, DeliveryOptimization }`; `OsInfo` añade `bool HasSystemRestore, bool HasWmiProcessTrace, bool HasDeliveryOptimization, bool IsModifiedWindows``; `static CapabilityStatus CapabilityRules.Check(Capability c, OsInfo os)` con `record CapabilityStatus(bool Available, string? Reason)`; `interface IOsInfoReader { OsInfo Read(); }`.

- [ ] Tests: `Recall_RequiresBuild26100` (25H2=26200 → true, 22631 → false, Reason “Solo en Windows 11 24H2 o posterior”); `WifiTweaks_HiddenWithoutWifi`; `QosPerApp_Home_UsesFallback` (Edition "Core" → Available false, Reason “No disponible en Windows Home”); `Build14393_IsSupported`; `ModifiedWindows_WithoutSystemRestore_ReportsReason` (“Restaurar sistema no está en tu Windows”).
- [ ] Implementar reglas; `OsInfoReader` lee `HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion` (`CurrentBuildNumber`, `EditionID`), `RuntimeInformation.OSArchitecture`, `NetworkInterface` (Wireless80211), WMI `Win32_Battery`.
- [ ] `dotnet test` PASS; commit `feat: detección de capacidades`.

### Task 3: Journal de cambios, modo prueba y copia previa

**Files:** Create `src\Velkor.Core\Journal\IChange.cs`, `ChangeRecord.cs`, `ChangeJournal.cs`, `IJournalStore.cs`, `IBackupService.cs`; `src\Velkor.Windows\Journal\JsonJournalStore.cs`, `RestorePointBackupService.cs`; Test `ChangeJournalTests.cs`

**Interfaces:**
- Produces: `interface IChange { string Id; string Group; string Description; ChangeState Capture(); void Apply(); void Revert(ChangeState before); }` (`record ChangeState(string Json)`); `class ChangeJournal(IJournalStore store, bool dryRun)` con `ApplyResult Apply(IChange c, string sessionId)`, `void RevertSession(string sessionId)`, `void RevertPendingOnStartup()`, `IReadOnlyList<ChangeRecord> History`; `record ApplyResult(bool Applied, bool Simulated, string? Error)`; `interface IBackupService { Task<BackupResult> CreateAsync(string label); }`.
- Orden de `Apply`: `Capture` → guardar registro `Pending` → `Apply` (si no DryRun) → marcar `Active`. Al revertir: `Revert(before)` → `Reverted`.

- [ ] Tests con `FakeChange` y `InMemoryJournalStore`: `Apply_StoresBeforeStateBeforeApplying`; `DryRun_RecordsButDoesNotApply` (Simulated true, `FakeChange.Applied` false); `RevertSession_RevertsInReverseOrder`; `PendingChanges_AreRevertedOnStartup`; `Apply_WhenChangeThrows_ReturnsErrorAndKeepsNothingActive`.
- [ ] Implementar. `JsonJournalStore` escribe `%LOCALAPPDATA%\Velkor\journal\{sessionId}.json` con escritura atómica (archivo .tmp + `File.Move` overwrite).
- [ ] `RestorePointBackupService`: WMI `root\default:SystemRestore.CreateRestorePoint(label, 12, 100)`; antes pone `HKLM\...\SystemRestore\SystemRestorePointCreationFrequency=0` (registrado como IChange); si la clase WMI no existe (Windows modificado) usa `RegistryExportBackupService` (`reg export` de las claves que se van a tocar a `%LOCALAPPDATA%\\Velkor\\backups\\`) y lo indica; si la protección está apagada devuelve `BackupResult(false, "La Protección del sistema está desactivada")` y la UI pregunta.
- [ ] `dotnet test` PASS; commit `feat: journal de cambios y copias`.

### Task 4: Estadísticas de ping

**Files:** Create `src\Velkor.Core\Network\PingSample.cs`, `PingWindow.cs`; Test `PingWindowTests.cs`

**Interfaces:** Produces `record PingSample(DateTimeOffset At, int? Ms)` (null = sin respuesta); `class PingWindow(TimeSpan length)` con `void Add(PingSample s)`, `PingStats Stats`; `record PingStats(int? CurrentMs, int? MedianMs, int? JitterMs, double LossPercent, int Spikes, bool HasData)`.

- [ ] Tests: `Jitter_IsMeanAbsDiffOfConsecutive` ([20,30,20] → 10); `Loss_CountsNulls` (1 de 4 → 25.0); `Spike_Over80ms`; `Spike_Over2xMedian` (mediana 20, muestra 45 → pico); `AllTimeouts_ReportsNoData` (HasData false, Spikes 0); `OldSamples_FallOutOfWindow`.
- [ ] Implementar; `dotnet test` PASS; commit `feat: estadísticas de ping`.

### Task 5: Medidor de ping y descubrimiento del servidor

**Files:** Create `src\Velkor.Core\Network\IPinger.cs`, `PingMonitor.cs`; `src\Velkor.Windows\Network\IcmpTcpPinger.cs`, `GameServerLocator.cs`; Test `PingMonitorTests.cs`

**Interfaces:** Produces `interface IPinger { Task<int?> PingAsync(IPAddress ip, CancellationToken ct); }`; `class PingMonitor(IPinger pinger, TimeProvider time)` con `Task RunAsync(IPAddress target, CancellationToken ct)`, `event Action<PingStats> Updated`, intervalo 1 s, ventana 60 s; `interface IGameServerLocator { IPAddress? FindServer(int processId); }`.
- `IcmpTcpPinger`: ICMP (timeout 1000 ms); si 3 ICMP seguidos fallan, prueba TCP connect al puerto 443 y mide el handshake; si también falla → null.
- `GameServerLocator`: `GetExtendedUdpTable`/`GetExtendedTcpTable` (iphlpapi P/Invoke) filtrando por PID; elige la IP remota pública con más tráfico reciente; sin resultado → null (la UI muestra “Buscando el servidor…”). Fallback a `1.1.1.1` solo como “Internet”, etiquetado así.

- [ ] Tests con `FakeTimeProvider` y `FakePinger`: `EmitsStatsEverySecond`; `NullPings_ProduceLossNotSpikes`.
- [ ] Implementar; `dotnet test` PASS; commit `feat: monitor de ping`.

### Task 6: Perfil del equipo

**Files:** Create `src\Velkor.Core\Hardware\HardwareInfo.cs`, `ProfileClassifier.cs`; `src\Velkor.Windows\Hardware\WmiHardwareReader.cs`, `SystemMeters.cs`; Test `ProfileClassifierTests.cs`

**Interfaces:** Produces `record HardwareInfo(string Cpu, int Threads, double RamGb, string Gpu, bool DedicatedGpu, bool HasSsd)`; `enum PcProfile { Basico, Equilibrado, Potente }`; `static PcProfile ProfileClassifier.Classify(HardwareInfo h)`; `interface ISystemMeters { SystemSnapshot Read(); }` con `record SystemSnapshot(double CpuPercent, double RamUsedGb, double RamTotalGb, double? GpuPercent, double? CpuTempC, double DiskFreeGb)` (null = sin sensor).

- [ ] Tests: `I3_8GB_Integrated_IsBasico`; `Ryzen_32GB_Dedicated_IsPotente`; `16GB_Integrated_IsEquilibrado`; `4Threads_IsBasico`.
- [ ] `DedicatedGpu`: `Win32_VideoController.AdapterRAM ≥ 2 GB` y nombre no contiene “Intel(R) UHD/HD/Iris” ni “Radeon(TM) Graphics”. GPU % por contador “GPU Engine” (null si no existe); temperatura: null en fase 1.
- [ ] `dotnet test` PASS; commit `feat: perfil del equipo`.

### Task 7: Catálogo de juegos y detección

**Files:** Create `src\Velkor.Core\Games\GameEntry.cs`, `GameCatalog.cs`, `RunningGames.cs`, `src\Velkor.Core\Games\games.json` (EmbeddedResource); `src\Velkor.Windows\Games\ProcessWatcher.cs`, `LibraryScanner.cs`; Test `GameCatalogTests.cs`, `RunningGamesTests.cs`

**Interfaces:** Produces `record GameEntry(string Id, string Name, string[] Exes, string Store)`; `class GameCatalog` con `static GameCatalog LoadEmbedded()`, `GameEntry? Match(string exeName)` (sin distinguir mayúsculas, sin ruta), `void AddCustom(GameEntry g)`; `class RunningGames` con `void OnStarted(int pid, GameEntry g)`, `void OnExited(int pid)`, `event Action<GameEntry> FirstGameStarted`, `event Action LastGameExited`; `interface IProcessWatcher { event Action<int,string> Started; event Action<int> Exited; }`.
- `games.json`: los 38 juegos del spec §4 con sus exes reales (p. ej. Fortnite `FortniteClient-Win64-Shipping.exe`, Warzone `cod.exe`, Valorant `VALORANT-Win64-Shipping.exe`, CS2 `cs2.exe`).
- `ProcessWatcher`: WMI `Win32_ProcessStartTrace`/`StopTrace`; si no existe (Windows modificado) sondea `Process.GetProcesses()` cada 3 s; al iniciar, también escanea procesos ya abiertos.
- `LibraryScanner`: cuenta juegos instalados (Steam `libraryfolders.vdf` + `appmanifest`, Epic `%ProgramData%\Epic\EpicGamesLauncher\Data\Manifests\*.item`); lo que no encuentra simplemente no cuenta.

- [ ] Tests: `Match_IsCaseInsensitive`; `Catalog_Has38Games`; `Deactivates_OnlyAfterLastGameExits` (2 pids → 1 salida no dispara, 2ª sí); `SamePidExitTwice_DoesNotFireTwice`.
- [ ] `dotnet test` PASS; commit `feat: detección de juegos`.

### Task 8: Configuración del Modo Juego y reglas de coherencia

**Files:** Create `src\Velkor.Core\GameMode\GameModeSettings.cs`, `SettingsResolver.cs`, `ISettingsStore.cs`; `src\Velkor.Windows\Settings\JsonSettingsStore.cs`; Test `SettingsResolverTests.cs`

**Interfaces:** Produces `enum PowerLevel { Normal, Alto, Maximo }`; `record GameModeSettings(PowerLevel Power, bool FocusPc, bool OptimizeNetwork, bool AutoDns, bool PauseDownloads, bool CloseBackgroundApps, bool Overlay, bool SkipDialog, bool AutoActivate)` con `static Default` (Máximo, todo true salvo CloseBackgroundApps=false, SkipDialog=false, AutoActivate=true); `record AppSettings(GameModeSettings GameMode, Dictionary<string,GameModeSettings> PerGame, PowerLevel? PersistentPower, bool DryRun)`; `static GameModeSettings SettingsResolver.For(AppSettings s, string? gameId)`; `static bool SettingsResolver.ShouldShowDialog(AppSettings s, ActivationSource src)` con `enum ActivationSource { Button, Automatic }`; `interface ISettingsStore { AppSettings Load(); void Save(AppSettings s); }`.

- [ ] Tests: `PerGame_OverridesGeneral`; `Automatic_NeverShowsDialog`; `Button_ShowsDialogUnlessSkip`; `PersistentEnergy_IsNotRevertedOnGameExit` (resolver marca `Power` como `PersistentAlreadyActive` → el orquestador no crea el cambio de energía); `MissingFile_LoadsDefaults`; `CorruptFile_LoadsDefaultsAndKeepsBackup` (renombra a `settings.bad.json`).
- [ ] `dotnet test` PASS; commit `feat: configuración del Modo Juego`.

### Task 9: Cambios del sistema y orquestador del Modo Juego

**Files:** Create `src\Velkor.Core\GameMode\GameModeOrchestrator.cs`, `ActivationReport.cs`, `IChangeFactory.cs`; `src\Velkor.Windows\Changes\ProcessPriorityChange.cs`, `PowerPlanChange.cs`, `VisualEffectsChange.cs`, `DownloadThrottleChange.cs`, `BackgroundAppsChange.cs`, `ChangeFactory.cs`, `PowerShellRunner.cs`; Test `GameModeOrchestratorTests.cs`

**Interfaces:**
- Consumes: `ChangeJournal`, `IBackupService`, `GameModeSettings`, `CapabilityRules`, `PcProfile`.
- Produces: `interface IChangeFactory { IEnumerable<(IChange? change, string? skippedReason)> Build(GameModeSettings s, GameEntry? game, int? pid, PcProfile p, OsInfo os); }`; `class GameModeOrchestrator` con `Task<ActivationReport> ActivateAsync(GameModeSettings s, GameEntry? game, int? pid, IProgress<ActivationStep> progress, CancellationToken ct)`, `void Deactivate()`, `bool IsActive`; `record ActivationStep(int Index, int Total, string Title, string Detail, StepState State)`; `record ActivationReport(IReadOnlyList<string> Applied, IReadOnlyList<string> Skipped, string? BackupLabel, bool Simulated)`.
- Pasos del progreso (ventana 2): Tu equipo · Tu conexión · DNS (fase 1: “Se configura en la fase 2”, estado Omitido) · Servidor del juego · Aplicar mejoras.
- Cambios: `ProcessPriorityChange` (`Process.PriorityClass=High`); `PowerPlanChange` (`powercfg /getactivescheme`, `/duplicatescheme e9a42b02-d5df-448d-aa00-03f14749eb61` si falta Máximo, `8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c` Alto, `/setactive`); `VisualEffectsChange` (solo Máximo: `SystemParametersInfo` SPI_SETCLIENTAREAANIMATION/SPI_SETANIMATION + `HKCU\...\Themes\Personalize\EnableTransparency=0`); `DownloadThrottleChange` (`New-NetQosPolicy -Name Velkor_<exe> -AppPathNameMatchCondition <exe> -ThrottleRateActionBitsPerSecond 1MB` para steam/EpicGamesLauncher/Battle.net/OneDrive + `Stop-Service DoSvc` solo si estaba en marcha; en Home → skippedReason); `BackgroundAppsChange` (cierra con `CloseMainWindow` lista de navegadores/Spotify; nunca Discord; Revert no reabre y lo dice).

- [ ] Tests con fakes: `Activate_CreatesBackupFirst`; `Activate_WhenOneChangeFails_RevertsAppliedOnes`; `Deactivate_RevertsSession`; `Cancel_DuringActivation_RevertsAndReportsCancelled`; `SkippedReasons_AppearInReport` (“gráfica dedicada (tu PC usa gráficos integrados)”); `DryRun_ReportsSimulated`.
- [ ] Implementar; `dotnet test` PASS; commit `feat: orquestador del Modo Juego`.

### Task 10: Historial de partidas

**Files:** Create `src\Velkor.Core\Sessions\GameSession.cs`, `SessionRecorder.cs`, `ISessionStore.cs`; `src\Velkor.Windows\Sessions\JsonSessionStore.cs`; Test `SessionRecorderTests.cs`

**Interfaces:** Produces `record GameSession(string GameId, DateTimeOffset Start, DateTimeOffset End, int? AvgPingMs, int Spikes, double LossPercent, string Connection)`; `class SessionRecorder(ISessionStore store, TimeProvider time)` con `void Start(GameEntry g, string connection)`, `void Observe(PingStats s)`, `GameSession? Stop()`.

- [ ] Tests: `Stop_ComputesAverageIgnoringNoData`; `Spikes_AreSummedAcrossWindows` (cuenta picos nuevos, no repetidos entre ventanas); `Stop_WithoutStart_ReturnsNull`.
- [ ] `dotnet test` PASS; commit `feat: historial de partidas`.

### Task 11: Interfaz — tema, ventana principal, Inicio y bandeja

**Files:** Create `src\Velkor.App\Theme\Colors.xaml`, `Typography.xaml`, `Controls.xaml` (Toggle, Chip, Button Primary/Secondary/Danger, Card, NavItem); `MainWindow.xaml(.cs)` (TitleBar propia + Sidebar con 10 secciones; las de fase 2/3 muestran “Próximamente”); `Views\InicioView.xaml`, `ViewModels\InicioViewModel.cs`, `ViewModels\MainViewModel.cs`; `Services\TrayIcon.cs`; `App.xaml(.cs)` (composición manual de dependencias).

- Inicio según Figma 20:1835: tarjeta ping (valor, jitter, pérdida, picos, gráfico 60 s dibujado con `Polyline`, umbral 80 ms discontinuo), “Tu sistema” (CPU, RAM, GPU, disco; temperatura oculta si null), “Optimización” (estados reales de Modo Juego y Energía; resto “Próximamente”), botón **Activar Modo Juego**.
- Fuentes: si existen en `Assets\Fonts\` (Rajdhani, Inter, JetBrains Mono) se usan; si no, `Segoe UI Variable`/`Segoe UI` y `Cascadia Mono`/`Consolas`.
- Al arrancar: `journal.RevertPendingOnStartup()`.
- [ ] Run `dotnet build` 0 warnings; abrir la app (modo prueba) y comparar con el frame de Figma por captura. Commit `feat: ventana principal e Inicio`.

### Task 12: Interfaz — ventana Activar Modo Juego, pantallas Modo Juego y Energía

**Files:** Create `Views\ActivateDialog.xaml(.cs)`, `ViewModels\ActivateDialogViewModel.cs`, `Views\GameModeView.xaml`, `ViewModels\GameModeViewModel.cs`, `Views\EnergyView.xaml`, `ViewModels\EnergyViewModel.cs`

- Ventana: 3 estados (Opciones · Diagnóstico · Listo) como Figma 26:1688 / 26:2152 / 26:2612; “No volver a mostrar esta ventana” guarda `SkipDialog`; Cancelar en paso 2 llama al `CancellationToken`.
- Modo Juego: biblioteca (juegos instalados del `LibraryScanner` + abiertos), “+ Agregar juego” (elige .exe), interruptores ligados a la misma `GameModeSettings`, botón **Opciones de activación** (abre la ventana aunque `SkipDialog`), “Restaurar ahora”.
- Energía: estado actual, 3 planes, “Mantener hasta que yo lo detenga” (`PersistentPower`), “Detener y volver a Equilibrado”.
- [ ] Prueba manual en modo prueba: botón → 3 pasos → informe “Simulado”; marcar casilla → segunda vez sin ventana; abrir `notepad.exe` agregado como juego → se activa solo y se revierte al cerrarlo (ver journal). Commit `feat: ventana de activación, Modo Juego y Energía`.

### Task 13: Publicación

**Files:** Create `src\Velkor.App\Properties\PublishProfiles\win-x64.pubxml`, `win-x86.pubxml`, `win-arm64.pubxml`; `build\publish.ps1`

- [ ] `PublishSingleFile true`, `SelfContained true`, `IncludeNativeLibrariesForSelfExtract true`, `PublishReadyToRun true`.
- [ ] Run `.\build\publish.ps1` → tres carpetas en `artifacts\` con `Velkor.exe`; ejecutar la x64 en esta PC y medir RAM en reposo (objetivo ≤ 80 MB). Commit `build: perfiles de publicación`.
