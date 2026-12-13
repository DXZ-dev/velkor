using System.Buffers.Binary;
using System.Text;

namespace Velkor.Core.AdBlock;

public sealed record ParsedList(HashSet<string> Blocked, HashSet<string> Allowed);

/// <summary>Lee listas de bloqueo: formato hosts (0.0.0.0 dominio) y reglas de dominio de AdGuard/uBlock (||dominio^, @@||dominio^).</summary>
public static class BlockListParser
{
    private static readonly HashSet<string> Ignore = ["localhost", "localhost.localdomain", "local", "broadcasthost", "ip6-localhost", "ip6-loopback", "0.0.0.0"];

    public static ParsedList Parse(string text)
    {
        var blocked = new HashSet<string>(StringComparer.Ordinal);
        var allowed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var raw in text.AsSpan().EnumerateLines())
        {
            var line = raw.Trim();
            if (line.IsEmpty || line[0] is '#' or '!' or '[') continue;
            int hash = line.IndexOf('#');
            if (hash > 0) line = line[..hash].TrimEnd();

            if (line.StartsWith("@@||") && line.EndsWith("^")) { Add(allowed, line[4..^1]); continue; }
            if (line.StartsWith("||"))
            {
                // Solo reglas de dominio completas: con modificadores ($…), rutas o comodines no son reglas de DNS simples.
                if (line.EndsWith("^")) Add(blocked, line[2..^1]);
                continue;
            }

            int space = line.IndexOfAny(' ', '\t');
            if (space > 0)
            {
                var ip = line[..space];
                if (ip is "0.0.0.0" or "127.0.0.1" or "::" or "::1") Add(blocked, line[(space + 1)..].Trim());
                continue;
            }
            Add(blocked, line); // un dominio solo por línea
        }
        return new ParsedList(blocked, allowed);
    }

    private static void Add(HashSet<string> set, ReadOnlySpan<char> d)
    {
        var s = Normalize(d.ToString());
        if (s is not null && !Ignore.Contains(s)) set.Add(s);
    }

    /// <summary>Minúsculas, sin punto final; null si no parece un dominio (comodines, rutas, IPs sueltas…).</summary>
    public static string? Normalize(string d)
    {
        d = d.Trim().TrimEnd('.').ToLowerInvariant();
        if (d.Length is 0 or > 253 || !d.Contains('.')) return null;
        foreach (char c in d)
            if (!(char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_')) return null;
        return d;
    }
}

public enum AdDecision { Allow, Block, Canary }

/// <summary>Decide si un nombre se bloquea: el dominio o cualquiera de sus padres en la lista. Permitir siempre gana.</summary>
public sealed class DomainFilter
{
    /// <summary>Firefox pregunta por este nombre: si la respuesta es NXDOMAIN, apaga su DNS propia y usa la de Windows.</summary>
    public const string FirefoxCanary = "use-application-dns.net";

    private readonly HashSet<string> _blocked;
    private readonly HashSet<string> _listAllowed;
    private readonly HashSet<string> _alwaysAllowed;
    private readonly HashSet<string> _userBlocked;

    /// <summary>Orden: permitidos tuyos y juegos → bloqueados tuyos → permitidos de las listas → bloqueados de las listas.</summary>
    public DomainFilter(IEnumerable<string> blocked, IEnumerable<string> listAllowed, IEnumerable<string> userAllowed,
        IEnumerable<string>? userBlocked = null)
    {
        _blocked = new HashSet<string>(blocked, StringComparer.Ordinal);
        _listAllowed = new HashSet<string>(listAllowed, StringComparer.Ordinal);
        _alwaysAllowed = new HashSet<string>(userAllowed.Concat(GameSafeList.Domains), StringComparer.Ordinal);
        _userBlocked = new HashSet<string>(userBlocked ?? [], StringComparer.Ordinal);
    }

    public int Count => _blocked.Count + _userBlocked.Count;

    public AdDecision Decide(string name)
    {
        name = name.TrimEnd('.').ToLowerInvariant();
        if (name == FirefoxCanary) return AdDecision.Canary;
        if (Matches(_alwaysAllowed, name)) return AdDecision.Allow;
        if (Matches(_userBlocked, name)) return AdDecision.Block;
        if (Matches(_listAllowed, name)) return AdDecision.Allow;
        return Matches(_blocked, name) ? AdDecision.Block : AdDecision.Allow;
    }

    private static bool Matches(HashSet<string> set, string name)
    {
        for (string? n = name; n is not null; n = Parent(n))
            if (set.Contains(n)) return true;
        return false;
    }

    private static string? Parent(string n)
    {
        int dot = n.IndexOf('.');
        return dot < 0 || dot == n.Length - 1 ? null : n[(dot + 1)..];
    }
}

/// <summary>Juegos, launchers, anticheat, chat y actualizaciones de Windows: nunca se bloquean, aunque una lista los tenga.</summary>
public static class GameSafeList
{
    public static readonly string[] Domains =
    [
        // Epic / Fortnite / Unreal
        "epicgames.com", "epicgames.dev", "epicgames.net", "fortnite.com", "unrealengine.com", "on.epicgames.com",
        // Activision / Call of Duty / Warzone / Battle.net
        "activision.com", "callofduty.com", "demonware.net", "battle.net", "blizzard.com", "blizzard.net", "battlenet.com.cn",
        // Anticheat
        "easyanticheat.net", "easyanticheat.com", "battleye.com", "riotgames.com", "riotcdn.net", "faceit.com", "vanguard.riotgames.com",
        // Otras tiendas y juegos
        "steampowered.com", "steamcommunity.com", "steamcontent.com", "steamstatic.com", "steamserver.net", "valvesoftware.com",
        "ea.com", "origin.com", "eaassets-a.akamaihd.net", "ubisoft.com", "ubi.com", "ubisoftconnect.com", "gog.com", "gogalaxy.com",
        "rockstargames.com", "minecraft.net", "mojang.com", "roblox.com", "rbxcdn.com", "xboxlive.com", "xbox.com", "playstation.net",
        "nintendo.net",
        // Chat de voz
        "discord.com", "discord.gg", "discordapp.com", "discordapp.net", "discord.media",
        // Windows
        "windowsupdate.com", "update.microsoft.com", "delivery.mp.microsoft.com", "msftconnecttest.com", "msftncsi.com",
    ];
}

public sealed record DnsQuestion(ushort Id, string Name, ushort Type, ushort Class, int End);

/// <summary>Lo justo del formato DNS para leer una pregunta y contestar sin pasar por Internet.</summary>
public static class DnsWire
{
    public const ushort TypeA = 1, TypeAAAA = 28;
    public const int ServFail = 2, NxDomain = 3;

    public static bool TryParseQuery(ReadOnlySpan<byte> m, out DnsQuestion q)
    {
        q = null!;
        if (m.Length < 17 || (m[2] & 0x80) != 0) return false;          // corto o es una respuesta
        if (BinaryPrimitives.ReadUInt16BigEndian(m[4..]) != 1) return false; // una sola pregunta
        int i = 12;
        var sb = new StringBuilder();
        while (true)
        {
            if (i >= m.Length) return false;
            int len = m[i++];
            if (len == 0) break;
            if (len > 63 || i + len > m.Length) return false;
            if (sb.Length > 0) sb.Append('.');
            sb.Append(Encoding.ASCII.GetString(m.Slice(i, len)));
            i += len;
        }
        if (i + 4 > m.Length) return false;
        q = new DnsQuestion(BinaryPrimitives.ReadUInt16BigEndian(m), sb.ToString().ToLowerInvariant(),
            BinaryPrimitives.ReadUInt16BigEndian(m[i..]), BinaryPrimitives.ReadUInt16BigEndian(m[(i + 2)..]), i + 4);
        return true;
    }

    /// <summary>Bloqueado: A → 0.0.0.0, AAAA → ::, el resto sin respuestas (los navegadores lo abandonan al instante).</summary>
    public static byte[] Blocked(ReadOnlySpan<byte> query, DnsQuestion q)
    {
        byte[] answer = q.Type switch
        {
            TypeA => Record(TypeA, new byte[4]),
            TypeAAAA => Record(TypeAAAA, new byte[16]),
            _ => [],
        };
        var r = Header(query, q, rcode: 0, answers: answer.Length > 0 ? 1 : 0, answer.Length);
        answer.CopyTo(r, q.End);
        return r;
    }

    public static byte[] Error(ReadOnlySpan<byte> query, DnsQuestion q, int rcode) => Header(query, q, rcode, 0, 0);

    private static byte[] Record(ushort type, byte[] data)
    {
        var r = new byte[12 + data.Length];
        r[0] = 0xC0; r[1] = 0x0C;                                    // el nombre de la pregunta
        BinaryPrimitives.WriteUInt16BigEndian(r.AsSpan(2), type);
        BinaryPrimitives.WriteUInt16BigEndian(r.AsSpan(4), 1);       // IN
        BinaryPrimitives.WriteUInt32BigEndian(r.AsSpan(6), 60);      // 1 minuto: si lo permites, se nota enseguida
        BinaryPrimitives.WriteUInt16BigEndian(r.AsSpan(10), (ushort)data.Length);
        data.CopyTo(r, 12);
        return r;
    }

    private static byte[] Header(ReadOnlySpan<byte> query, DnsQuestion q, int rcode, int answers, int extra)
    {
        var r = new byte[q.End + extra];
        query[..q.End].CopyTo(r);
        r[2] = (byte)(0x80 | (query[2] & 0x01));   // respuesta, conserva "recursión deseada"
        r[3] = (byte)(0x80 | rcode);               // recursión disponible + código
        BinaryPrimitives.WriteUInt16BigEndian(r.AsSpan(6), (ushort)answers);
        BinaryPrimitives.WriteUInt16BigEndian(r.AsSpan(8), 0);
        BinaryPrimitives.WriteUInt16BigEndian(r.AsSpan(10), 0);
        return r;
    }

    /// <summary>El TTL más bajo de las respuestas, para la caché. null si no hay respuestas o el mensaje no se entiende.</summary>
    public static uint? MinTtl(ReadOnlySpan<byte> m)
    {
        if (m.Length < 12) return null;
        int qd = BinaryPrimitives.ReadUInt16BigEndian(m[4..]), an = BinaryPrimitives.ReadUInt16BigEndian(m[6..]);
        if (an == 0) return null;
        int i = 12;
        for (int k = 0; k < qd; k++) { if (!SkipName(m, ref i) || (i += 4) > m.Length) return null; }
        uint? min = null;
        for (int k = 0; k < an; k++)
        {
            if (!SkipName(m, ref i) || i + 10 > m.Length) return null;
            uint ttl = BinaryPrimitives.ReadUInt32BigEndian(m[(i + 4)..]);
            int rdLen = BinaryPrimitives.ReadUInt16BigEndian(m[(i + 8)..]);
            i += 10 + rdLen;
            if (i > m.Length) return null;
            min = min is null ? ttl : Math.Min(min.Value, ttl);
        }
        return min;
    }

    private static bool SkipName(ReadOnlySpan<byte> m, ref int i)
    {
        while (i < m.Length)
        {
            int len = m[i];
            if ((len & 0xC0) == 0xC0) { i += 2; return i <= m.Length; }
            i++;
            if (len == 0) return true;
            i += len;
        }
        return false;
    }

    public static byte[] WithId(byte[] response, ushort id)
    {
        var r = (byte[])response.Clone();
        BinaryPrimitives.WriteUInt16BigEndian(r, id);
        return r;
    }
}

/// <summary>Caché de respuestas por TTL (entre 5 s y 1 h) con tamaño máximo.</summary>
public sealed class DnsCache(int maxEntries = 20000)
{
    private readonly Dictionary<string, (byte[] Data, DateTime Expires)> _items = new();
    private readonly object _gate = new();

    public int Count { get { lock (_gate) return _items.Count; } }

    public byte[]? Get(string key, DateTime nowUtc)
    {
        lock (_gate)
        {
            if (!_items.TryGetValue(key, out var e)) return null;
            if (e.Expires > nowUtc) return e.Data;
            _items.Remove(key);
            return null;
        }
    }

    public void Put(string key, byte[] data, uint ttlSeconds, DateTime nowUtc)
    {
        var ttl = Math.Clamp(ttlSeconds, 5u, 3600u);
        lock (_gate)
        {
            if (_items.Count >= maxEntries && !_items.ContainsKey(key))
            {
                foreach (var k in _items.Where(kv => kv.Value.Expires <= nowUtc).Select(kv => kv.Key).ToList()) _items.Remove(k);
                if (_items.Count >= maxEntries)
                    foreach (var k in _items.OrderBy(kv => kv.Value.Expires).Take(_items.Count - maxEntries + 1).Select(kv => kv.Key).ToList())
                        _items.Remove(k);
            }
            _items[key] = (data, nowUtc.AddSeconds(ttl));
        }
    }

    public void Clear() { lock (_gate) _items.Clear(); }
}

public sealed record DomainCount(string Domain, int Count);
public sealed record ProcessCount(string Name, int Count);
public sealed record RecentBlock(string Domain, DateTime When, string? Process);

/// <summary>Contadores de hoy: consultas, bloqueadas, dominios y programas que más piden anuncios, últimos bloqueados.</summary>
public sealed class AdBlockStats
{
    private readonly object _gate = new();
    private readonly Dictionary<string, int> _domains = new();
    private readonly Dictionary<string, int> _processes = new(StringComparer.OrdinalIgnoreCase);
    private readonly LinkedList<RecentBlock> _recent = new();
    private DateOnly _day = DateOnly.FromDateTime(DateTime.Now);

    public int Queries { get; private set; }
    public int Blocked { get; private set; }

    public void Record(string domain, bool blocked, string? process = null, DateOnly? today = null)
    {
        lock (_gate)
        {
            var d = today ?? DateOnly.FromDateTime(DateTime.Now);
            if (d != _day) { _day = d; Queries = 0; Blocked = 0; _domains.Clear(); _processes.Clear(); }
            Queries++;
            if (!blocked) return;
            Blocked++;
            _domains[domain] = _domains.GetValueOrDefault(domain) + 1;
            if (process is not null) _processes[process] = _processes.GetValueOrDefault(process) + 1;
            var existing = _recent.FirstOrDefault(r => r.Domain == domain);
            if (existing is not null) _recent.Remove(existing);
            _recent.AddFirst(new RecentBlock(domain, DateTime.Now, process ?? existing?.Process));
            while (_recent.Count > 100) _recent.RemoveLast();
        }
    }

    public IReadOnlyList<DomainCount> TopBlocked(int n)
    {
        lock (_gate) return _domains.OrderByDescending(kv => kv.Value).Take(n).Select(kv => new DomainCount(kv.Key, kv.Value)).ToList();
    }

    public IReadOnlyList<ProcessCount> TopProcesses(int n)
    {
        lock (_gate) return _processes.OrderByDescending(kv => kv.Value).Take(n).Select(kv => new ProcessCount(kv.Key, kv.Value)).ToList();
    }

    public IReadOnlyList<RecentBlock> Recent(int n)
    {
        lock (_gate) return _recent.Take(n).ToList();
    }

    /// <summary>Al permitir un dominio sale de la lista de recientes.</summary>
    public void Forget(string domain)
    {
        lock (_gate)
            foreach (var r in _recent.Where(r => r.Domain == domain || r.Domain.EndsWith("." + domain, StringComparison.Ordinal)).ToList())
                _recent.Remove(r);
    }
}

/// <summary>
/// DNS de respaldo en los adaptadores mientras el bloqueador está encendido (por si Velkor se cierra de golpe). Solo la del
/// router (IP privada): Chrome, Edge y Windows "suben" una DNS pública conocida (1.1.1.1, 8.8.8.8…) a DNS cifrada y con eso
/// se saltarían el bloqueador.
/// </summary>
public static class AdBlockFallback
{
    public static string? Pick(IEnumerable<string> original) =>
        original.FirstOrDefault(s => System.Net.IPAddress.TryParse(s, out var ip) && IsPrivateV4(ip));

    private static bool IsPrivateV4(System.Net.IPAddress ip)
    {
        if (ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) return false;
        var b = ip.GetAddressBytes();
        return b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168);
    }
}

