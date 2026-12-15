using System.Runtime.InteropServices;
using System.Text.Json;

namespace Velkor.Core.Updates;

public sealed record ReleaseAsset(string Name, long Size, string Url, string? Sha256);
public sealed record ReleaseInfo(Version Version, string Title, string Notes, DateTimeOffset Published, IReadOnlyList<ReleaseAsset> Assets);

/// <summary>Las versiones publicadas en GitHub (Releases del repositorio): cuál es nueva y qué archivo bajar.</summary>
public static class ReleaseFeed
{
    public const string Owner = "DXZ-dev";
    public const string Repo = "velkor";
    public const string ApiUrl = $"https://api.github.com/repos/{Owner}/{Repo}/releases?per_page=20";
    public const string PageUrl = $"https://github.com/{Owner}/{Repo}/releases";

    /// <summary>Versiones estables (sin borradores ni betas), la más nueva primero. JSON roto = lista vacía.</summary>
    public static IReadOnlyList<ReleaseInfo> Parse(string json)
    {
        var list = new List<ReleaseInfo>();
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return list;
            foreach (var r in doc.RootElement.EnumerateArray())
            {
                if (Bool(r, "draft") || Bool(r, "prerelease")) continue;
                if (!TryVersion(Str(r, "tag_name"), out var v)) continue;
                var assets = new List<ReleaseAsset>();
                if (r.TryGetProperty("assets", out var a) && a.ValueKind == JsonValueKind.Array)
                    foreach (var x in a.EnumerateArray())
                    {
                        string? digest = Str(x, "digest");
                        assets.Add(new ReleaseAsset(Str(x, "name") ?? "", x.TryGetProperty("size", out var s) ? s.GetInt64() : 0,
                            Str(x, "browser_download_url") ?? "",
                            digest is not null && digest.StartsWith("sha256:", StringComparison.Ordinal) ? digest[7..] : null));
                    }
                DateTimeOffset.TryParse(Str(r, "published_at"), out var when);
                list.Add(new ReleaseInfo(v, Str(r, "name") ?? $"Velkor {v.ToString(3)}", (Str(r, "body") ?? "").Replace("\r\n", "\n"), when, assets));
            }
        }
        catch (JsonException) { return []; }
        return list.OrderByDescending(x => x.Version).ToList();
    }

    public static ReleaseInfo? NewerThan(IReadOnlyList<ReleaseInfo> releases, Version current) =>
        releases.FirstOrDefault(r => r.Version > Normalize(current));

    /// <summary>x64 = Velkor.exe; otras arquitecturas = Velkor-arm64.exe / Velkor-x86.exe. Null si no hay para esta PC.</summary>
    public static ReleaseAsset? PickAsset(ReleaseInfo r, Architecture arch)
    {
        string name = arch switch
        {
            Architecture.X64 => "Velkor.exe",
            Architecture.Arm64 => "Velkor-arm64.exe",
            Architecture.X86 => "Velkor-x86.exe",
            _ => "",
        };
        return r.Assets.FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase) && IsTrustedUrl(a.Url));
    }

    /// <summary>Solo se descarga de GitHub por https.</summary>
    public static bool IsTrustedUrl(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps &&
        (u.Host == "github.com" || u.Host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase));

    public static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));

    private static bool TryVersion(string? tag, out Version v)
    {
        v = new Version();
        if (tag is null) return false;
        string t = tag.TrimStart('v', 'V');
        int cut = t.IndexOfAny(['-', '+']);
        if (cut >= 0) t = t[..cut];
        if (!Version.TryParse(t, out var parsed)) return false;
        v = Normalize(parsed);
        return true;
    }

    private static string? Str(JsonElement e, string p) => e.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private static bool Bool(JsonElement e, string p) => e.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.True;
}
