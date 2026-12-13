using System.Text;

namespace Velkor.Core.Dns;

public enum DnsKind { Known, Nearby, Current }

/// <param name="Operator">Quién la opera (para las cercanas), tal como lo publica public-dns.info.</param>
public sealed record DnsProvider(string Name, string Primary, string? Secondary, DnsKind Kind, string? Operator = null,
    string? V6Primary = null, string? V6Secondary = null);

public static class DnsProviders
{
    /// <summary>DNS públicas conocidas. Son las únicas que el modo automático elige por su cuenta.</summary>
    public static readonly IReadOnlyList<DnsProvider> Known =
    [
        new("Cloudflare", "1.1.1.1", "1.0.0.1", DnsKind.Known, null, "2606:4700:4700::1111", "2606:4700:4700::1001"),
        new("Google", "8.8.8.8", "8.8.4.4", DnsKind.Known, null, "2001:4860:4860::8888", "2001:4860:4860::8844"),
        new("Quad9", "9.9.9.9", "149.112.112.112", DnsKind.Known, null, "2620:fe::fe", "2620:fe::9"),
        new("OpenDNS", "208.67.222.222", "208.67.220.220", DnsKind.Known, null, "2620:119:35::35", "2620:119:53::53"),
        new("AdGuard", "94.140.14.14", "94.140.15.15", DnsKind.Known, null, "2a10:50c0::ad1:ff", "2a10:50c0::ad2:ff"),
    ];

    public static DnsProvider? KnownByAddress(string ip) =>
        Known.FirstOrDefault(p => p.Primary == ip || p.Secondary == ip);
}

/// <summary>Paquete DNS mínimo (consulta tipo A) para medir cuánto tarda cada servidor.</summary>
public static class DnsPacket
{
    private static readonly string[] Domains = ["google.com", "cloudflare.com", "microsoft.com", "wikipedia.org", "amazon.com"];

    public static byte[] BuildQuery(ushort id, string name)
    {
        var b = new List<byte> { (byte)(id >> 8), (byte)id, 0x01, 0x00, 0, 1, 0, 0, 0, 0, 0, 0 };
        foreach (var label in name.Split('.', StringSplitOptions.RemoveEmptyEntries))
        {
            var bytes = Encoding.ASCII.GetBytes(label);
            b.Add((byte)bytes.Length);
            b.AddRange(bytes);
        }
        b.AddRange([0, 0, 1, 0, 1]); // fin, tipo A, clase IN
        return b.ToArray();
    }

    /// <summary>Respuesta válida: mismo id, es respuesta, y no es un error del servidor (NXDOMAIN sí vale).</summary>
    public static bool IsResponseTo(ReadOnlySpan<byte> resp, ushort id)
    {
        if (resp.Length < 12) return false;
        if (resp[0] != (byte)(id >> 8) || resp[1] != (byte)id) return false;
        if ((resp[2] & 0x80) == 0) return false;
        int rcode = resp[3] & 0x0F;
        return rcode is 0 or 3;
    }

    /// <summary>Un nombre que nadie ha pedido antes: obliga al servidor a resolverlo de verdad (sin caché).</summary>
    public static string RandomName(Random r)
    {
        const string chars = "abcdefghijklmnopqrstuvwxyz0123456789";
        var label = new string(Enumerable.Range(0, 10).Select(_ => chars[r.Next(chars.Length)]).ToArray());
        return $"velkor-{label}.{Domains[r.Next(Domains.Length)]}";
    }
}

public sealed record DnsMeasurement(DnsProvider Provider, IReadOnlyList<int?> Samples);

/// <param name="Reliable">Respondió al menos el 75 % de las consultas.</param>
public sealed record DnsResult(DnsProvider Provider, int? MedianMs, double SuccessRate, bool Reliable);

public static class DnsBenchmark
{
    public static IReadOnlyList<DnsResult> Rank(IEnumerable<DnsMeasurement> measurements) =>
        measurements.Select(m =>
            {
                var ok = m.Samples.Where(s => s is not null).Select(s => s!.Value).Order().ToList();
                double rate = m.Samples.Count == 0 ? 0 : (double)ok.Count / m.Samples.Count;
                int? median = ok.Count == 0 ? null
                    : ok.Count % 2 == 1 ? ok[ok.Count / 2]
                    : (int)Math.Round((ok[ok.Count / 2 - 1] + ok[ok.Count / 2]) / 2.0);
                return new DnsResult(m.Provider, median, rate, rate >= 0.75);
            })
            .OrderBy(r => r.Reliable ? 0 : r.MedianMs is null ? 2 : 1)
            .ThenBy(r => r.MedianMs ?? int.MaxValue)
            .ToList();
}

/// <summary>
/// Modo automático: cambia solo si la misma DNS conocida gana a la actual por ≥ 5 ms en 3 pruebas
/// seguidas, y nunca con un juego abierto.
/// </summary>
public sealed class DnsAutoPolicy
{
    public const int MinGainMs = 5;
    public const int WinsNeeded = 3;

    private string? _candidate;
    private int _streak;

    public DnsProvider? Evaluate(string currentName, IReadOnlyList<DnsResult> ranking, bool gameOpen)
    {
        if (gameOpen) return null;
        var current = ranking.FirstOrDefault(r => r.Provider.Name == currentName);
        var best = ranking.FirstOrDefault(r => r.Provider.Kind == DnsKind.Known && r.Reliable && r.MedianMs is not null);
        bool wins = best is not null && best.Provider.Name != currentName
                    && (current?.MedianMs is not { } cur || !current.Reliable || cur - best.MedianMs!.Value >= MinGainMs);
        if (!wins) { _candidate = null; _streak = 0; return null; }
        if (_candidate != best!.Provider.Name) { _candidate = best.Provider.Name; _streak = 0; }
        if (++_streak < WinsNeeded) return null;
        _candidate = null; _streak = 0;
        return best.Provider;
    }
}

public sealed record PublicDnsEntry(string Ip, string Name, string Org, double Reliability, bool Dnssec, string Error);

/// <summary>DNS cercanas (public-dns.info, por país de la región de Windows), solo las fiables y con operador conocido.</summary>
public static class NearbyDns
{
    public static IReadOnlyList<DnsProvider> Pick(IEnumerable<PublicDnsEntry> entries, int max) =>
        entries
            .Where(e => e.Ip.Contains('.') && !e.Ip.Contains(':'))
            .Where(e => e.Reliability >= 0.99 && e.Dnssec && e.Error.Length == 0 && e.Name.Length > 0)
            .Where(e => DnsProviders.KnownByAddress(e.Ip) is null && !IsKnownOrg(e.Org))
            .Take(max)
            .Select((e, i) => new DnsProvider($"Regional {i + 1}", e.Ip, null, DnsKind.Nearby, e.Org))
            .ToList();

    private static bool IsKnownOrg(string org) =>
        new[] { "Google", "Cloudflare", "Quad9", "OpenDNS", "Cisco", "AdGuard" }.Any(k => org.Contains(k, StringComparison.OrdinalIgnoreCase));
}
