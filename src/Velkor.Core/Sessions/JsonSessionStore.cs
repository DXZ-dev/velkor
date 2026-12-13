using System.Text.Json;

namespace Velkor.Core.Sessions;

/// <summary>Historial en sessions\historial.json (máximo 500 partidas).</summary>
public sealed class JsonSessionStore(string folder) : ISessionStore
{
    private const int Max = 500;
    private readonly string _file = Path.Combine(folder, "historial.json");
    private readonly object _gate = new();

    public void Add(GameSession session)
    {
        lock (_gate)
        {
            var all = Load();
            all.Add(session);
            if (all.Count > Max) all.RemoveRange(0, all.Count - Max);
            Directory.CreateDirectory(folder);
            File.WriteAllText(_file + ".tmp", JsonSerializer.Serialize(all));
            File.Move(_file + ".tmp", _file, overwrite: true);
        }
    }

    public IReadOnlyList<GameSession> Recent(int count)
    {
        lock (_gate) return Load().TakeLast(count).ToList();
    }

    private List<GameSession> Load()
    {
        if (!File.Exists(_file)) return [];
        try { return JsonSerializer.Deserialize<List<GameSession>>(File.ReadAllText(_file)) ?? []; }
        catch (JsonException) { return []; }
    }
}
