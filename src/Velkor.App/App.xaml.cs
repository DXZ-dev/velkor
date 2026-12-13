using Velkor.Windows;
using System.Windows;
using System.Windows.Threading;
using Velkor.App.Services;
using Velkor.App.ViewModels;
using Velkor.Core.Capabilities;

namespace Velkor.App;

public partial class App : Application
{
    private AppServices? _services;
    private TrayIcon? _tray;
    private static Mutex? _single;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
#if DEBUG
        // Pruebas: datos en otra carpeta para no tocar los reales.
        if (Environment.GetEnvironmentVariable("VELKOR_DATA") is { Length: > 0 } data) AppPaths.Root = data;
#endif
        if (e.Args.Contains("--uninstall"))
        {
            // El desinstalador ya cerró Velkor (AppMutex); aquí no se abre ninguna ventana.
            Shutdown(UninstallCleanup.Run());
            return;
        }
#if DEBUG
        // Capturas de prueba: datos aparte (modo prueba) y sin chocar con el Velkor que el usuario tenga abierto.
        bool shotMode = e.Args.Contains("--screenshot");
        if (shotMode) AppPaths.Root = Path.Combine(Path.GetTempPath(), "velkor-shots-data");
#else
        const bool shotMode = false;
#endif
        if (!shotMode)
        {
            _single = new Mutex(true, "Velkor.SingleInstance", out bool first);
            if (!first)
            {
                // Velkor ya está abierto (quizá en la bandeja): se le pide que enseñe su ventana en vez de no hacer nada.
                try { using var show = EventWaitHandle.OpenExisting(ShowEventName); show.Set(); }
                catch (Exception ex) when (ex is WaitHandleCannotBeOpenedException or UnauthorizedAccessException or IOException) { }
                Shutdown(); return;
            }
            ListenForShowRequests();
        }

        DispatcherUnhandledException += OnUnhandled;
        // Errores en otros hilos (eventos de procesos, ping): se deshace el Modo Juego antes de cerrar.
        AppDomain.CurrentDomain.UnhandledException += (_, _) => RevertQuietly();
        TaskScheduler.UnobservedTaskException += (_, a) => a.SetObserved();
        _services = new AppServices();
        if (!CapabilityRules.IsSupportedOs(_services.Os))
        {
            MessageBox.Show("Velkor necesita Windows 10 versión 1607 o posterior.", "Velkor", MessageBoxButton.OK, MessageBoxImage.Warning);
            Shutdown(); return;
        }
        _services.Start();

        var main = new MainViewModel(_services);
        var window = new MainWindow(main);
        MainWindow = window;
        _tray = new TrayIcon(window, main, ExitApp);
        _overlay = new OverlayManager(_services, (t, m) => _tray?.Notify(t, m));
        _overlay.Refresh();
        bool minimized = e.Args.Contains("--minimized");
        if (!minimized) window.Show();
#if DEBUG
        int shot = Array.IndexOf(e.Args, "--screenshot");
        if (shot >= 0 && shot + 1 < e.Args.Length) _ = DebugScreenshot.RunAsync(window, main, e.Args[shot + 1], ExitApp);
#endif
    }

    private const string ShowEventName = "Velkor.ShowWindow";
    private static EventWaitHandle? _showEvent;

    /// <summary>Otro Velkor que se abra avisa por este evento y aquí se muestra la ventana.</summary>
    private void ListenForShowRequests()
    {
        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        new Thread(() =>
        {
            while (_showEvent.WaitOne())
                Dispatcher.BeginInvoke(() => { if (MainWindow is { } w) TrayIcon.Show(w); });
        }) { IsBackground = true, Name = "Velkor mostrar ventana" }.Start();
    }

    private int _exiting;
    private OverlayManager? _overlay;

    public void RefreshOverlay() => _overlay?.Refresh();

    public void ExitApp()
    {
        if (Interlocked.Exchange(ref _exiting, 1) == 1) return;
        RevertQuietly();
        _overlay?.Dispose();
        _tray?.Dispose();
        _services?.Dispose();
        Shutdown();
    }

    /// <summary>Apagar o cerrar sesión con Velkor en la bandeja: se deshace el Modo Juego antes.</summary>
    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        RevertQuietly();
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        RevertQuietly();
        base.OnExit(e);
    }

    private int _reverted;

    private void RevertQuietly()
    {
        if (Interlocked.Exchange(ref _reverted, 1) == 1) return;
        try { _services?.Shutdown(); } catch (Exception) { /* al arrancar se revierte lo que quede */ }
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        // Nunca se deja el Modo Juego aplicado si algo falla.
        RevertQuietly();
        MessageBox.Show($"Velkor encontró un error y deshizo el Modo Juego.\n\n{e.Exception.Message}", "Velkor",
            MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
        ExitApp();
    }
}
