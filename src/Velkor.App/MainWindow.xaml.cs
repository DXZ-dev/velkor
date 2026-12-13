using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using Velkor.App.ViewModels;

namespace Velkor.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;

    public MainWindow(MainViewModel vm)
    {
        InitializeComponent();
        DataContext = _vm = vm;
        // La versión sale del .exe (Directory.Build.props), nunca escrita a mano.
        var v = typeof(MainWindow).Assembly.GetName().Version;
        if (v is not null) VersionText.Text = $"v{v.Major}.{v.Minor}";
        StateChanged += (_, _) => Root.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);
    }

    private readonly List<RadioButton> _navButtons = [];

    private void Nav_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { CommandParameter: string key } rb) return;
        rb.IsChecked = key == _vm.CurrentKey;
        if (_navButtons.Count == 0)
            _vm.PropertyChanged += (_, a) =>
            {
                // Si se navega desde un botón (no desde el menú), el menú marca la sección correcta.
                if (a.PropertyName == nameof(MainViewModel.CurrentKey))
                    foreach (var b in _navButtons) b.IsChecked = (string)b.CommandParameter == _vm.CurrentKey;
            };
        if (!_navButtons.Contains(rb)) _navButtons.Add(rb);
    }

    private void Min_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Max_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    /// <summary>Cerrar la ventana la deja en la bandeja (si así está en Ajustes); si no, sale y deshace el Modo Juego.</summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        e.Cancel = true;
        if (((ViewModels.MainViewModel)DataContext).Services.Settings.P.CloseToTray) Hide();
        else ((App)Application.Current).ExitApp();
    }
}
