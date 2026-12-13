using System.Text.Json;
using Velkor.Core.Dns;
using Velkor.Core.Journal;
using Velkor.Windows.Dns;

namespace Velkor.Windows.Changes;

/// <summary>
/// Pone la DNS elegida en Ethernet y Wi-Fi (IPv4 y, si la DNS la tiene, IPv6) con netsh. Al deshacer vuelve a lo
/// de antes en cada adaptador: la del router (DHCP) o las que el usuario tenía fijas.
/// </summary>
public sealed class DnsChange(string primary, string? secondary, string name) : IChange
{
    private sealed record Before(string Id, string Name, string Static, string? Static6 = null);

    public string Kind => "dns";
    public string Params => $"{primary}|{secondary}|{name}";
    public string Group => "DNS";
    public string Description => $"DNS {name} ({primary})";

    private DnsProvider? Known => DnsProviders.KnownByAddress(primary);

    public ChangeState Capture()
    {
        var list = DnsService.ActiveAdapters()
            .Select(a => new Before(a.Id, a.Name, DnsService.StaticServers(a.Id), DnsService.StaticServers(a.Id, v6: true))).ToList();
        if (list.Count == 0) throw new ChangeNotSupportedException("No hay una conexión de red activa");
        return new ChangeState(JsonSerializer.Serialize(list));
    }

    public void Apply()
    {
        foreach (var a in DnsService.ActiveAdapters())
        {
            Set("ipv4", a.Name, [primary, .. secondary is null ? Array.Empty<string>() : [secondary]]);
            if (Known is { V6Primary: { } p6 } k)
                TryV6(() => Set("ipv6", a.Name, [p6, .. k.V6Secondary is null ? Array.Empty<string>() : [k.V6Secondary]]));
        }
        Flush();
    }

    public void Revert(ChangeState before)
    {
        var list = JsonSerializer.Deserialize<List<Before>>(before.Json) ?? [];
        foreach (var b in list)
        {
            Restore("ipv4", b.Name, b.Static);
            if (Known?.V6Primary is not null) TryV6(() => Restore("ipv6", b.Name, b.Static6 ?? ""));
        }
        Flush();
    }

    public static DnsChange? FromParams(string p)
    {
        var x = p.Split('|');
        return x.Length == 3 ? new DnsChange(x[0], x[1].Length == 0 ? null : x[1], x[2]) : null;
    }

    internal static void Restore(string family, string adapter, string saved)
    {
        var servers = saved.Split([',', ' '], StringSplitOptions.RemoveEmptyEntries);
        if (servers.Length == 0) Netsh("interface", family, "set", "dnsservers", $"name={adapter}", "source=dhcp");
        else Set(family, adapter, servers);
    }

    internal static void Set(string family, string adapter, string[] servers)
    {
        Netsh("interface", family, "set", "dnsservers", $"name={adapter}", "static", servers[0], "primary", "validate=no");
        for (int i = 1; i < servers.Length; i++)
            Netsh("interface", family, "add", "dnsservers", $"name={adapter}", servers[i], $"index={i + 1}", "validate=no");
    }

    /// <summary>IPv6 puede estar apagado en el adaptador (o quitado en Windows modificados): no es un error.</summary>
    internal static void TryV6(Action a)
    {
        try { a(); } catch (InvalidOperationException) { }
    }

    internal static void Netsh(params string[] args)
    {
        var r = CommandRunner.Run(Path.Combine(Environment.SystemDirectory, "netsh.exe"), args);
        if (r.ExitCode != 0) throw new InvalidOperationException($"netsh: {r.Output.Trim()}");
    }

    internal static void Flush() =>
        CommandRunner.Run(Path.Combine(Environment.SystemDirectory, "ipconfig.exe"), ["/flushdns"]);
}
