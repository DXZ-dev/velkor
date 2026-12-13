using System.Runtime.InteropServices;
using Microsoft.Win32;
using Velkor.Core.Cleanup;
using Velkor.Core.Journal;
using Velkor.Windows.Changes;

namespace Velkor.Windows.Cleanup;

/// <summary>-1 = no se puede saber antes (DISM): se mide por el espacio libre después. -2 = no se pudo medir (se muestra “—” y no se marca).</summary>
public sealed record CleanScan(CleanItem Item, long Bytes);

/// <summary>
/// Mide y limpia. Solo borra dentro de las carpetas de la lista, nunca sigue enlaces (junctions),
/// salta archivos en uso y usa las herramientas oficiales de Windows para actualizaciones y drivers.
/// </summary>
public static partial class CleanupEngine
{
    private static string SystemDrive => Environment.GetEnvironmentVariable("SystemDrive") ?? "C:";
    private static string DriverStore => Path.Combine(Environment.SystemDirectory, "DriverStore", "FileRepository");

    public const long Unknown = -2;

    public static CleanScan Scan(CleanItem item)
    {
        try
        {
            return new CleanScan(item, item.Method switch
            {
                CleanMethod.Folders or CleanMethod.WindowsOld or CleanMethod.DeliveryOptimization => item.Paths.Sum(p => FolderSize(Expand(p), item.Pattern, item.MinAgeHours)),
                CleanMethod.RecycleBin => RecycleBinSize(),
                CleanMethod.OldDrivers => OldDrivers().Sum(d => d.Bytes),
                _ => -1,
            });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ChangeNotSupportedException or TimeoutException) { return new CleanScan(item, Unknown); }
    }

    /// <summary>Limpia y devuelve los bytes liberados (medidos de verdad).</summary>
    public static long Clean(CleanItem item, IProgress<string>? progress)
    {
        long freeBefore = FreeBytes();
        progress?.Report(item.Title + "…");
        switch (item.Method)
        {
            case CleanMethod.Folders:
                foreach (var p in item.Paths) DeleteContents(Expand(p), item.Pattern, item.MinAgeHours);
                break;
            case CleanMethod.RecycleBin:
                SHEmptyRecycleBin(0, null, 0x1 | 0x2 | 0x4);
                break;
            case CleanMethod.Dism:
                progress?.Report("Componentes reemplazados (DISM, puede tardar varios minutos)…");
                CommandRunner.Run(Path.Combine(Environment.SystemDirectory, "dism.exe"),
                    ["/Online", "/Cleanup-Image", "/StartComponentCleanup", "/NoRestart"], 45 * 60 * 1000);
                break;
            case CleanMethod.DeliveryOptimization:
                var r = CommandRunner.PowerShell("Delete-DeliveryOptimizationCache -Force -ErrorAction Stop");
                if (r.ExitCode != 0) foreach (var p in item.Paths) DeleteContents(Expand(p), "*");
                break;
            case CleanMethod.OldDrivers:
                foreach (var d in OldDrivers())
                    // Sin /force: Windows se niega si algún dispositivo usa ese driver.
                    CommandRunner.Run(Path.Combine(Environment.SystemDirectory, "pnputil.exe"), ["/delete-driver", d.Package.Published], 120000);
                break;
            case CleanMethod.WindowsOld:
                CleanWindowsOld();
                break;
        }
        return Math.Max(0, FreeBytes() - freeBefore);
    }

    public sealed record OldDriver(DriverPackage Package, long Bytes);

