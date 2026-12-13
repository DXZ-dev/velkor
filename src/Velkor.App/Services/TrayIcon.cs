using System.Drawing;
using System.Windows;
using Velkor.App.ViewModels;
using Velkor.Core.GameMode;
using Forms = System.Windows.Forms;

namespace Velkor.App.Services;

/// <summary>Icono en la bandeja: abrir, activar/desactivar Modo Juego y salir.</summary>
public sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly Icon _img;

    public TrayIcon(Window window, MainViewModel vm, Action exit)
    {
        _img = MakeIcon();
        _icon = new Forms.NotifyIcon { Icon = _img, Text = "Velkor", Visible = true };
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Abrir Velkor", null, (_, _) => Show(window));
        var toggle = menu.Items.Add("Activar Modo Juego", null, async (_, _) =>
        {
            if (vm.Services.GameModeActive) vm.Services.Deactivate();
            else { Show(window); await vm.RequestActivateAsync(ActivationSource.Button); }
        });
        menu.Opening += (_, _) => toggle.Text = vm.Services.GameModeActive ? "Desactivar Modo Juego" : "Activar Modo Juego";
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Salir (deshace el Modo Juego)", null, (_, _) => exit());
        _icon.ContextMenuStrip = menu;
        _icon.DoubleClick += (_, _) => Show(window);
    }

    public void Notify(string title, string text) => _icon.ShowBalloonTip(5000, title, text, Forms.ToolTipIcon.Info);

    private static void Show(Window w)
    {
        w.Show();
        if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
        w.Activate();
    }

    /// <summary>El mismo Velkor.ico del .exe, al tamaño que pide la bandeja.</summary>
    private static Icon MakeIcon()
    {
        using var s = typeof(TrayIcon).Assembly.GetManifestResourceStream("Velkor.ico")
            ?? throw new InvalidOperationException("Falta Velkor.ico");
        return new Icon(s, Forms.SystemInformation.SmallIconSize);
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _img.Dispose();
    }
}