public sealed record BlockListSource(string Id, string Name, string Url, string Detail, bool DefaultOn);

/// <summary>Listas conocidas para elegir con un clic, más las que pegues tú (direcciones https).</summary>
public static class BlockListCatalog
{
    public static readonly BlockListSource[] Presets =
    [
        new("adguard-dns", "AdGuard DNS", "https://adguardteam.github.io/AdGuardSDNSFilter/Filters/filter.txt",
            "Anuncios y rastreo. Equilibrada: casi nunca rompe páginas.", true),
        new("hagezi-pro", "HaGeZi Pro", "https://raw.githubusercontent.com/hagezi/dns-blocklists/main/adblock/pro.txt",
            "Más completa: anuncios, rastreo, métricas y malware.", false),
        new("oisd-big", "OISD Big", "https://big.oisd.nl/",
            "Muy grande y bien mantenida, pensada para no romper nada.", false),
        new("stevenblack", "StevenBlack", "https://raw.githubusercontent.com/StevenBlack/hosts/master/hosts",
            "Clásica en formato hosts: anuncios y malware.", false),
        new("hagezi-tif", "HaGeZi Amenazas", "https://raw.githubusercontent.com/hagezi/dns-blocklists/main/adblock/tif.mini.txt",
            "Phishing, estafas y malware.", false),
    ];

    /// <summary>Las listas encendidas. <paramref name="chosen"/> null = nunca elegiste: las que vienen activadas.</summary>
    public static IReadOnlyList<BlockListSource> Enabled(IEnumerable<string>? chosen)
    {
        if (chosen is null) return Presets.Where(p => p.DefaultOn).ToList();
        var list = new List<BlockListSource>();
        foreach (var c in chosen.Distinct())
        {
            if (Presets.FirstOrDefault(p => p.Id == c) is { } p) list.Add(p);
            else if (IsValidUrl(c)) list.Add(new("url-" + StableId(c), c, c, "Lista tuya", false));
        }
        return list;
    }

    public static bool IsValidUrl(string s) =>
        Uri.TryCreate(s, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps && u.Host.Contains('.');

    private static string StableId(string s)
    {
        uint h = 2166136261;
        foreach (char ch in s) h = (h ^ ch) * 16777619;
        return h.ToString("x8");
    }
}
