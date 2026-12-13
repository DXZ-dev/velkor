using System.Text.Json;

namespace Velkor.Core.Games;

/// <param name="InstallNames">Otros nombres con que lo registra su launcher en Windows; empiezan por la misma palabra. Con "=" delante, nombre exacto.</param>
/// <param name="PingRegions">Puntos oficiales de ping por región (solo si el juego los publica), región → host.</param>
public sealed record GameEntry(string Id, string Name, string[] Exes, string Store,
    Dictionary<string, string>? PingRegions = null, string[]? InstallNames = null);

public interface IProcessWatcher
{
    event Action<int, string>? Started;
    event Action<int>? Exited;
    void Start();
}

public sealed class GameCatalog
{
    private readonly List<GameEntry> _games;
    private readonly Dictionary<string, GameEntry> _byExe = new(StringComparer.OrdinalIgnoreCase);

    private GameCatalog(IEnumerable<GameEntry> games)
    {
        _games = [];
        foreach (var g in games) AddCustom(g);
    }

    public IReadOnlyList<GameEntry> Games => _games;

    public static GameCatalog LoadEmbedded()
    {
        using var s = typeof(GameCatalog).Assembly.GetManifestResourceStream("Velkor.games.json")
            ?? throw new InvalidOperationException("Falta games.json");
        return new GameCatalog(JsonSerializer.Deserialize<List<GameEntry>>(s) ?? []);
    }

    /// <summary>Busca por nombre de ejecutable, con o sin ruta, sin distinguir mayúsculas.</summary>
    public GameEntry? Match(string exeOrPath) =>
        _byExe.GetValueOrDefault(Path.GetFileName(exeOrPath.Replace('\\', Path.DirectorySeparatorChar)));

    /// <summary>
    /// Reconoce el nombre con que un launcher registra el juego en Windows (Battle.net, EA, Ubisoft, Riot, Steam, Epic…).
    /// Coincide si las palabras del nombre del catálogo (o de un alias) son el comienzo del nombre instalado:
    /// "Battlefield™ 2042" → Battlefield, pero "RustDesk" no es Rust.
    /// </summary>
    public GameEntry? MatchInstalledName(string displayName)
    {
        var words = Words(displayName);
        if (words.Length == 0) return null;
        foreach (var g in Games)
        {
            if (StartsWithWords(words, Words(g.Name))) return g;
            foreach (var alias in g.InstallNames ?? [])
            {
                bool exact = alias.StartsWith('=');
                var a = Words(exact ? alias[1..] : alias);
                if (exact ? a.SequenceEqual(words) : StartsWithWords(words, a)) return g;
            }
        }
        return null;
    }

    private static bool StartsWithWords(string[] name, string[] prefix) =>
        prefix.Length > 0 && prefix.Length <= name.Length && name.Take(prefix.Length).SequenceEqual(prefix);

    private static string[] Words(string s) =>
        System.Text.RegularExpressions.Regex.Split(s.ToLowerInvariant().Replace("'", ""), "[^a-z0-9]+")
            .Where(w => w.Length > 0).ToArray();

    public void AddCustom(GameEntry game)
    {
        _games.RemoveAll(g => g.Id == game.Id);
        _games.Add(game);
        foreach (var exe in game.Exes) _byExe[exe] = game;
    }
}
