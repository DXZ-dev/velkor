using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Velkor.Core.Journal;
using Velkor.Windows;
using Velkor.Windows.Journal;

namespace Velkor.App.ViewModels;

public sealed partial class BackupRow(BackupEntry entry) : ObservableObject
{
    public BackupEntry Entry { get; } = entry;
    public string Title => Entry.Title;
    public string When => Entry.When.ToString("d 'de' MMMM, HH:mm", new System.Globalization.CultureInfo("es-ES"));
    public string KindText => Entry.Kind == "restore" ? "Punto de restauración de Windows" : "Copia del registro de Velkor";
}

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private bool _loading = true;

    public SettingsViewModel(MainViewModel main)
    {
        _main = main;
        var svc = main.Services;
        var p = svc.Settings.P;
        _dryRun = svc.Settings.DryRun;
        StartWithWindows = StartupTask.IsEnabled();
        CloseToTray = p.CloseToTray;
        NotifySpikes = p.NotifySpikes;
        Overlay = svc.Settings.GameMode.Overlay;
        OverlayPosition = p.OverlayPosition;
        string ver = typeof(SettingsViewModel).Assembly.GetName().Version?.ToString(3) ?? "0.1.0";
        using var me = Process.GetCurrentProcess();
        About = $"Velkor {ver} · usa {me.PrivateMemorySize64 / 1048576} MB de RAM · Windows {svc.Os.Edition}, compilación {svc.Os.Build}";
        _loading = false;
        _ = LoadBackupsAsync();
    }

    public ObservableCollection<BackupRow> Backups { get; } = [];

    [ObservableProperty] public partial bool StartWithWindows { get; set; }
    [ObservableProperty] public partial bool CloseToTray { get; set; }
    [ObservableProperty] public partial bool NotifySpikes { get; set; }
    [ObservableProperty] public partial bool Overlay { get; set; }
    [ObservableProperty] public partial string OverlayPosition { get; set; } = "ArribaDer";
    [ObservableProperty] public partial string Message { get; set; } = "";
    [ObservableProperty] public partial string BackupsEmpty { get; set; } = "Buscando copias…";
    [ObservableProperty] public partial bool Busy { get; set; }
    public string About { get; }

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
            // Lo simulado nunca cuenta como puesto en Windows (DNS, red, Windows): las pantallas vuelven a leer el estado real.
            svc.Journal.DiscardSimulated();
            _main.ResetViews();
            _main.RefreshFooter();
            OnPropertyChanged();
        }
    }

    private void SavePrefs(Func<Velkor.Core.GameMode.AppPrefs, Velkor.Core.GameMode.AppPrefs> f)
    {
        var svc = _main.Services;
        svc.SaveSettings(svc.Settings with { Prefs = f(svc.Settings.P) });
    }

    partial void OnStartWithWindowsChanged(bool value)
    {
        if (_loading) return;
        string exe = Environment.ProcessPath ?? "";
        string? err = _main.Services.Settings.DryRun ? null : StartupTask.Set(value, exe);
        if (_main.Services.Settings.DryRun) Message = "Modo prueba: Velkor no crea la tarea de inicio.";
        else if (err is null) { SavePrefs(p => p with { StartWithWindows = value }); Message = value ? "Velkor se abrirá solo y minimizado al iniciar Windows." : "Velkor ya no se abre al iniciar Windows."; }
        else { Message = "Windows no dejó cambiarlo: " + err; _loading = true; StartWithWindows = !value; _loading = false; }
    }

    partial void OnCloseToTrayChanged(bool value) { if (!_loading) SavePrefs(p => p with { CloseToTray = value }); }
    partial void OnNotifySpikesChanged(bool value) { if (!_loading) SavePrefs(p => p with { NotifySpikes = value }); }

    partial void OnOverlayChanged(bool value)
    {
        if (_loading) return;
        _main.Services.SaveGameMode(_main.Services.Settings.GameMode with { Overlay = value });
        ((App)Application.Current).RefreshOverlay();
    }

    [RelayCommand]
    private void SetPosition(string pos)
    {
        OverlayPosition = pos;
        SavePrefs(p => p with { OverlayPosition = pos });
        ((App)Application.Current).RefreshOverlay();
    }

    private async Task LoadBackupsAsync()
    {
        var list = await Task.Run(BackupCatalog.List);
        Backups.Clear();
        foreach (var b in list) Backups.Add(new BackupRow(b));
        BackupsEmpty = list.Count == 0 ? "Aún no hay copias. Velkor crea una antes de su primer cambio." : "";
    }

    [RelayCommand]
    private async Task CreateBackupAsync()
    {
        Busy = true;
        Message = "Creando copia…";
        var r = await _main.Services.Backup.CreateAsync("Copia manual de Velkor");
        Message = r.Message ?? (r.Created ? "Copia creada." : "No se pudo crear la copia.");
        await LoadBackupsAsync();
        Busy = false;
    }

    [RelayCommand]
    private void Restore(BackupRow row)
    {
        try { RestoreBackup(row); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException)
        { Message = "No se pudo abrir la copia: " + e.Message; }
    }

    private void RestoreBackup(BackupRow row)
    {
        if (row.Entry.Kind == "restore")
        {
            BackupCatalog.OpenSystemRestore();
            Message = "Se abrió el asistente de Windows: elige el punto y confirma allí. Windows se reinicia al terminar.";
            return;
        }
        if (MessageBox.Show($"¿Volver a poner el registro como estaba el {row.When}? Lo que Velkor cambió después se pierde.",
                "Restaurar copia", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        if (_main.Services.Settings.DryRun) { Message = "Modo prueba: no se restauró nada."; return; }
        int n = BackupCatalog.ImportRegistry(row.Entry.Folder!);
        Message = n > 0 ? $"Restauradas {n} claves del registro. Reinicia la PC para que todo vuelva igual." : "No se pudo restaurar (¿Velkor como administrador?).";
    }

    [RelayCommand]
    private async Task UndoEverythingAsync()
    {
        if (MessageBox.Show("Se deshacen todos los cambios que Velkor hizo: Modo Juego, DNS, red, Windows y energía. También se apagan la DNS automática y la energía fija para que no vuelvan solas. ¿Seguir?",
                "Deshacer todo", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        var svc = _main.Services;
        Busy = true;
        Message = "Deshaciendo… (puede tardar un poco si hay apps que volver a instalar)";
        if (svc.GameModeActive) svc.Deactivate();
        var errors = await Task.Run(svc.Journal.RevertAll);
        // Que no vuelvan solas: ni la energía fija al arrancar ni la DNS automática.
        if (!svc.Settings.DryRun)
            svc.SaveSettings(svc.Settings with { PersistentPower = null, GameMode = svc.Settings.GameMode with { AutoDns = false } });
        svc.DnsMgr.NotifyChanged();
        _main.ResetViews();
        Busy = false;
        Message = errors.Count == 0
            ? (svc.Settings.DryRun ? "Modo prueba: se cerraron los cambios simulados; Windows no se tocó." : "Listo: Windows quedó como estaba antes de Velkor. La DNS automática quedó apagada.")
            : $"Se deshizo casi todo; {errors.Count} cambios no se pudieron deshacer: {string.Join(" · ", errors.Take(3))}";
    }

    [RelayCommand]
    private void ExportReport()
    {
        try { WriteReport(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or System.Security.SecurityException)
        { Message = "No se pudo guardar el informe: " + e.Message; }
    }

    private void WriteReport()
    {
        var svc = _main.Services;
        var sb = new StringBuilder();
        sb.AppendLine($"Informe de Velkor · {DateTime.Now:g}");
        sb.AppendLine(About);
        sb.AppendLine($"Equipo: {svc.Hardware.Cpu} · {svc.Hardware.Threads} hilos · {svc.Hardware.RamGb:0} GB RAM · {svc.Hardware.Gpu} · SSD: {(svc.Hardware.HasSsd ? "sí" : "no")}");
        sb.AppendLine($"Perfil: {svc.Profile} (detectado: {svc.DetectedProfile}) · Modo prueba: {(svc.Settings.DryRun ? "sí" : "no")}");
        sb.AppendLine();
        sb.AppendLine("Cambios activos:");
        var active = svc.Journal.History.Where(h => h.State is ChangeRecordState.Active or ChangeRecordState.Simulated).ToList();
        if (active.Count == 0) sb.AppendLine("  (ninguno)");
        foreach (var h in active) sb.AppendLine($"  [{h.Group}] {h.Description} · {h.State} · {h.SessionId}");
        sb.AppendLine();
        sb.AppendLine("Errores recientes:");
        foreach (var h in svc.Journal.History.Where(h => h.State is ChangeRecordState.Failed or ChangeRecordState.RevertFailed).TakeLast(15))
            sb.AppendLine($"  [{h.Group}] {h.Description} · {h.State} · {h.Error}");
        string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), $"Velkor-informe-{DateTime.Now:yyyyMMdd-HHmm}.txt");
        File.WriteAllText(file, sb.ToString(), Encoding.UTF8);
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{file}\""))?.Dispose();
        Message = "Informe guardado en el Escritorio.";
    }

    [RelayCommand]
    private void ShowGuide()
    {
        new Views.GuideWindow(new GuideViewModel(_main.Services)) { Owner = Application.Current.MainWindow }.ShowDialog();
        _main.ResetViews();
    }
}
