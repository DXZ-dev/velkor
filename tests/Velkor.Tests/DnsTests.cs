using Velkor.Core.Dns;

namespace Velkor.Tests;

public class DnsTests
{
    private static readonly DnsProvider Cf = DnsProviders.Known.Single(p => p.Name == "Cloudflare");
    private static readonly DnsProvider Google = DnsProviders.Known.Single(p => p.Name == "Google");
    private static readonly DnsProvider Isp = new("Tu proveedor", "192.168.1.1", null, DnsKind.Current);

    [Fact]
    public void Known_HasTheFiveProviders()
    {
        Assert.Equal(["Cloudflare", "Google", "Quad9", "OpenDNS", "AdGuard"], DnsProviders.Known.Select(p => p.Name));
        Assert.Equal("1.1.1.1", Cf.Primary);
        Assert.Equal("1.0.0.1", Cf.Secondary);
    }

    [Fact]
    public void Query_IsAValidDnsPacket()
    {
        var q = DnsPacket.BuildQuery(0x1234, "ab.example.com");
        Assert.Equal(0x12, q[0]); Assert.Equal(0x34, q[1]);
        Assert.Equal(0x01, q[2]); // RD
        Assert.Equal(1, q[5]);    // 1 pregunta
        Assert.Equal(2, q[12]);   // "ab"
        Assert.Equal((byte)'a', q[13]);
        Assert.Equal(0, q[^5]);   // fin del nombre
        Assert.Equal(1, q[^3]);   // tipo A
        Assert.Equal(1, q[^1]);   // clase IN
    }

    [Fact]
    public void Response_MustMatchIdAndBeAnAnswer()
    {
        var resp = new byte[12]; resp[0] = 0x12; resp[1] = 0x34; resp[2] = 0x81; resp[3] = 0x83; // NXDOMAIN cuenta: respondió
        Assert.True(DnsPacket.IsResponseTo(resp, 0x1234));
        Assert.False(DnsPacket.IsResponseTo(resp, 0x9999));
        resp[2] = 0x01;
        Assert.False(DnsPacket.IsResponseTo(resp, 0x1234));
        resp[2] = 0x81; resp[3] = 0x82; // SERVFAIL no cuenta como respuesta buena
        Assert.False(DnsPacket.IsResponseTo(resp, 0x1234));
    }

    [Fact]
    public void RandomName_IsDifferentEachTime_AvoidsCache()
    {
        var r = new Random(1);
        var a = DnsPacket.RandomName(r); var b = DnsPacket.RandomName(r);
        Assert.NotEqual(a, b);
        Assert.Contains('.', a);
    }

    [Fact]
    public void Rank_ByMedian_FailuresLast()
    {
        var ranked = DnsBenchmark.Rank(
        [
            new(Google, [14, 15, 13]),
            new(Cf, [9, 10, 8]),
            new(Isp, [null, null, null]),
        ]);
        Assert.Equal(["Cloudflare", "Google", "Tu proveedor"], ranked.Select(r => r.Provider.Name));
        Assert.Equal(9, ranked[0].MedianMs);
        Assert.Null(ranked[2].MedianMs);
    }

    [Fact]
    public void Rank_MostlyFailing_IsUnreliable_GoesAfterReliableOnes()
    {
        var ranked = DnsBenchmark.Rank([new(Cf, [5, null, null, null]), new(Google, [20, 21, 19, 20])]);
        Assert.Equal("Google", ranked[0].Provider.Name);
        Assert.False(ranked[1].Reliable);
    }

    [Fact]
    public void Auto_SwitchesOnlyAfter3WinsByAtLeast5ms()
    {
        var auto = new DnsAutoPolicy();
        var ranking = DnsBenchmark.Rank([new(Cf, [9, 9, 9]), new(Google, [20, 20, 20])]);
        Assert.Null(auto.Evaluate("Google", ranking, gameOpen: false));
        Assert.Null(auto.Evaluate("Google", ranking, gameOpen: false));
        Assert.Equal("Cloudflare", auto.Evaluate("Google", ranking, gameOpen: false)?.Name);
    }

    [Fact]
    public void Auto_NeverSwitchesWithGameOpen_AndSmallWinsDoNotCount()
    {
        var auto = new DnsAutoPolicy();
        var big = DnsBenchmark.Rank([new(Cf, [9, 9, 9]), new(Google, [20, 20, 20])]);
        for (int i = 0; i < 5; i++) Assert.Null(auto.Evaluate("Google", big, gameOpen: true));
        var small = DnsBenchmark.Rank([new(Cf, [17, 17, 17]), new(Google, [20, 20, 20])]);
        for (int i = 0; i < 5; i++) Assert.Null(auto.Evaluate("Google", small, gameOpen: false));
    }

    [Fact]
    public void Auto_StreakResetsWhenWinnerChanges()
    {
        var auto = new DnsAutoPolicy();
        var cfWins = DnsBenchmark.Rank([new(Cf, [9, 9, 9]), new(Google, [20, 20, 20])]);
        var q9 = DnsProviders.Known.Single(p => p.Name == "Quad9");
        var q9Wins = DnsBenchmark.Rank([new(q9, [8, 8, 8]), new(Google, [20, 20, 20])]);
        auto.Evaluate("Google", cfWins, false); auto.Evaluate("Google", cfWins, false);
        Assert.Null(auto.Evaluate("Google", q9Wins, false));
    }

    [Fact]
    public void Auto_OnlyPicksKnownProviders_NeverNearbyOnes()
    {
        var auto = new DnsAutoPolicy();
        var nearby = new DnsProvider("Regional 1", "64.6.64.6", null, DnsKind.Nearby, "Neustar");
        var ranking = DnsBenchmark.Rank([new(nearby, [3, 3, 3]), new(Cf, [9, 9, 9]), new(Google, [20, 20, 20])]);
        DnsProvider? pick = null;
        for (int i = 0; i < 3; i++) pick = auto.Evaluate("Google", ranking, false);
        Assert.Equal("Cloudflare", pick?.Name);
    }

    [Fact]
    public void Nearby_FiltersUnreliableIpv6KnownAndAnonymous()
    {
        var list = NearbyDns.Pick(
        [
            new("8.8.8.8", "dns.google.", "Google LLC", 1, true, ""),
            new("2001:4860::1", "x.", "X", 1, true, ""),
            new("64.6.64.6", "rec1.ultradns.net.", "UltraDNS", 1, true, ""),
            new("5.5.5.5", "", "Anon", 1, true, ""),
            new("6.6.6.6", "bad.example.", "Bad", 0.5, true, ""),
            new("7.7.7.7", "nosec.example.", "NoSec", 1, false, ""),
            new("9.9.9.10", "err.example.", "Err", 1, true, "timeout"),
        ], max: 6);
        Assert.Equal(["64.6.64.6"], list.Select(p => p.Primary));
        Assert.Equal(DnsKind.Nearby, list[0].Kind);
        Assert.Equal("UltraDNS", list[0].Operator);
    }
}
