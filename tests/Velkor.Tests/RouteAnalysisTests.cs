using System.Net;
using Velkor.Core.Diagnostics;

namespace Velkor.Tests;

public class RouteAnalysisTests
{
    private static HopStats Hop(int ttl, string ip, params int?[] s) => new(ttl, IPAddress.Parse(ip), s);
    private static int?[] Ok(int ms, int n = 20) => Enumerable.Repeat<int?>(ms, n).ToArray();
    private static int?[] Lossy(int ms, int lost, int n = 20) => Enumerable.Range(0, n).Select(i => i < lost ? (int?)null : ms).ToArray();

    private static List<HopStats> Healthy() =>
    [
        Hop(1, "192.168.1.1", Ok(1)),
        Hop(2, "10.20.0.1", Ok(8)),
        Hop(3, "100.64.3.1", Ok(9)),
        Hop(4, "62.10.10.1", Ok(20)),
        Hop(5, "3.3.3.3", Ok(35)),
    ];

    [Fact]
    public void Segments_RouterProviderInternetServer()
    {
        var r = RouteAnalyzer.Analyze(Healthy(), "Wi-Fi", null);
        Assert.Equal(["Tu PC → router", "Proveedor", "Internet", "Servidor"], r.Segments.Select(s => s.Name));
        Assert.All(r.Segments, s => Assert.False(s.Problem));
        Assert.Equal(35, r.Segments[^1].MedianMs);
    }

    [Fact]
    public void LossAtMiddleHop_ThatDoesNotReachServer_IsIgnored()
    {
        var hops = Healthy();
        hops[3] = Hop(4, "62.10.10.1", Lossy(20, 15)); // el router intermedio ignora pings, no es un problema
        var r = RouteAnalyzer.Analyze(hops, "Ethernet", null);
        Assert.All(r.Segments, s => Assert.False(s.Problem));
    }

    [Fact]
    public void WifiLossAtRouter_IsTheProblem_WithWifiFixes()
    {
        var hops = Healthy();
        hops[0] = Hop(1, "192.168.1.1", Lossy(4, 2));
        hops[4] = Hop(5, "3.3.3.3", Lossy(35, 2));
        var r = RouteAnalyzer.Analyze(hops, "Wi-Fi", new WifiInfo(45, 6));
        Assert.True(r.Segments[0].Problem);
        Assert.Contains(r.Fixes, f => f.Id == "cable" && !f.Automatic);
        Assert.Contains(r.Fixes, f => f.Id == "5ghz");
        Assert.Contains(r.Fixes, f => f.Id == "wifiscan" && f.Automatic);
        Assert.Contains(r.Fixes, f => f.Id == "nicpower" && f.Automatic);
    }

    [Fact]
    public void ProviderLatencyJump_ReachingServer_BlamesProvider()
    {
        var hops = Healthy();
        hops[1] = Hop(2, "10.20.0.1", Ok(70));
        hops[2] = Hop(3, "100.64.3.1", Ok(72));
        hops[3] = Hop(4, "62.10.10.1", Ok(80));
        hops[4] = Hop(5, "3.3.3.3", Ok(95));
        var r = RouteAnalyzer.Analyze(hops, "Ethernet", null);
        Assert.True(r.Segments.Single(s => s.Name == "Proveedor").Problem);
        Assert.False(r.Segments[0].Problem);
        Assert.Contains(r.Fixes, f => f.Id == "isp" && !f.Automatic);
    }

    [Fact]
    public void SlowRouterOnEthernet_SuggestsDownloadsAndRestart()
    {
        var hops = Healthy();
        hops[0] = Hop(1, "192.168.1.1", Ok(25));
        var r = RouteAnalyzer.Analyze(hops, "Ethernet", null);
        Assert.True(r.Segments[0].Problem);
        Assert.Contains(r.Fixes, f => f.Id == "downloads" && f.Automatic);
        Assert.Contains(r.Fixes, f => f.Id == "router-restart");
    }

    [Fact]
    public void ServerNotAnsweringPing_IsNotReportedAsLoss()
    {
        var hops = Healthy();
        hops[4] = new HopStats(5, null, Enumerable.Repeat<int?>(null, 20).ToArray());
        var r = RouteAnalyzer.Analyze(hops, "Ethernet", null);
        Assert.False(r.Segments[^1].Problem);
        Assert.Null(r.Segments[^1].MedianMs);
        Assert.Contains("no responde", r.Segments[^1].Detail);
    }

    [Fact]
    public void ShortRoute_StillHasRouterAndServer()
    {
        var r = RouteAnalyzer.Analyze([Hop(1, "192.168.1.1", Ok(1)), Hop(2, "8.8.8.8", Ok(12))], "Ethernet", null);
        Assert.Equal("Tu PC → router", r.Segments[0].Name);
        Assert.Equal("Servidor", r.Segments[^1].Name);
    }

    [Theory]
    [InlineData("    Señal                  : 82%\r\n    Canal                  : 36\r\n", 82, 36)]
    [InlineData("    Signal                 : 40%\r\n    Channel                : 6\r\n", 40, 6)]
    public void WifiInfo_ParsesNetshInEnglishAndSpanish(string text, int signal, int channel)
    {
        var w = WifiInfo.ParseNetsh(text)!;
        Assert.Equal(signal, w.SignalPercent);
        Assert.Equal(channel, w.Channel);
        Assert.Equal(channel <= 14, w.Is24GHz);
    }
}
