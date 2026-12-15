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
        // VELKOR_SHOTS=dns,red → solo esas pantallas y sin la ventana de activación.
        string? only = Environment.GetEnvironmentVariable("VELKOR_SHOTS");
        var keys = only?.Split(',', StringSplitOptions.RemoveEmptyEntries) ?? ["inicio", "juego", "energia", "ajustes", "dns"];
        int wait = int.TryParse(Environment.GetEnvironmentVariable("VELKOR_SHOT_WAIT"), out var w) ? w : 800;
        foreach (var key in keys)
        {
            if (key == "overlay")
            {
                var ov = new Views.OverlayWindow();
                ov.Show(); ov.Update(23, 0, 144); ov.Place("ArribaDer");
                await Task.Delay(500);
                Save(ov, Path.Combine(folder, "overlay.png"));
                ov.Close();
                continue;
            }
            if (key.StartsWith("guia", StringComparison.Ordinal))
            {
                var gvm = new GuideViewModel(vm.Services);
                var g = new GuideWindow(gvm) { Owner = window };
                g.Show();
                int pages = int.TryParse(key[4..], out var n) ? n : 1;
                for (int i = 1; i < pages; i++) gvm.NextCommand.Execute(null);
                await Task.Delay(600);
                Save(g, Path.Combine(folder, key + ".png"));
                g.Close();
                continue;
            }
            if (key == "bufferbloat")
            {
                vm.Navigate("diagnostico");
                var bd = (DiagnosticoViewModel)vm.CurrentView!;
                await bd.RunBloatCommand.ExecuteAsync(null);
                await Task.Delay(500);
                if (window.Content is FrameworkElement fe)
                    foreach (var sv in FindAll<System.Windows.Controls.ScrollViewer>(fe)) sv.ScrollToEnd();
                await Task.Delay(500);
                Save(window, Path.Combine(folder, key + ".png"));
                continue;
            }
            vm.Navigate(key);
            if (vm.CurrentView is DiagnosticoViewModel d) await d.RunCommand.ExecuteAsync(null);
            await Task.Delay(wait);
            Save(window, Path.Combine(folder, key + ".png"));
        }
        if (only is not null) { exit(); return; }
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

    private static IEnumerable<T> FindAll<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var c = VisualTreeHelper.GetChild(root, i);
            if (c is T t) yield return t;
            foreach (var x in FindAll<T>(c)) yield return x;
        }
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
