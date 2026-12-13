using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Velkor.App.Controls;

public enum ChipTone { Good, Warn, Bad, Info, Neutral }

/// <summary>Etiqueta de estado con punto de color (Bueno, Regular, Malo, Info).</summary>
public sealed class Chip : Border
{
    public static readonly DependencyProperty TextProperty =
        DependencyProperty.Register(nameof(Text), typeof(string), typeof(Chip), new PropertyMetadata("", (d, _) => ((Chip)d).Update()));
    public static readonly DependencyProperty ToneProperty =
        DependencyProperty.Register(nameof(Tone), typeof(ChipTone), typeof(Chip), new PropertyMetadata(ChipTone.Good, (d, _) => ((Chip)d).Update()));

    private readonly Ellipse _dot = new() { Width = 6, Height = 6, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _text = new() { FontSize = 12, FontWeight = FontWeights.Medium, VerticalAlignment = VerticalAlignment.Center };

    public Chip()
    {
        CornerRadius = new CornerRadius(999);
        Padding = new Thickness(10, 3, 10, 3);
        VerticalAlignment = VerticalAlignment.Center;
        HorizontalAlignment = HorizontalAlignment.Left;
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        sp.Children.Add(_dot);
        sp.Children.Add(_text);
        Child = sp;
        Update();
    }

    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public ChipTone Tone { get => (ChipTone)GetValue(ToneProperty); set => SetValue(ToneProperty, value); }

    private void Update()
    {
        _text.Text = Text;
        _text.FontFamily = TryFindResource("F.Body") as FontFamily ?? new FontFamily("Segoe UI");
        (string fg, string bg) = Tone switch
        {
            ChipTone.Warn => ("B.Warn", "B.TintWarn"),
            ChipTone.Bad => ("B.Danger", "B.TintDanger"),
            ChipTone.Info => ("B.Blue", "B.TintBlue"),
            ChipTone.Neutral => ("B.Text2", "B.Surface2"),
            _ => ("B.Accent", "B.TintAccent"),
        };
        var f = TryFindResource(fg) as Brush ?? Brushes.White;
        _dot.Fill = f;
        _text.Foreground = f;
        Background = TryFindResource(bg) as Brush ?? Brushes.Transparent;
    }
}
