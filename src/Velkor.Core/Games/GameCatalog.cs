using System.Text.Json;

namespace Velkor.Core.Games;

public sealed record GameEntry(string Id, string Name, string[] Exes, string Store);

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

    public void AddCustom(GameEntry game)
    {
        _games.RemoveAll(g => g.Id == game.Id);
        _games.Add(game);
        foreach (var exe in game.Exes) _byExe[exe] = game;
    }
}
