using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Velkor.Core.Games;

namespace Velkor.Windows.Games;

/// <summary>
/// Cuenta qué juegos del catálogo están instalados: bibliotecas de Steam y Epic, y la lista de programas
/// instalados de Windows (donde se registran Battle.net, EA app, Ubisoft Connect, Riot, Rockstar, GOG…).
/// Lo que no encuentra no cuenta.
/// </summary>
public static partial class LibraryScanner
{
    public static IReadOnlyList<GameEntry> FindInstalled(GameCatalog catalog)
    {
        var found = new Dictionary<string, GameEntry>();
        foreach (var n in SteamNames().Concat(EpicNames()).Concat(InstalledPrograms()))
            if (catalog.MatchInstalledName(n) is { } g) found.TryAdd(g.Id, g);
        return catalog.Games.Where(g => found.ContainsKey(g.Id)).ToList();
    }

    public static IReadOnlyList<string> Launchers()
    {
        var programs = InstalledPrograms().ToList();
        bool Has(string prefix) => programs.Any(p => p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        var found = new List<string>();
        if (SteamRoot() is not null || Has("Steam")) found.Add("Steam");
        if (Directory.Exists(EpicManifests) || Has("Epic Games Launcher")) found.Add("Epic Games");
        if (Directory.Exists(Path.Combine(Pf86, "Battle.net")) || Has("Battle.net")) found.Add("Battle.net");
        if (Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Riot Games")) || Has("Riot Client")) found.Add("Riot");
        if (Directory.Exists(Path.Combine(Pf, "Electronic Arts")) || Has("EA app")) found.Add("EA");
        if (Directory.Exists(Path.Combine(Pf86, "Ubisoft")) || Has("Ubisoft Connect")) found.Add("Ubisoft");
        if (Has("Rockstar Games Launcher")) found.Add("Rockstar");
        if (Has("GOG GALAXY")) found.Add("GOG");
        return found;
    }

    /// <summary>Nombres de la lista de programas instalados (equipo 64 y 32 bits, y usuario).</summary>
    private static IEnumerable<string> InstalledPrograms()
    {
        const string Uninstall = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
        var roots = new List<RegistryKey>();
        try { roots.Add(RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        try { roots.Add(RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        roots.Add(Registry.CurrentUser);
        var names = new List<string>();
        foreach (var root in roots.Distinct())
        {
            try
            {
                using var u = root.OpenSubKey(Uninstall);
                if (u is null) continue;
                foreach (var sub in u.GetSubKeyNames())
                {
                    using var k = u.OpenSubKey(sub);
                    if (k?.GetValue("DisplayName") is string n && n.Length > 0) names.Add(n);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        }
        return names;
    }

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
}
