using System.Net;
using System.Text.Json;
using Velkor.Core.AdBlock;
using Velkor.Core.Dns;
using Velkor.Core.Journal;
using Velkor.Windows.Dns;

namespace Velkor.Windows.Changes;

/// <summary>
/// Ethernet y Wi-Fi preguntan primero a Velkor (127.0.0.1 y ::1). La DNS de subida queda de secundaria: si Velkor se
/// cierra de golpe, Windows la usa y no te quedas sin internet. Al deshacer vuelve lo de antes en cada adaptador.
/// </summary>
public sealed class AdBlockDnsChange(string fallback) : IChange
{
    private sealed record Before(string Id, string Name, string Static, string? Static6);

    public string Kind => "adblock";
    public string Params => fallback;
    public string Group => "Bloqueador";
    public string Description => "DNS de Ethernet y Wi-Fi: el bloqueador de Velkor";

    public ChangeState Capture()
    {
        var list = DnsService.ActiveAdapters()
            .Select(a => new Before(a.Id, a.Name, DnsService.StaticServers(a.Id), DnsService.StaticServers(a.Id, v6: true))).ToList();
        if (list.Count == 0) throw new ChangeNotSupportedException("No hay una conexión de red activa");
        return new ChangeState(JsonSerializer.Serialize(list));
    }

    public void Apply()
    {
        // Respaldo = el router (nunca 1.1.1.1/8.8.8.8: Chrome, Edge y Windows las pasan a DNS cifrada y se saltan el bloqueador).
        bool v4Fallback = AdBlockFallback.Pick([fallback]) is not null;
        foreach (var a in DnsService.ActiveAdapters())
        {
            DnsChange.Set("ipv4", a.Name, v4Fallback ? ["127.0.0.1", fallback] : ["127.0.0.1"]);
            // Sin esto el router podría dar su DNS por IPv6 y saltarse el bloqueador.
            DnsChange.TryV6(() => DnsChange.Set("ipv6", a.Name, ["::1"]));
        }
        DnsChange.Flush();
    }

    public void Revert(ChangeState before)
    {
        foreach (var b in JsonSerializer.Deserialize<List<Before>>(before.Json) ?? [])
        {
            DnsChange.Restore("ipv4", b.Name, b.Static);
            DnsChange.TryV6(() => DnsChange.Restore("ipv6", b.Name, b.Static6 ?? ""));
        }
        DnsChange.Flush();
    }
}
