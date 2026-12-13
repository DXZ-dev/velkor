namespace Velkor.Core.Tweaks;

/// <param name="Packages">Nombres de paquete Appx; un * al final es “empieza por”.</param>
public sealed record BloatItem(string Id, string Title, IReadOnlyList<string> Packages, bool DefaultOn = true, string? Note = null);

/// <summary>
/// Apps preinstaladas que se pueden quitar sin riesgo. Lista cerrada: nunca la Tienda, Fotos, Calculadora, Edge,
/// drivers ni las piezas de Xbox que usan los juegos para iniciar sesión.
/// </summary>
public static class BloatCatalog
{
    public static readonly IReadOnlyList<BloatItem> Items =
    [
        new("games", "Juegos preinstalados (Candy Crush…)", ["king.com.*", "Microsoft.MicrosoftMahjong", "Microsoft.MicrosoftJigsaw"]),
        new("news", "Microsoft News y El Tiempo", ["Microsoft.BingNews", "Microsoft.BingWeather"]),
        new("clipchamp", "Clipchamp", ["Clipchamp.Clipchamp"]),
        new("solitaire", "Solitaire Collection", ["Microsoft.MicrosoftSolitaireCollection"]),
        new("tips", "Consejos y Obtener ayuda", ["Microsoft.Getstarted", "Microsoft.GetHelp"]),
        new("feedback", "Centro de opiniones", ["Microsoft.WindowsFeedbackHub"]),
        new("teams", "Teams personal", ["MicrosoftTeams"]),
        new("xbox", "Apps de Xbox", ["Microsoft.GamingApp", "Microsoft.XboxApp"], DefaultOn: false, Note: "Las usa Game Pass"),
    ];

    public static BloatItem? Match(string package) =>
        Items.FirstOrDefault(i => i.Packages.Any(p => p.EndsWith('*')
            ? package.StartsWith(p[..^1], StringComparison.OrdinalIgnoreCase)
            : package.Equals(p, StringComparison.OrdinalIgnoreCase)));
}

/// <summary>Programas que no hace falta abrir con Windows. Discord, audio, antivirus y drivers nunca se tocan.</summary>
public static class StartupCatalog
{
    private static readonly string[] Prefixes =
    [
        "Spotify", "MicrosoftEdgeAutoLaunch", "com.squirrel.Teams", "MicrosoftTeams", "ms-teams", "Skype", "EpicGamesLauncher", "Steam",
        "EADM", "EA Desktop", "Ubisoft", "UbisoftConnect", "GalaxyClient", "GOG Galaxy", "Battle.net", "Opera Browser Assistant",
        "Opera GX Browser Assistant", "CCleaner", "Cortana", "AdobeAAMUpdater", "Adobe Creative Cloud", "iTunesHelper", "Zoom",
    ];

    public static bool IsNonEssential(string name) =>
        Prefixes.Any(p => name.StartsWith(p, StringComparison.OrdinalIgnoreCase));
}

/// <summary>Servicios que casi nadie usa: pasan a manual (Windows los arranca si algún día hacen falta). Nunca se borran.</summary>
public static class ServicesCatalog
{
    public static readonly IReadOnlyList<string> ToManual =
        ["Fax", "MapsBroker", "RetailDemo", "WMPNetworkSvc", "DiagTrack", "dmwappushservice"];
}
