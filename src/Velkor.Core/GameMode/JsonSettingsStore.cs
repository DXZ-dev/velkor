using System.Text.Json;

namespace Velkor.Core.GameMode;

/// <summary>settings.json. Si falta o está dañado se usan los valores por defecto y se guarda el dañado aparte.</summary>
public sealed class JsonSettingsStore(string path) : ISettingsStore
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public AppSettings Load()
    {
        if (!File.Exists(path)) return AppSettings.Default;
        try
        {
            var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Json);
            if (s?.GameMode is null) throw new JsonException("vacío");
            return s with { PerGame = s.PerGame ?? new(), CustomGames = s.CustomGames ?? new(), Prefs = s.Prefs ?? AppPrefs.Default };
        }
        catch (JsonException)
        {
            File.Move(path, Path.Combine(Path.GetDirectoryName(path)!, "settings.bad.json"), overwrite: true);
            return AppSettings.Default;
        }
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(settings, Json));
        File.Move(tmp, path, overwrite: true);
    }
}
