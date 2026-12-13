using System.Globalization;
using System.Text.RegularExpressions;

namespace Velkor.Core.Cleanup;

public enum CleanSafety { Seguro, RevisaAntes, NoRecomendado }

/// <summary>Cómo se limpia: borrando archivos de carpetas fijas o con la herramienta oficial de Windows.</summary>
public enum CleanMethod { Folders, RecycleBin, Dism, OldDrivers, WindowsOld, DeliveryOptimization }

/// <param name="Paths">Carpetas (con variables de entorno). Se borra lo de dentro, nunca la carpeta.</param>
/// <param name="Pattern">Solo archivos con este patrón (p. ej. thumbcache_*.db).</param>
/// <param name="MinAgeHours">Solo archivos sin tocar en estas horas (un instalador o Windows Update pueden estar usándolos).</param>
public sealed record CleanItem(string Id, string Group, string Title, string Detail, CleanSafety Safety, CleanMethod Method,
    IReadOnlyList<string> Paths, string Pattern = "*", int MinAgeHours = 0)
{
    public bool DefaultOn => Safety == CleanSafety.Seguro;
}

public static class CleanupCatalog
{
    public const string Temp = "Temporales y papelera";
    public const string Updates = "Actualizaciones de Windows viejas";
    public const string Drivers = "Drivers viejos";
    public const string Logs = "Registros, errores y volcados";
    public const string Risky = "No recomendado";

    public static readonly IReadOnlyList<CleanItem> Items =
    [
        new("user-temp", Temp, "Temporales de tu usuario", "%TEMP%", CleanSafety.Seguro, CleanMethod.Folders, [@"%TEMP%"], MinAgeHours: 24),
        new("win-temp", Temp, "Temporales de Windows", @"Windows\Temp", CleanSafety.Seguro, CleanMethod.Folders, [@"%WINDIR%\Temp"], MinAgeHours: 24),
        new("thumbs", Temp, "Miniaturas", "se vuelven a crear solas", CleanSafety.Seguro, CleanMethod.Folders,
            [@"%LOCALAPPDATA%\Microsoft\Windows\Explorer"], "thumbcache_*.db"),
        new("recycle", Temp, "Papelera de reciclaje", "lo que ya mandaste a la papelera", CleanSafety.Seguro, CleanMethod.RecycleBin, []),

        new("wu-download", Updates, "Descargas ya instaladas", @"SoftwareDistribution\Download", CleanSafety.Seguro, CleanMethod.Folders,
            [@"%WINDIR%\SoftwareDistribution\Download"], MinAgeHours: 72),
        new("winsxs", Updates, "Componentes reemplazados", "WinSxS · con la limpieza oficial (DISM)", CleanSafety.Seguro, CleanMethod.Dism, []),
        new("do-cache", Updates, "Caché de Optimización de entrega", "DeliveryOptimization", CleanSafety.Seguro, CleanMethod.DeliveryOptimization,
            [@"%WINDIR%\ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache"]),
        new("windows-old", Updates, "Windows anterior", "Windows.old · ya no podrás volver atrás", CleanSafety.RevisaAntes, CleanMethod.WindowsOld,
            [@"%SYSTEMDRIVE%\Windows.old"]),

        new("old-drivers", Drivers, "Versiones antiguas de drivers", "DriverStore · con pnputil de Windows", CleanSafety.Seguro, CleanMethod.OldDrivers, []),
        new("gpu-installers", Drivers, "Instaladores NVIDIA / AMD / Intel", @"C:\NVIDIA, C:\AMD, C:\Intel", CleanSafety.Seguro, CleanMethod.Folders,
            [@"%SYSTEMDRIVE%\NVIDIA", @"%SYSTEMDRIVE%\AMD", @"%SYSTEMDRIVE%\Intel"]),

        new("wer", Logs, "Informes de errores", "WER", CleanSafety.Seguro, CleanMethod.Folders,
            [@"%PROGRAMDATA%\Microsoft\Windows\WER\ReportArchive", @"%PROGRAMDATA%\Microsoft\Windows\WER\ReportQueue", @"%LOCALAPPDATA%\CrashDumps"]),
        new("logs", Logs, "Registros de Windows", @"Windows\Logs", CleanSafety.Seguro, CleanMethod.Folders, [@"%WINDIR%\Logs\CBS", @"%WINDIR%\Logs\DISM"], "*.log"),
        new("dumps", Logs, "Volcados de memoria", "Minidump", CleanSafety.Seguro, CleanMethod.Folders, [@"%WINDIR%\Minidump"]),

        new("prefetch", Risky, "Prefetch", "Windows lo usa para abrir programas más rápido", CleanSafety.NoRecomendado, CleanMethod.Folders, [@"%WINDIR%\Prefetch"]),
        new("shaders", Risky, "Caché de sombreadores", "los juegos la vuelven a crear con tirones", CleanSafety.NoRecomendado, CleanMethod.Folders,
            [@"%LOCALAPPDATA%\NVIDIA\DXCache", @"%LOCALAPPDATA%\NVIDIA\GLCache", @"%LOCALAPPDATA%\D3DSCache", @"%LOCALAPPDATA%\AMD\DxCache"]),
    ];

