using System.Windows;
using System.Windows.Input;
using Velkor.App.ViewModels;

namespace Velkor.App.Views;

public partial class GuideWindow : Window
{
    public GuideWindow(GuideViewModel vm)
    {
        InitializeComponent();
        DataContext = vm;
        vm.CloseRequested += Close;
        Loaded += (_, _) =>
        {
            if (Owner is { } o && o.IsVisible)
            {
                var r = o.WindowState == WindowState.Maximized
                    ? SystemParameters.WorkArea
                    : new Rect(o.Left, o.Top, o.ActualWidth, o.ActualHeight);
                Left = r.Left; Top = r.Top; Width = r.Width; Height = r.Height;
            }
            else
            {
                WindowStartupLocation = WindowStartupLocation.CenterScreen;
                Width = 900; Height = 760;
            }
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Right || e.Key == Key.Enter) vm.NextCommand.Execute(null);
            else if (e.Key == Key.Left) vm.BackCommand.Execute(null);
            else if (e.Key == Key.Escape) vm.SkipCommand.Execute(null);
        };
    }
}
