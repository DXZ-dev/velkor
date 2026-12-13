using Velkor.Core.AdBlock;

namespace Velkor.Tests;

public class AdBlockFallbackTests
{
    // Una DNS pública conocida de respaldo hace que Chrome/Edge/Windows la "suban" a DNS cifrada y se salten el bloqueador.
    [Theory]
    [InlineData(new[] { "1.1.1.1", "192.168.1.1" }, "192.168.1.1")]
    [InlineData(new[] { "10.0.0.1" }, "10.0.0.1")]
    [InlineData(new[] { "172.20.0.1" }, "172.20.0.1")]
    [InlineData(new[] { "1.1.1.1", "8.8.8.8" }, null)]
    [InlineData(new[] { "127.0.0.1" }, null)]
    [InlineData(new[] { "fe80::1" }, null)]
    [InlineData(new string[0], null)]
    public void Pick_OnlyPrivateRouterAddress(string[] original, string? expected) =>
        Assert.Equal(expected, AdBlockFallback.Pick(original));
}

public class UserBlockTests
{
    private static DomainFilter F(string[] listAllowed, string[] userAllowed, string[] userBlocked) =>
        new(["ads.example.com"], listAllowed, userAllowed, userBlocked);

    [Fact] public void UserBlock_BlocksDomainAndSubdomains() =>
        Assert.Equal(AdDecision.Block, F([], [], ["tiktok.com"]).Decide("api.tiktok.com"));

    [Fact] public void UserBlock_BeatsListAllowance() =>
        Assert.Equal(AdDecision.Block, F(["tracker.net"], [], ["tracker.net"]).Decide("tracker.net"));

    [Fact] public void UserAllow_BeatsUserBlock() =>
        Assert.Equal(AdDecision.Allow, F([], ["x.com"], ["x.com"]).Decide("x.com"));

    [Fact] public void GameSafe_BeatsUserBlock() =>
        Assert.Equal(AdDecision.Allow, F([], [], ["epicgames.com"]).Decide("ping-nae.ds.on.epicgames.com"));
}

public class BlockListCatalogTests
{
    [Fact] public void AdGuardIsDefaultOn() =>
        Assert.Contains(BlockListCatalog.Presets, p => p.Id == "adguard-dns" && p.DefaultOn);

    [Fact] public void Enabled_UsesDefaultsWhenUserNeverChose() =>
        Assert.Equal(["adguard-dns"], BlockListCatalog.Enabled(null).Select(s => s.Id));

    [Fact] public void Enabled_AddsCustomUrls()
    {
        var s = BlockListCatalog.Enabled(["adguard-dns", "https://example.org/my.txt"]);
        Assert.Contains(s, x => x.Url == "https://example.org/my.txt");
        Assert.Equal(2, s.Count);
    }

    [Theory]
    [InlineData("https://example.org/list.txt", true)]
    [InlineData("http://example.org/list.txt", false)]
    [InlineData("file:///c:/x.txt", false)]
    [InlineData("hola", false)]
    public void IsValidUrl_OnlyHttps(string url, bool ok) => Assert.Equal(ok, BlockListCatalog.IsValidUrl(url));
}