    public static CleanItem? ById(string id) => Items.FirstOrDefault(i => i.Id == id);

    public static string Human(long bytes) => bytes >= 1L << 30
        ? (bytes / (double)(1L << 30)).ToString("0.0", CultureInfo.InvariantCulture) + " GB"
        : $"{bytes / (1L << 20)} MB";
}

public sealed record DriverPackage(string Published, string Original, string Provider, Version Version);

/// <summary>Lee la lista de “pnputil /enum-drivers” sin depender del idioma (por el formato de cada valor).</summary>
public static partial class DriverPackages
{
    public static IReadOnlyList<DriverPackage> Parse(string output)
    {
        var list = new List<DriverPackage>();
        foreach (var block in Regex.Split(output.Replace("\r", ""), @"\n\s*\n"))
        {
            var values = block.Split('\n').Select(l => l.IndexOf(':') is var i and > 0 ? l[(i + 1)..].Trim() : null).Where(v => v is not null).ToList();
            string? published = values.FirstOrDefault(v => Oem().IsMatch(v!));
            string? original = values.FirstOrDefault(v => v!.EndsWith(".inf", StringComparison.OrdinalIgnoreCase) && !Oem().IsMatch(v));
            var ver = values.Select(v => VerLine().Match(v!)).FirstOrDefault(m => m.Success);
            if (published is null || original is null || ver is null) continue;
            int idx = values.IndexOf(original);
            string provider = idx + 1 < values.Count ? values[idx + 1]! : "";
            if (Version.TryParse(ver.Groups[1].Value, out var v)) list.Add(new DriverPackage(published, original.ToLowerInvariant(), provider, v));
        }
        return list;
    }

    /// <summary>De cada driver (mismo .inf original y proveedor) se queda la versión más nueva; el resto es viejo.</summary>
    public static IReadOnlyList<DriverPackage> OldVersions(IEnumerable<DriverPackage> all) =>
        all.GroupBy(d => (d.Original, d.Provider))
           .SelectMany(g => g.OrderByDescending(d => d.Version).Skip(1))
           .ToList();

    public static Version? InfVersion(string inf)
    {
        var m = InfVer().Match(inf);
        return m.Success && Version.TryParse(m.Groups[1].Value, out var v) ? v : null;
    }

    [GeneratedRegex(@"^oem\d+\.inf$", RegexOptions.IgnoreCase)] private static partial Regex Oem();
    [GeneratedRegex(@"\d{1,2}/\d{1,2}/\d{4}\s+(\d+(?:\.\d+){1,3})")] private static partial Regex VerLine();
    [GeneratedRegex(@"^\s*DriverVer\s*=\s*[^,]+,\s*(\d+(?:\.\d+){1,3})", RegexOptions.Multiline | RegexOptions.IgnoreCase)] private static partial Regex InfVer();
}
