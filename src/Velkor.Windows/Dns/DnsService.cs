using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.Win32;
using Velkor.Core.Dns;

namespace Velkor.Windows.Dns;

/// <summary>Adaptador de red activo (Ethernet o Wi-Fi con puerta de enlace).</summary>
public sealed record ActiveAdapter(string Id, string Name, string Kind, IReadOnlyList<string> DnsServers, long SpeedBps, string Description);

public static class DnsService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    public static IReadOnlyList<ActiveAdapter> ActiveAdapters() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up
                        && n.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211 or NetworkInterfaceType.GigabitEthernet)
            .Select(n => (n, p: n.GetIPProperties()))
            .Where(x => x.p.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)))
            .Select(x => new ActiveAdapter(x.n.Id, x.n.Name,
                x.n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? "Wi-Fi" : "Ethernet",
                x.p.DnsAddresses.Where(a => a.AddressFamily == AddressFamily.InterNetwork).Select(a => a.ToString()).ToList(),
                x.n.Speed, x.n.Description))
            .ToList();

    /// <summary>La DNS que usa ahora la conexión principal.</summary>
    public static DnsProvider Current()
    {
        var a = ActiveAdapters().FirstOrDefault();
        string ip = a?.DnsServers.FirstOrDefault() ?? "—";
        return DnsProviders.KnownByAddress(ip) is { } k
            ? k with { Kind = DnsKind.Current }
            : new DnsProvider("Tu proveedor", ip, a?.DnsServers.Skip(1).FirstOrDefault(), DnsKind.Current);
    }

    /// <summary>n consultas reales (nombres aleatorios, sin caché). null = no respondió en 1,5 s.</summary>
    public static async Task<IReadOnlyList<int?>> MeasureAsync(string server, int n, CancellationToken ct)
    {
        var results = new List<int?>(n);
        if (!IPAddress.TryParse(server, out var ip)) return [.. Enumerable.Repeat<int?>(null, n)];
        using var udp = new UdpClient(ip.AddressFamily);
        var random = Random.Shared;
        for (int i = 0; i < n; i++)
        {
            ct.ThrowIfCancellationRequested();
            ushort id = (ushort)random.Next(1, 65535);
            var q = DnsPacket.BuildQuery(id, DnsPacket.RandomName(random));
            var sw = Stopwatch.StartNew();
            try
            {
                await udp.SendAsync(q, new IPEndPoint(ip, 53), ct);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(1500);
                int? ms = null;
                while (ms is null)
                {
                    var r = await udp.ReceiveAsync(timeout.Token);
                    if (DnsPacket.IsResponseTo(r.Buffer, id)) ms = (int)sw.ElapsedMilliseconds;
                }
                results.Add(ms);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { results.Add(null); }
            catch (SocketException) { results.Add(null); }
        }
        return results;
    }

    /// <summary>DNS cercanas del país de la región de Windows. No se envía la IP del usuario: solo se pide la lista pública.</summary>
    public static async Task<IReadOnlyList<DnsProvider>> NearbyAsync(int max, CancellationToken ct)
    {
        string cc = System.Globalization.RegionInfo.CurrentRegion.TwoLetterISORegionName.ToLowerInvariant();
        try
        {
            await using var s = await Http.GetStreamAsync($"https://public-dns.info/nameserver/{cc}.json", ct);
            using var doc = await JsonDocument.ParseAsync(s, cancellationToken: ct);
            var entries = doc.RootElement.EnumerateArray().Select(e => new PublicDnsEntry(
                Str(e, "ip"), Str(e, "name"), Str(e, "as_org"),
                e.TryGetProperty("reliability", out var r) && r.ValueKind == JsonValueKind.Number ? r.GetDouble() : 0,
                e.TryGetProperty("dnssec", out var d) && d.ValueKind == JsonValueKind.True,
                Str(e, "error")));
            return NearbyDns.Pick(entries, max);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or TaskCanceledException) { return []; }
    }

    private static string Str(JsonElement e, string p) =>
        e.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    /// <summary>DNS fija en el registro del adaptador ("" = la da el router por DHCP).</summary>
    public static string StaticServers(string adapterId, bool v6 = false)
    {
        string svc = v6 ? "Tcpip6" : "Tcpip";
        using var k = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{svc}\Parameters\Interfaces\{adapterId}");
        return (k?.GetValue("NameServer") as string ?? "").Trim();
    }
}
