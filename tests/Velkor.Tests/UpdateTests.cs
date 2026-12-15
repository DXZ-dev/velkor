using Velkor.Core.Updates;

namespace Velkor.Tests;

public class UpdateTests
{
    private const string Json = """
    [
      {"tag_name":"v0.4.0","name":"Velkor 0.4.0","body":"## Novedades\n- Actualizaciones","published_at":"2026-12-14T10:00:00Z","draft":false,"prerelease":false,
       "assets":[{"name":"Velkor.exe","size":1000,"browser_download_url":"https://github.com/DXZ-dev/velkor/releases/download/v0.4.0/Velkor.exe","digest":"sha256:abc123"},
                 {"name":"Velkor-arm64.exe","size":900,"browser_download_url":"https://github.com/DXZ-dev/velkor/releases/download/v0.4.0/Velkor-arm64.exe"}]},
      {"tag_name":"v0.5.0-beta","name":"Beta","body":"","published_at":"2026-12-15T10:00:00Z","draft":false,"prerelease":true,"assets":[]},
      {"tag_name":"v0.3.0","name":"Velkor 0.3.0","body":"Primera","published_at":"2026-12-13T10:00:00Z","draft":false,"prerelease":false,
       "assets":[{"name":"Velkor.exe","size":800,"browser_download_url":"https://github.com/DXZ-dev/velkor/releases/download/v0.3.0/Velkor.exe"}]}
    ]
    """;

    [Fact]
    public void Parse_SkipsPrereleasesAndOrdersNewestFirst()
    {
        var r = ReleaseFeed.Parse(Json);
        Assert.Equal(["0.4.0", "0.3.0"], r.Select(x => x.Version.ToString(3)));
        Assert.Equal("## Novedades\n- Actualizaciones", r[0].Notes);
    }

    [Fact]
    public void Latest_NewerThanCurrent()
    {
        var r = ReleaseFeed.Parse(Json);
        Assert.Equal("0.4.0", ReleaseFeed.NewerThan(r, new Version(0, 3, 0))!.Version.ToString(3));
        Assert.Null(ReleaseFeed.NewerThan(r, new Version(0, 4, 0)));
    }

    [Theory]
    [InlineData("X64", "Velkor.exe")]
    [InlineData("Arm64", "Velkor-arm64.exe")]
    [InlineData("X86", null)]
    public void PickAsset_ByArchitecture(string arch, string? expected)
    {
        var rel = ReleaseFeed.Parse(Json)[0];
        Assert.Equal(expected, ReleaseFeed.PickAsset(rel, Enum.Parse<System.Runtime.InteropServices.Architecture>(arch))?.Name);
    }

    [Fact]
    public void Asset_KeepsSha256()
    {
        var a = ReleaseFeed.PickAsset(ReleaseFeed.Parse(Json)[0], System.Runtime.InteropServices.Architecture.X64)!;
        Assert.Equal("abc123", a.Sha256);
        Assert.Equal(1000, a.Size);
    }

    [Theory]
    [InlineData("https://github.com/DXZ-dev/velkor/releases/download/v0.4.0/Velkor.exe", true)]
    [InlineData("https://objects.githubusercontent.com/x", true)]
    [InlineData("http://github.com/x", false)]
    [InlineData("https://evil.example.com/Velkor.exe", false)]
    public void TrustedDownloadHost(string url, bool ok) => Assert.Equal(ok, ReleaseFeed.IsTrustedUrl(url));

    [Fact]
    public void BadJson_GivesEmpty() => Assert.Empty(ReleaseFeed.Parse("{ no es json"));
}