    public static IReadOnlyList<OldDriver> OldDrivers()
    {
        var r = CommandRunner.Run(Path.Combine(Environment.SystemDirectory, "pnputil.exe"), ["/enum-drivers"], 60000);
        if (r.ExitCode != 0) return [];
        var old = DriverPackages.OldVersions(DriverPackages.Parse(r.Output));
        if (!Directory.Exists(DriverStore)) return old.Select(o => new OldDriver(o, 0)).ToList();
        var folders = Directory.GetDirectories(DriverStore);
        return old.Select(o =>
        {
            string prefix = Path.GetFileNameWithoutExtension(o.Original) + ".inf_";
            long bytes = 0;
            foreach (var f in folders.Where(f => Path.GetFileName(f).StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
            {
                string inf = Path.Combine(f, o.Original);
                try
                {
                    if (File.Exists(inf) && DriverPackages.InfVersion(File.ReadAllText(inf)) == o.Version)
                    { bytes = FolderSize(f, "*"); break; }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
            return new OldDriver(o, bytes);
        }).ToList();
    }


    private static void CleanWindowsOld()
    {
        string cleanmgr = Path.Combine(Environment.SystemDirectory, "cleanmgr.exe");
        if (!File.Exists(cleanmgr)) throw new ChangeNotSupportedException("Tu Windows no trae el Liberador de espacio");
        const string key = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\VolumeCaches\Previous Installations";
        using (var k = Registry.LocalMachine.OpenSubKey(key, writable: true))
        {
            if (k is null) throw new ChangeNotSupportedException("No hay un Windows anterior que quitar");
            k.SetValue("StateFlags0042", 2, RegistryValueKind.DWord);
        }
        try { CommandRunner.Run(cleanmgr, ["/sagerun:42"], 60 * 60 * 1000); }
        finally
        {
            using var k = Registry.LocalMachine.OpenSubKey(key, writable: true);
            k?.DeleteValue("StateFlags0042", throwOnMissingValue: false);
        }
    }

    private static string Expand(string p) => Environment.ExpandEnvironmentVariables(p.Replace("%SYSTEMDRIVE%", SystemDrive));

    private static long FreeBytes()
    {
        try { return new DriveInfo(SystemDrive).AvailableFreeSpace; } catch (Exception e) when (e is IOException or ArgumentException) { return 0; }
    }

    private static readonly EnumerationOptions Walk = new()
    {
        RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint,
    };

    /// <summary>Solo cuenta lo que se borraría: archivos sin tocar en <paramref name="minAgeHours"/> horas.</summary>
    public static long FolderSize(string dir, string pattern, int minAgeHours = 0)
    {
        if (!Directory.Exists(dir)) return 0;
        long total = 0;
        var cutoff = DateTime.UtcNow.AddHours(-minAgeHours);
        foreach (var f in new DirectoryInfo(dir).EnumerateFiles(pattern, Walk))
        {
            try { if (minAgeHours == 0 || Old(f, cutoff)) total += f.Length; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return total;
    }

    /// <summary>Borra lo de dentro (no la carpeta). Lo que está en uso se salta. Nunca entra en enlaces.</summary>
    public static void DeleteContents(string dir, string pattern, int minAgeHours = 0)
    {
        if (!Directory.Exists(dir)) return;
        var root = new DirectoryInfo(dir);
        if (root.Attributes.HasFlag(FileAttributes.ReparsePoint)) return;
        var cutoff = DateTime.UtcNow.AddHours(-minAgeHours);
        foreach (var f in root.EnumerateFiles(pattern, Walk))
        {
            try
            {
                if (minAgeHours > 0 && !Old(f, cutoff)) continue; // recién usado: puede ser de un instalador en marcha
                if (f.Attributes.HasFlag(FileAttributes.ReadOnly)) f.Attributes &= ~FileAttributes.ReadOnly;
                f.Delete();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        if (pattern != "*") return;
        foreach (var d in root.EnumerateDirectories("*", Walk).OrderByDescending(d => d.FullName.Length))
        {
            try { if (!d.EnumerateFileSystemInfos().Any()) d.Delete(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    private static bool Old(FileInfo f, DateTime cutoffUtc) => f.LastWriteTimeUtc < cutoffUtc && f.CreationTimeUtc < cutoffUtc;

    /// <summary>Tamaño de la papelera, o <see cref="Unknown"/> si Windows no lo da (nunca 0 inventado).</summary>
    private static long RecycleBinSize()
    {
        // shellapi.h empaqueta a 8 en 64 bits (24 bytes) y a 1 en 32 bits (20 bytes).
        if (Environment.Is64BitProcess)
        {
            var info = new ShQueryRbInfo64 { cbSize = Marshal.SizeOf<ShQueryRbInfo64>() };
            return SHQueryRecycleBin64(null, ref info) == 0 ? info.i64Size : Unknown;
        }
        var info32 = new ShQueryRbInfo32 { cbSize = Marshal.SizeOf<ShQueryRbInfo32>() };
        return SHQueryRecycleBin32(null, ref info32) == 0 ? info32.i64Size : Unknown;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    private struct ShQueryRbInfo64 { public int cbSize; public long i64Size; public long i64NumItems; }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct ShQueryRbInfo32 { public int cbSize; public long i64Size; public long i64NumItems; }

    [LibraryImport("shell32.dll", EntryPoint = "SHQueryRecycleBinW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHQueryRecycleBin64(string? rootPath, ref ShQueryRbInfo64 info);

    [LibraryImport("shell32.dll", EntryPoint = "SHQueryRecycleBinW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHQueryRecycleBin32(string? rootPath, ref ShQueryRbInfo32 info);

    [LibraryImport("shell32.dll", EntryPoint = "SHEmptyRecycleBinW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHEmptyRecycleBin(nint hwnd, string? rootPath, uint flags);
}
