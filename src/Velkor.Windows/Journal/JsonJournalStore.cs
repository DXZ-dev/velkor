using System.Text.Json;
using Velkor.Core.Journal;

namespace Velkor.Windows.Journal;

/// <summary>Un archivo JSON por sesión en %LOCALAPPDATA%\Velkor\journal. Guarda las últimas 50 sesiones.</summary>
public sealed class JsonJournalStore(string? folder = null) : IJournalStore
{
    private const int KeepSessions = 50;
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private readonly string _folder = folder ?? AppPaths.Journal;
    private readonly Dictionary<string, List<ChangeRecord>> _cache = new();
    private readonly object _gate = new();

    public void Save(ChangeRecord record)
    {
        lock (_gate)
        {
            var list = Load(record.SessionId);
            int i = list.FindIndex(r => r.Id == record.Id);
            if (i >= 0) list[i] = record; else list.Add(record);
            AppPaths.WriteAtomic(FileFor(record.SessionId), JsonSerializer.Serialize(list, Json));
        }
    }

    public IReadOnlyList<ChangeRecord> LoadAll()
    {
        lock (_gate)
        {
            Prune();
            return Directory.EnumerateFiles(_folder, "*.json")
                .SelectMany(f => Load(Path.GetFileNameWithoutExtension(f)))
                .OrderBy(r => r.Sequence)
                .ToList();
        }
    }

    private List<ChangeRecord> Load(string sessionId)
    {
        if (_cache.TryGetValue(sessionId, out var cached)) return cached;
        var list = new List<ChangeRecord>();
        string file = FileFor(sessionId);
        if (File.Exists(file))
        {
            try { list = JsonSerializer.Deserialize<List<ChangeRecord>>(File.ReadAllText(file)) ?? []; }
            catch (JsonException) { File.Move(file, file + ".bad", overwrite: true); }
        }
        _cache[sessionId] = list;
        return list;
    }

    private void Prune()
    {
        var files = new DirectoryInfo(_folder).GetFiles("*.json").OrderByDescending(f => f.LastWriteTimeUtc).ToList();
        foreach (var old in files.Skip(KeepSessions))
        {
            // Nunca se borra una sesión con cambios sin deshacer.
            var recs = Load(Path.GetFileNameWithoutExtension(old.Name));
            if (recs.All(r => r.State is not (ChangeRecordState.Active or ChangeRecordState.Pending)))
            {
                old.Delete();
                _cache.Remove(Path.GetFileNameWithoutExtension(old.Name));
            }
        }
    }

    private string FileFor(string sessionId) =>
        Path.Combine(_folder, string.Concat(sessionId.Split(Path.GetInvalidFileNameChars())) + ".json");
}
