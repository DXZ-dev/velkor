using Velkor.Core.AdBlock;

namespace Velkor.Windows.AdBlock;

public sealed record LoadedLists(ParsedList Lists, DateTime UpdatedUtc, bool FromCache);

/// <summary>
/// Descarga la lista de AdGuard DNS (pensada para bloquear por DNS sin romper páginas) a %LOCALAPPDATA%\Velkor\adblock
/// y la renueva cada 24 h. Sin internet se usa la copia guardada.
/// </summary>
public static class BlockListStore
{
    private static string Folder => Path.Combine(AppPaths.Root, "adblock");
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    static BlockListStore() => Http.DefaultRequestHeaders.UserAgent.ParseAdd("Velkor-AdBlock/1.0");

    /// <summary>null si no hay lista ni descargada ni guardada.</summary>
    public static async Task<LoadedLists?> LoadAsync(IReadOnlyList<BlockListSource> sources, bool forceDownload, CancellationToken ct)
    {
        Directory.CreateDirectory(Folder);
        var blocked = new HashSet<string>(StringComparer.Ordinal);
        var allowed = new HashSet<string>(StringComparer.Ordinal);
        DateTime oldest = DateTime.MaxValue;
        bool fromCache = false;
        foreach (var src in sources)
        {
            string name = src.Id, url = src.Url;
            string file = Path.Combine(Folder, name + ".txt");
            bool stale = !File.Exists(file) || DateTime.UtcNow - File.GetLastWriteTimeUtc(file) > TimeSpan.FromHours(24);
            if (stale || forceDownload)
            {
                try
                {
                    string text = await Http.GetStringAsync(url, ct);
                    // Una respuesta rara (portal cautivo, error) no sustituye a una lista buena.
                    // Las listas pequeñas tuyas también valen: basta con que tengan algún dominio.
                    if (BlockListParser.Parse(text).Blocked.Count > 0) await AppPathsWrite(file, text);
                }
                catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException) { fromCache = true; }
            }
            if (!File.Exists(file)) continue;
            var p = BlockListParser.Parse(await File.ReadAllTextAsync(file, ct));
            blocked.UnionWith(p.Blocked);
            allowed.UnionWith(p.Allowed);
            oldest = new[] { oldest, File.GetLastWriteTimeUtc(file) }.Min();
        }
        if (oldest == DateTime.MaxValue) oldest = DateTime.UtcNow;
        return blocked.Count == 0 && sources.Count > 0 ? null : new LoadedLists(new ParsedList(blocked, allowed), oldest, fromCache);
    }

    private static Task AppPathsWrite(string file, string text) => Task.Run(() => AppPaths.WriteAtomic(file, text));
}
