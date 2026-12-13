using System.Windows;
using System.Windows.Media;

namespace Velkor.App.Controls;

/// <summary>Gráfico de los últimos 60 s: línea verde, picos en rojo y el umbral de 80 ms discontinuo.</summary>
public sealed class PingChart : FrameworkElement
{
    public static readonly DependencyProperty SamplesProperty = DependencyProperty.Register(
        nameof(Samples), typeof(IReadOnlyList<int?>), typeof(PingChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<int?>? Samples
    {
        get => (IReadOnlyList<int?>?)GetValue(SamplesProperty);
        set => SetValue(SamplesProperty, value);
    }

    public int Threshold { get; set; } = 80;
    public int Slots { get; set; } = 60;

    private static Brush B(string key, Color fallback) =>
        Application.Current?.TryFindResource(key) as Brush ?? new SolidColorBrush(fallback);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 10 || h < 10) return;
        var accent = B("B.Accent", Colors.LimeGreen);
        var danger = B("B.Danger", Colors.Red);
        var grid = B("B.Border", Colors.Gray);
        var text2 = B("B.Text2", Colors.Gray);

        var samples = Samples ?? [];
        int max = Math.Max(Threshold + 40, samples.Where(s => s.HasValue).Select(s => s!.Value).DefaultIfEmpty(0).Max() + 20);
        double Y(double ms) => h - ms / max * h;
        double X(int i) => w * i / Math.Max(1, Slots - 1);

        for (int g = 1; g <= 3; g++) dc.DrawLine(new Pen(grid, 1) { DashStyle = DashStyles.Solid }, new Point(0, h * g / 4), new Point(w, h * g / 4));
        var dash = new Pen(text2, 1) { DashStyle = new DashStyle([4, 4], 0) };
        dc.DrawLine(dash, new Point(0, Y(Threshold)), new Point(w, Y(Threshold)));

        int offset = Slots - samples.Count;
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            bool open = false;
            for (int i = 0; i < samples.Count; i++)
            {
                if (samples[i] is not { } ms) { open = false; continue; }
                var p = new Point(X(i + offset), Y(ms));
                if (!open) { ctx.BeginFigure(p, false, false); open = true; }
                else ctx.LineTo(p, true, true);
            }
        }
        geo.Freeze();
        dc.DrawGeometry(null, new Pen(accent, 2) { LineJoin = PenLineJoin.Round }, geo);

        for (int i = 0; i < samples.Count; i++)
        {
            if (samples[i] is { } ms && ms > Threshold) dc.DrawEllipse(danger, null, new Point(X(i + offset), Y(ms)), 4, 4);
            if (samples[i] is null) dc.DrawRectangle(danger, null, new Rect(X(i + offset) - 1, h - 6, 2, 6));
        }
    }
}
