using System.Net;
using Velkor.Core.Games;
using Velkor.Core.Network;

namespace Velkor.Tests;

public class PingTargetSelectorTests
{
    private static readonly IPAddress Internet = IPAddress.Parse("1.1.1.1");
    private static readonly IPAddress Server = IPAddress.Parse("3.80.10.20");
    private static readonly IPAddress NaEast = IPAddress.Parse("44.192.143.151");

    private static GameEntry Fortnite => new("fortnite", "Fortnite", ["FortniteClient-Win64-Shipping.exe"], "Epic Games",
        new Dictionary<string, string> { ["NA-East"] = "ping-nae.ds.on.epicgames.com" });

    private static GameEntry NoRegions => new("valorant", "Valorant", ["VALORANT-Win64-Shipping.exe"], "Riot");

    [Fact]
    public void NoGame_UsesInternet()
    {
        var s = new PingTargetSelector(Internet);
        var t = s.Choose(null, null, null);
        Assert.Equal(Internet, t.Address);
        Assert.Equal("Internet", t.Label);
    }

    [Fact]
    public void GameServerFound_UsesServer()
    {
        var s = new PingTargetSelector(Internet);
        var t = s.Choose(Fortnite, Server, null);
        Assert.Equal(Server, t.Address);
        Assert.Equal("Fortnite · servidor de la partida", t.Label);
    }

    [Fact]
    public void SilentServer_FallsBackToClosestRegion()
    {
        var s = new PingTargetSelector(Internet);
        s.Choose(Fortnite, Server, null);
        for (int i = 0; i < PingTargetSelector.SilentAfter; i++) s.Report(Server, null);
        var t = s.Choose(Fortnite, Server, new RegionTarget("NA-East", NaEast));
        Assert.Equal(NaEast, t.Address);
        Assert.Equal("Fortnite · región NA-East", t.Label);
        Assert.True(s.IsServerSilent(Server));
    }

    [Fact]
    public void ServerThatAnswersSometimes_IsNotSilent()
    {
        var s = new PingTargetSelector(Internet);
        for (int i = 0; i < PingTargetSelector.SilentAfter - 1; i++) s.Report(Server, null);
        s.Report(Server, 40);
        for (int i = 0; i < PingTargetSelector.SilentAfter - 1; i++) s.Report(Server, null);
        Assert.False(s.IsServerSilent(Server));
        Assert.Equal(Server, s.Choose(Fortnite, Server, new RegionTarget("NA-East", NaEast)).Address);
    }

    [Fact]
    public void SilentServer_WithoutRegions_UsesInternetAndSaysWhy()
    {
        var s = new PingTargetSelector(Internet);
        for (int i = 0; i < PingTargetSelector.SilentAfter; i++) s.Report(Server, null);
        var t = s.Choose(NoRegions, Server, null);
        Assert.Equal(Internet, t.Address);
        Assert.Equal("Internet (el servidor de Valorant no responde al ping)", t.Label);
    }

    [Fact]
    public void GameOpen_ServerNotFoundYet_UsesRegionIfKnown()
    {
        var s = new PingTargetSelector(Internet);
        var t = s.Choose(Fortnite, null, new RegionTarget("NA-East", NaEast));
        Assert.Equal(NaEast, t.Address);
    }

    [Fact]
    public void ClosestRegion_PicksLowestAverage_IgnoresSilentOnes()
    {
        var best = RegionPicker.Closest(
        [
            new RegionMeasurement("EU", IPAddress.Parse("13.37.152.32"), [123, 121, 125]),
            new RegionMeasurement("NA-East", NaEast, [43, 45, 41]),
            new RegionMeasurement("ME", IPAddress.Parse("15.184.13.112"), [null, null, null]),
        ]);
        Assert.NotNull(best);
        Assert.Equal("NA-East", best!.Name);
    }

    [Fact]
    public void ClosestRegion_AllSilent_ReturnsNull()
    {
        Assert.Null(RegionPicker.Closest([new RegionMeasurement("ME", NaEast, [null, null])]));
    }

    [Fact]
    public void Catalog_Fortnite_HasAllEightEpicRegions()
    {
        var f = GameCatalog.LoadEmbedded().Games.Single(g => g.Id == "fortnite");
        Assert.Equal(8, f.PingRegions!.Count);
        Assert.All(f.PingRegions.Values, h => Assert.EndsWith(".ds.on.epicgames.com", h));
    }
}
