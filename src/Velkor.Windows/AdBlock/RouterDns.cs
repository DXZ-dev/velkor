using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Velkor.Core.Dns;

namespace Velkor.Windows.AdBlock;

/// <summary>
/// La puerta de enlace (el router) casi siempre responde DNS. Es el respaldo ideal del bloqueador: IP privada, así que ni
/// Chrome ni Windows la convierten en DNS cifrada. Solo se usa si de verdad responde.
/// </summary>
public static class RouterDns
{
    public static async Task<string?> FindAsync(CancellationToken ct)
    {
        var gateways = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().GatewayAddresses).Select(g => g.Address)
            .Where(a => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(IPAddress.Any)).Distinct();
        foreach (var gw in gateways)
        {
            try
            {
                using var u = new UdpClient(AddressFamily.InterNetwork);
                using var t = CancellationTokenSource.CreateLinkedTokenSource(ct);
                t.CancelAfter(TimeSpan.FromSeconds(1.5));
                var q = DnsPacket.BuildQuery(0x5652, "example.com");
                await u.SendAsync(q, new IPEndPoint(gw, 53), t.Token);
                var r = await u.ReceiveAsync(t.Token);
                if (r.Buffer.Length >= 12 && r.Buffer[0] == q[0] && r.Buffer[1] == q[1]) return gw.ToString();
            }
            catch (Exception e) when (e is SocketException or OperationCanceledException && !ct.IsCancellationRequested) { }
        }
        return null;
    }
}
