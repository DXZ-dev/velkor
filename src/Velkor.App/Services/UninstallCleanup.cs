using System.IO;
using System.Text;
using Velkor.Core.Journal;
using Velkor.Windows;
using Velkor.Windows.Changes;
using Velkor.Windows.Journal;

namespace Velkor.App.Services;

/// <summary>
/// Lo llama el desinstalador (Velkor.exe --uninstall): deshace todo lo que Velkor cambió en Windows, quita el inicio
/// automático y borra sus datos. Si algo no se pudo deshacer, el registro de cambios se queda para reintentarlo.
/// Las copias del registro (backups) se conservan siempre. Sin ventanas: deja un informe en %TEMP%.
/// </summary>
internal static class UninstallCleanup
{
    public static int Run()
    {
        var log = new StringBuilder($"Velkor: desinstalación {DateTime.Now:dd/MM/yyyy HH:mm}\n");
        int failed = 0;
        try
        {
            // Siempre de verdad, aunque el Modo prueba estuviera encendido: hay que quitar lo que de verdad se puso.
            var journal = new ChangeJournal(new JsonJournalStore(), dryRun: false, ChangeFactory.Rehydrate);
            var errors = journal.RevertAll();
            failed = errors.Count;
            log.AppendLine(errors.Count == 0 ? "Todos los cambios deshechos." : "No se pudieron deshacer:\n  " + string.Join("\n  ", errors));
        }
        catch (Exception e) { failed++; log.AppendLine("Error al deshacer: " + e.Message); }

        try
        {
            if (StartupTask.IsEnabled()) log.AppendLine("Inicio con Windows: " + (StartupTask.Set(false, "") ?? "quitado"));
        }
        catch (Exception e) { log.AppendLine("Inicio con Windows: " + e.Message); }

        if (failed == 0) DeleteData(log);
        else log.AppendLine($"Datos conservados en {AppPaths.Root} para poder reintentarlo.");

        try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "velkor-desinstalacion.txt"), log.ToString(), Encoding.UTF8); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return failed == 0 ? 0 : 1;
    }

    private static void DeleteData(StringBuilder log)
    {
        try
        {
            if (!Directory.Exists(AppPaths.Root)) return;
            var root = new DirectoryInfo(AppPaths.Root);
            foreach (var d in root.GetDirectories())
                if (!d.Name.Equals("backups", StringComparison.OrdinalIgnoreCase) && !d.Attributes.HasFlag(FileAttributes.ReparsePoint))
                    d.Delete(recursive: true);
            foreach (var f in root.GetFiles()) f.Delete();
            log.AppendLine($"Datos de Velkor borrados (las copias del registro siguen en {Path.Combine(AppPaths.Root, "backups")}).");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log.AppendLine("No se borraron todos los datos: " + e.Message); }
    }
}
