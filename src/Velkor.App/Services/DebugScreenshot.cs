#if DEBUG
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Velkor.App.ViewModels;
using Velkor.App.Views;

namespace Velkor.App.Services;

/// <summary>Solo en Debug: guarda capturas de cada pantalla para revisarlas sin abrir la app a mano.</summary>
internal static class DebugScreenshot
{
    public static async Task RunAsync(Window window, MainViewModel vm, string folder, Action exit)
    {
        Directory.CreateDirectory(folder);
        await Task.Delay(6000); // deja que lleguen pings y medidas
        foreach (var key in new[] { "inicio", "juego", "energia", "dns" })
        {
            vm.Navigate(key);
            await Task.Delay(800);
            Save(window, Path.Combine(folder, key + ".png"));
        }
        var dvm = new ActivateDialogViewModel(vm.Services);
        var dlg = new ActivateDialog(dvm) { Owner = window };
        dlg.Show();
        await Task.Delay(800);
        Save(dlg, Path.Combine(folder, "dialogo-1.png"));
        _ = dvm.ContinueCommand.ExecuteAsync(null);
        await Task.Delay(1500);
        Save(dlg, Path.Combine(folder, "dialogo-2.png"));
        for (int i = 0; i < 40 && dvm.Stage != 2; i++) await Task.Delay(500);
        Save(dlg, Path.Combine(folder, "dialogo-3.png"));
        dlg.Close();
        exit();
    }

    private static void Save(Window w, string path)
    {
        var dpi = VisualTreeHelper.GetDpi(w);
        // Ventana principal: todo; ventana de activación: solo la tarjeta.
        var el = w is ActivateDialog ? (FrameworkElement)w.Content : (FrameworkElement)w.Content;
        double width = el.ActualWidth, height = el.ActualHeight;
        var bmp = new RenderTargetBitmap((int)(width * dpi.DpiScaleX), (int)(height * dpi.DpiScaleY),
            96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(Application.Current.TryFindResource("B.App") as Brush, null, new Rect(0, 0, width, height));
            dc.DrawRectangle(new VisualBrush(el), null, new Rect(0, 0, width, height));
        }
        bmp.Render(dv);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var f = File.Create(path);
        enc.Save(f);
    }
}
#endif
