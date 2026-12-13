using Velkor.Core.AdBlock;
using Velkor.Core.Dns;

namespace Velkor.Tests;

public class BlockListParserTests
{
    [Fact]
    public void Parse_HostsAndAdblockSyntax()
    {
        var p = BlockListParser.Parse("""
            # comentario
            ! comentario adblock
            0.0.0.0 ads.example.com
            127.0.0.1 tracker.example.net # al final
            0.0.0.0 localhost
            ||doubleclick.net^
            ||Metrics.Example.ORG^
            @@||cdn.example.com^
            ||bad.example.com^$third-party
            /regex.*/
            ||*.wild.com^
            example.info
            """);
        Assert.Contains("ads.example.com", p.Blocked);
        Assert.Contains("tracker.example.net", p.Blocked);
        Assert.Contains("doubleclick.net", p.Blocked);
        Assert.Contains("metrics.example.org", p.Blocked);
        Assert.Contains("example.info", p.Blocked);
        Assert.Contains("cdn.example.com", p.Allowed);
        Assert.DoesNotContain("localhost", p.Blocked);
        Assert.DoesNotContain("bad.example.com", p.Blocked);   // con modificadores: no es una regla de DNS simple
        Assert.DoesNotContain(p.Blocked, d => d.Contains('*') || d.Contains('/'));
    }
}

public class DomainFilterTests
{
    private static DomainFilter F(string[] blocked, string[]? allowed = null, string[]? user = null) =>
        new(blocked, allowed ?? [], user ?? []);

    [Fact]
    public void BlocksDomainAndSubdomains_NotParents()
    {
        var f = F(["ads.example.com"]);
        Assert.Equal(AdDecision.Block, f.Decide("ads.example.com"));
        Assert.Equal(AdDecision.Block, f.Decide("x.ADS.example.com."));
        Assert.Equal(AdDecision.Allow, f.Decide("example.com"));
        Assert.Equal(AdDecision.Allow, f.Decide("notads.example.com"));
    }

    [Fact]
    public void AllowWins_ListExceptionsAndUser()
    {
        var f = F(["example.com"], allowed: ["cdn.example.com"], user: ["shop.example.com"]);
        Assert.Equal(AdDecision.Allow, f.Decide("img.cdn.example.com"));
        Assert.Equal(AdDecision.Allow, f.Decide("shop.example.com"));
        Assert.Equal(AdDecision.Block, f.Decide("ads.example.com"));
    }

    [Theory]
    [InlineData("ping-use1.ds.on.epicgames.com")]
    [InlineData("datarouter.ol.epicgames.com")]
    [InlineData("client.easyanticheat.net")]
    [InlineData("battleye.com")]
    [InlineData("prod.demonware.net")]
    [InlineData("profile.callofduty.com")]
    [InlineData("discord.com")]
    [InlineData("steamcommunity.com")]
    [InlineData("download.windowsupdate.com")]
    public void GamesAntiCheatAndUpdates_NeverBlocked(string name)
    {
        var f = F([name, "epicgames.com", "easyanticheat.net", "demonware.net", "windowsupdate.com", "discord.com"]);
        Assert.Equal(AdDecision.Allow, f.Decide(name));
    }

    [Fact]
    public void FirefoxCanary_TurnsOffBrowserDoh()
    {
        Assert.Equal(AdDecision.Canary, F([]).Decide("use-application-dns.net"));
    }
}

public class DnsWireTests
{
    [Fact]
    public void ParseQuery_ReadsNameTypeAndId()
    {
        var q = DnsPacket.BuildQuery(0x1234, "Ads.Example.com");
        Assert.True(DnsWire.TryParseQuery(q, out var dq));
        Assert.Equal(0x1234, dq.Id);
        Assert.Equal("ads.example.com", dq.Name);
        Assert.Equal(DnsWire.TypeA, dq.Type);
    }

    [Fact]
    public void ParseQuery_RejectsGarbage()
    {
        Assert.False(DnsWire.TryParseQuery(new byte[5], out _));
        Assert.False(DnsWire.TryParseQuery([0, 1, 0x81, 0x80, 0, 1, 0, 0, 0, 0, 0, 0, 3, 97], out _)); // respuesta y nombre cortado
    }

    [Fact]
    public void Blocked_A_AnswersZeroAddress()
    {
        var q = DnsPacket.BuildQuery(7, "ads.example.com");
        DnsWire.TryParseQuery(q, out var dq);
        var r = DnsWire.Blocked(q, dq);
        Assert.True(DnsPacket.IsResponseTo(r, 7));
        Assert.Equal(1, r[7]);                                // 1 respuesta
        Assert.Equal(new byte[] { 0, 0, 0, 0 }, r[^4..]);     // 0.0.0.0
        Assert.Equal(0, r[3] & 0x0F);                         // sin error
    }

