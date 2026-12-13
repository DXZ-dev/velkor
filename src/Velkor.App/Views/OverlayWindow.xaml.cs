using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Velkor.App.Views;

/// <summary>Indicador encima del juego. Los clics lo atraviesan y nunca roba el foco. No se inyecta nada en el juego.</summary>
public partial class OverlayWindow : Window
{
    public OverlayWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            const int exStyle = -20, transparent = 0x20, toolWindow = 0x80, noActivate = 0x08000000, layered = 0x80000;
            SetWindowLong(h, exStyle, GetWindowLong(h, exStyle) | transparent | toolWindow | noActivate | layered);
        };
    }

    /// <summary>null = sin medida todavía: se muestra “—”, nunca un 0 inventado.</summary>
    public void Update(int? pingMs, double? lossPct, int? fps)
    {
        Ping.Text = pingMs is { } p ? $"{p} ms" : "— ms";
        Ping.Foreground = (Brush)FindResource(pingMs is > 120 ? "B.Danger" : pingMs is > 70 ? "B.Warn" : "B.Accent");
        Loss.Text = lossPct is { } l ? $"{l:0}% pérdida" : "— pérdida";
        Loss.Foreground = (Brush)FindResource(lossPct is >= 2 ? "B.Danger" : "B.Text");
        Fps.Text = fps is { } f ? $"{f} FPS" : "— FPS";
    }

    /// <summary>"ArribaIzq", "ArribaDer" o "AbajoDer", en la pantalla principal.</summary>
    public void Place(string position)
    {
        UpdateLayout();
        var area = SystemParameters.WorkArea;
        const double m = 16;
        Left = position == "ArribaIzq" ? area.Left + m : area.Right - ActualWidth - m;
        Top = position == "AbajoDer" ? area.Bottom - ActualHeight - m : area.Top + m;
    }

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongW")] private static partial int GetWindowLong(nint h, int i);
    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongW")] private static partial int SetWindowLong(nint h, int i, int v);
}
