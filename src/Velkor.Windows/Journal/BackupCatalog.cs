using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;

namespace Velkor.Windows.Journal;

public sealed record BackupEntry(string Title, DateTime When, string Kind, string? Folder);

/// <summary>Copias existentes: puntos de restauración de Windows y copias del registro de Velkor.</summary>
public static class BackupCatalog
{
    public static IReadOnlyList<BackupEntry> List()
    {
        var list = new List<BackupEntry>();
        try
        {
            using var sr = new ManagementClass(@"root\default", "SystemRestore", null);
            foreach (ManagementObject o in sr.GetInstances())
                using (o)
                {
                    string desc = o["Description"]?.ToString() ?? "Punto de restauración";
                    DateTime when = ManagementDateTimeConverter.ToDateTime(o["CreationTime"]?.ToString() ?? "");
                    list.Add(new BackupEntry(desc, when, "restore", null));
                }
        }
        catch (Exception e) when (e is ManagementException or COMException or UnauthorizedAccessException or ArgumentException) { }

        try
        {
            foreach (var dir in Directory.GetDirectories(AppPaths.Backups))
            {
                if (Directory.GetFiles(dir, "*.reg").Length == 0) continue;
                string label = File.Exists(Path.Combine(dir, "etiqueta.txt")) ? File.ReadAllText(Path.Combine(dir, "etiqueta.txt")).Trim() : "Copia del registro";
                list.Add(new BackupEntry(label + " (registro)", Directory.GetCreationTime(dir), "registry", dir));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return list.OrderByDescending(b => b.When).Take(10).ToList();
    }

    /// <summary>Abre el asistente de Windows para volver a un punto (el usuario elige y confirma allí).</summary>
    public static void OpenSystemRestore() =>
        Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "rstrui.exe")) { UseShellExecute = true })?.Dispose();

    /// <summary>Vuelve a poner las claves guardadas. Devuelve cuántas se importaron.</summary>
    public static int ImportRegistry(string folder)
    {
        int ok = 0;
        foreach (var file in Directory.GetFiles(folder, "*.reg"))
            if (Changes.CommandRunner.Run("reg.exe", ["import", file], 30000).ExitCode == 0) ok++;
        return ok;
    }
}
