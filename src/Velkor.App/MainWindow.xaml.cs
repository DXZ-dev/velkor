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
        StateChanged += (_, _) => Root.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);
    }

    private void Nav_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { CommandParameter: string key } rb) rb.IsChecked = key == _vm.CurrentKey;
    }

    private void Min_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Max_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    /// <summary>Cerrar la ventana la deja en la bandeja; para salir del todo, menú de la bandeja.</summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        e.Cancel = true;
        Hide();
    }
}
