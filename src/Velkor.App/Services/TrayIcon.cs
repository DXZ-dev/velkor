using System.Drawing;
using System.Drawing.Drawing2D;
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

    private static void Show(Window w)
    {
        w.Show();
        if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
        w.Activate();
    }

    private static Icon MakeIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var bg = new SolidBrush(Color.FromArgb(0x22, 0xE5, 0xA0));
            using var path = new GraphicsPath();
            path.AddArc(0, 0, 12, 12, 180, 90); path.AddArc(19, 0, 12, 12, 270, 90);
            path.AddArc(19, 19, 12, 12, 0, 90); path.AddArc(0, 19, 12, 12, 90, 90);
            g.FillPath(bg, path);
            using var fg = new SolidBrush(Color.FromArgb(0x06, 0x12, 0x0D));
            g.FillPolygon(fg, new PointF[] { new(18, 4), new(8, 18), new(15, 18), new(13, 28), new(24, 13), new(17, 13) });
        }
        return Icon.FromHandle(bmp.GetHicon());
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _img.Dispose();
    }
}