    [Fact]
    public void Blocked_AAAA_AnswersUnspecified_OtherTypesEmpty()
    {
        var q6 = WithType(DnsPacket.BuildQuery(8, "ads.example.com"), DnsWire.TypeAAAA);
        DnsWire.TryParseQuery(q6, out var d6);
        var r6 = DnsWire.Blocked(q6, d6);
        Assert.Equal(1, r6[7]);
        Assert.Equal(new byte[16], r6[^16..]);

        var qmx = WithType(DnsPacket.BuildQuery(9, "ads.example.com"), 15);
        DnsWire.TryParseQuery(qmx, out var dmx);
        Assert.Equal(0, DnsWire.Blocked(qmx, dmx)[7]);
    }

    [Fact]
    public void NxDomainAndServFail_RcodesAndId()
    {
        var q = DnsPacket.BuildQuery(10, "use-application-dns.net");
        DnsWire.TryParseQuery(q, out var dq);
        Assert.Equal(3, DnsWire.Error(q, dq, DnsWire.NxDomain)[3] & 0x0F);
        var sf = DnsWire.Error(q, dq, DnsWire.ServFail);
        Assert.Equal(2, sf[3] & 0x0F);
        Assert.Equal(10, sf[1]);
    }

    [Fact]
    public void MinTtl_ReadsAnswersWithCompression_AndWithIdRewrites()
    {
        var q = DnsPacket.BuildQuery(11, "a.example.com");
        DnsWire.TryParseQuery(q, out var dq);
        // respuesta con dos registros A comprimidos (puntero 0xC00C), TTL 300 y 60
        var resp = q.ToList();
        resp[2] = 0x81; resp[3] = 0x80; resp[7] = 2;
        foreach (var ttl in new[] { 300, 60 })
            resp.AddRange([0xC0, 0x0C, 0, 1, 0, 1, 0, 0, (byte)(ttl >> 8), (byte)ttl, 0, 4, 1, 2, 3, 4]);
        var r = resp.ToArray();
        Assert.Equal(60u, DnsWire.MinTtl(r));
        var re = DnsWire.WithId(r, 0xBEEF);
        Assert.Equal(0xBE, re[0]); Assert.Equal(0xEF, re[1]);
        Assert.Equal(0x0B, r[1]); // el original no cambia
        Assert.Null(DnsWire.MinTtl(q)); // sin respuestas
    }

    private static byte[] WithType(byte[] q, ushort type)
    {
        q[^4] = (byte)(type >> 8); q[^3] = (byte)type;
        return q;
    }
}

public class DnsCacheTests
{
    [Fact]
    public void ExpiresByTtl_AndClampsTtl()
    {
        var c = new DnsCache(maxEntries: 2);
        var t0 = DateTime.UtcNow;
        c.Put("a|1", [1], ttlSeconds: 1, t0);            // se sube a 5 s mínimo
        Assert.NotNull(c.Get("a|1", t0.AddSeconds(4)));
        Assert.Null(c.Get("a|1", t0.AddSeconds(6)));
        c.Put("b|1", [2], ttlSeconds: 999999, t0);       // se baja a 1 h
        Assert.Null(c.Get("b|1", t0.AddHours(2)));
    }

    [Fact]
    public void NeverGrowsPastMax()
    {
        var c = new DnsCache(maxEntries: 2);
        var t = DateTime.UtcNow;
        c.Put("a", [1], 60, t); c.Put("b", [2], 60, t); c.Put("c", [3], 60, t);
        Assert.True(c.Count <= 2);
        Assert.NotNull(c.Get("c", t));
    }
}

public class AdBlockStatsTests
{
    [Fact]
    public void CountsTopAndRecent_WithProcess()
    {
        var s = new AdBlockStats();
        s.Record("a.com", blocked: false);
        s.Record("ads.com", blocked: true, process: "chrome");
        s.Record("ads.com", blocked: true, process: "chrome");
        s.Record("track.com", blocked: true);
        Assert.Equal(4, s.Queries);
        Assert.Equal(3, s.Blocked);
        Assert.Equal("ads.com", s.TopBlocked(1).Single().Domain);
        Assert.Equal(2, s.TopBlocked(1).Single().Count);
        Assert.Equal("track.com", s.Recent(5).First().Domain);   // el más reciente primero
        Assert.Equal(2, s.Recent(5).Count);                      // sin repetidos
        Assert.Equal("chrome", s.TopProcesses(1).Single().Name);
    }

    [Fact]
    public void NewDay_ResetsCounters()
    {
        var s = new AdBlockStats();
        var today = new DateOnly(2026, 12, 13);
        s.Record("ads.com", true, null, today);
        s.Record("ads.com", true, null, today.AddDays(1));
        Assert.Equal(1, s.Blocked);
    }
}

public class RegionPickerMedianTests
{
    [Fact]
    public void OneSpike_DoesNotPushToFartherRegion()
    {
        var a = new Velkor.Core.Network.RegionMeasurement("NA-East", System.Net.IPAddress.Loopback, [43, 44, 210, 43, 45, 44]);
        var b = new Velkor.Core.Network.RegionMeasurement("NA-Central", System.Net.IPAddress.Loopback, [52, 52, 53, 52, 51, 52]);
        Assert.Equal("NA-East", Velkor.Core.Network.RegionPicker.Closest([a, b])!.Name);
    }
}
