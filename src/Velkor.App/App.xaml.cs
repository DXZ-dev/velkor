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
        _single = new Mutex(true, "Velkor.SingleInstance", out bool first);
        if (!first) { Shutdown(); return; }

        DispatcherUnhandledException += OnUnhandled;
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
        bool minimized = e.Args.Contains("--minimized");
        if (!minimized) window.Show();
#if DEBUG
        int shot = Array.IndexOf(e.Args, "--screenshot");
        if (shot >= 0 && shot + 1 < e.Args.Length) _ = DebugScreenshot.RunAsync(window, main, e.Args[shot + 1], ExitApp);
#endif
    }

    public void ExitApp()
    {
        _services?.Shutdown();
        _tray?.Dispose();
        _services?.Dispose();
        Shutdown();
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        // Nunca se deja el Modo Juego aplicado si algo falla.
        try { _services?.Shutdown(); } catch { /* seguimos cerrando */ }
        MessageBox.Show($"Velkor encontró un error y deshizo el Modo Juego.\n\n{e.Exception.Message}", "Velkor",
            MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
        ExitApp();
    }
}
