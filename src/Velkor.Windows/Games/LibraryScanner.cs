using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Velkor.Core.Games;

namespace Velkor.Windows.Games;

/// <summary>Cuenta qué juegos del catálogo están instalados (Steam y Epic). Lo que no encuentra no cuenta.</summary>
public static partial class LibraryScanner
{
    public static IReadOnlyList<GameEntry> FindInstalled(GameCatalog catalog)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var n in SteamNames()) names.Add(n);
        foreach (var n in EpicNames()) names.Add(n);
        return catalog.Games.Where(g => names.Any(n => Same(n, g))).ToList();
    }

    public static IReadOnlyList<string> Launchers()
    {
        var found = new List<string>();
        if (SteamRoot() is not null) found.Add("Steam");
        if (Directory.Exists(EpicManifests)) found.Add("Epic Games");
        if (Directory.Exists(Path.Combine(Pf86, "Battle.net"))) found.Add("Battle.net");
        if (Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Riot Games"))) found.Add("Riot");
        if (Directory.Exists(Path.Combine(Pf, "EA Games")) || Directory.Exists(Path.Combine(Pf, "Electronic Arts"))) found.Add("EA");
        if (Directory.Exists(Path.Combine(Pf86, "Ubisoft"))) found.Add("Ubisoft");
        return found;
    }

    private static bool Same(string installed, GameEntry g)
    {
        string a = Normalize(installed), b = Normalize(g.Name);
        return a == b || a.StartsWith(b, StringComparison.Ordinal) || b.StartsWith(a, StringComparison.Ordinal) && a.Length > 4;
    }

    private static string Normalize(string s) => NonAlnum().Replace(s.ToLowerInvariant(), "");

    private static string Pf => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
    private static string Pf86 => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
    private static string EpicManifests =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Epic\EpicGamesLauncher\Data\Manifests");

    private static string? SteamRoot()
    {
        using var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
        var p = k?.GetValue("SteamPath") as string;
        return p is not null && Directory.Exists(p) ? p : null;
    }

    private static IEnumerable<string> SteamNames()
    {
        var root = SteamRoot();
        if (root is null) yield break;
        var libs = new List<string> { root };
        var vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
        if (File.Exists(vdf))
            libs.AddRange(VdfPath().Matches(SafeRead(vdf)).Select(m => m.Groups[1].Value.Replace(@"\\", @"\")));
        foreach (var lib in libs.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var apps = Path.Combine(lib, "steamapps");
            if (!Directory.Exists(apps)) continue;
            foreach (var f in Directory.EnumerateFiles(apps, "appmanifest_*.acf"))
            {
                var m = VdfName().Match(SafeRead(f));
                if (m.Success) yield return m.Groups[1].Value;
            }
        }
    }

    private static IEnumerable<string> EpicNames()
    {
        if (!Directory.Exists(EpicManifests)) yield break;
        foreach (var f in Directory.EnumerateFiles(EpicManifests, "*.item"))
        {
            string? name = null;
            try { name = JsonDocument.Parse(SafeRead(f)).RootElement.GetProperty("DisplayName").GetString(); }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException) { }
            if (name is not null) yield return name;
        }
    }

    private static string SafeRead(string path)
    {
        try { return File.ReadAllText(path); } catch (IOException) { return ""; } catch (UnauthorizedAccessException) { return ""; }
    }

    [GeneratedRegex("\"path\"\\s+\"([^\"]+)\"")] private static partial Regex VdfPath();
    [GeneratedRegex("\"name\"\\s+\"([^\"]+)\"")] private static partial Regex VdfName();
    [GeneratedRegex("[^a-z0-9]")] private static partial Regex NonAlnum();
}
