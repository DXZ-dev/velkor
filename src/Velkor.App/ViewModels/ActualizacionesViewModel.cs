using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Velkor.App.Services;
using Velkor.Core.Updates;

namespace Velkor.App.ViewModels;

public sealed record ReleaseRow(string Title, string Date, string Notes, bool IsCurrent, bool IsNew);

/// <summary>Versión instalada, la nueva (si hay) con sus novedades y un botón para instalarla, y el historial de versiones.</summary>
public sealed partial class ActualizacionesViewModel : ObservableObject
{
    private readonly MainViewModel _main;

    public ActualizacionesViewModel(MainViewModel main)
    {
        _main = main;
        Updates.Changed += () => Application.Current?.Dispatcher.BeginInvoke(Load);
        Load();
        if (Updates.LastCheck is null) _ = CheckAsync();
    }

    private Updater Updates => _main.Services.Updates;

    public ObservableCollection<ReleaseRow> History { get; } = [];
    public string CurrentText => $"Tienes Velkor {Updater.Current.ToString(3)}";

    [ObservableProperty] public partial bool HasUpdate { get; set; }
    [ObservableProperty] public partial string UpdateTitle { get; set; } = "";
    [ObservableProperty] public partial string UpdateNotes { get; set; } = "";
    [ObservableProperty] public partial string StatusText { get; set; } = "Buscando…";
    [ObservableProperty] public partial bool IsBusy { get; set; }
    [ObservableProperty] public partial double Progress { get; set; }
    [ObservableProperty] public partial bool IsDownloading { get; set; }
    [ObservableProperty] public partial string Message { get; set; } = "";

    private void Load()
    {
        var u = Updates.Available;
        HasUpdate = u is not null;
        UpdateTitle = u is null ? "" : $"Velkor {u.Version.ToString(3)} ya está disponible";
        UpdateNotes = u is null ? "" : Clean(u.Notes);
        StatusText = Updates.LastError
            ?? (Updates.LastCheck is null ? "Buscando…"
            : u is null ? $"Tienes la última versión · revisado a las {Updates.LastCheck:HH:mm}"
            : $"Hay una versión nueva · revisado a las {Updates.LastCheck:HH:mm}");
        History.Clear();
        foreach (var r in Updates.Releases)
            History.Add(new($"Velkor {r.Version.ToString(3)}", r.Published == default ? "" : r.Published.LocalDateTime.ToString("dd/MM/yyyy"),
                Clean(r.Notes), r.Version == Updater.Current, r.Version > Updater.Current));
    }

    /// <summary>Las notas vienen en Markdown: se quitan los símbolos para leerlas como texto.</summary>
    private static string Clean(string md) => string.Join("\n", md.Split('\n')
        .Select(l => l.TrimEnd().TrimStart('#', ' ').Replace("**", "").Replace("`", ""))
        .Select(l => l.StartsWith("- ", StringComparison.Ordinal) ? "•  " + l[2..] : l)).Trim();

    [RelayCommand]
    private async Task CheckAsync()
    {
        IsBusy = true;
        StatusText = "Buscando…";
        await Updates.CheckAsync();
        IsBusy = false;
    }

    [RelayCommand]
    private async Task InstallAsync()
    {
        if (Updates.Available is not { } r) return;
        if (_main.Services.Running.Current is not null &&
            MessageBox.Show("Tienes un juego abierto. Velkor se cerrará un momento para actualizarse y deshará el Modo Juego. ¿Seguir?",
                "Actualizar Velkor", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        IsBusy = IsDownloading = true;
        Message = "Descargando…";
        try
        {
            string exe = await Updates.DownloadAsync(r, new Progress<double>(p => { Progress = p * 100; Message = $"Descargando… {p:P0}"; }), CancellationToken.None);
            Message = "Listo. Velkor se cierra y se abre con la versión nueva…";
            await Task.Delay(800);
            Updater.InstallAndRestart(exe, () => ((App)Application.Current).ExitApp());
        }
        catch (Exception e)
        {
            Message = e is InvalidOperationException ? e.Message : "No se pudo descargar: " + e.Message;
            IsBusy = IsDownloading = false;
        }
    }

    [RelayCommand]
    private static void OpenPage() => Process.Start(new ProcessStartInfo(ReleaseFeed.PageUrl) { UseShellExecute = true });
}
