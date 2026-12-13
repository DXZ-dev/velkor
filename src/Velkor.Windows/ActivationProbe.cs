using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Velkor.Core.Games;
using Velkor.Core.GameMode;
using Velkor.Core.Hardware;
using Velkor.Core.Network;
using Velkor.Windows.Changes;

namespace Velkor.Windows;

/// <summary>El diagnóstico rápido (~20 s) de la ventana Activar Modo Juego.</summary>
public sealed class ActivationProbe(HardwareInfo hw, PcProfile profile, IPinger pinger, IGameServerLocator locator) : IActivationProbe
{
    public async Task<ProbeResult> ProbeAsync(ProbeKind kind, GameEntry? game, int? pid, CancellationToken ct) => kind switch
    {
        ProbeKind.Pc => new ProbeResult(StepState.Done, DescribePc()),
        ProbeKind.Connection => await ConnectionAsync(ct),
        ProbeKind.Dns => await DnsAsync(ct),
        ProbeKind.Server => await ServerAsync(game, pid, ct),
        _ => new ProbeResult(StepState.Skipped, ""),
    };

    /// <summary>10 consultas a tu DNS y a la conocida más rápida; solo informa (nunca se cambia con el juego abierto).</summary>
    private static async Task<ProbeResult> DnsAsync(CancellationToken ct)
    {
        var current = Dns.DnsService.Current();
        if (current.Primary == "—") return new ProbeResult(StepState.Skipped, "Sin conexión a la red");
        var candidates = Velkor.Core.Dns.DnsProviders.Known.Where(k => k.Primary != current.Primary).Take(2).Prepend(current).ToList();
        var measured = await Task.WhenAll(candidates.Select(async p =>
            new Velkor.Core.Dns.DnsMeasurement(p, await Dns.DnsService.MeasureAsync(p.Primary, 10, ct))));
        var ranking = Velkor.Core.Dns.DnsBenchmark.Rank(measured);
        var cur = ranking.First(r => r.Provider == current);
        var best = ranking[0];
        if (cur.MedianMs is null) return new ProbeResult(StepState.Problem, $"Tu DNS ({current.Primary}) no responde bien");
        if (best.Provider != current && best.MedianMs is { } b && cur.MedianMs - b >= 5)
            return new ProbeResult(StepState.Problem, $"{current.Name}: {cur.MedianMs} ms · {best.Provider.Name} responde en {b} ms (cámbiala en DNS)");
        return new ProbeResult(StepState.Done, $"{current.Name}: {cur.MedianMs} ms · ya es de las más rápidas");
    }

    private string DescribePc()
    {
        string p = profile switch { PcProfile.Basico => "PC básica", PcProfile.Potente => "PC potente", _ => "PC equilibrada" };
        string gpu = hw.DedicatedGpu ? hw.Gpu : "gráficos integrados";
        return $"{p} · {ShortCpu(hw.Cpu)} · {Math.Round(hw.RamGb)} GB RAM · {gpu}";
    }

    public static string ShortCpu(string cpu) =>
        cpu.Replace("(R)", "").Replace("(TM)", "").Replace("CPU", "").Replace("Processor", "")
           .Split('@')[0].Replace("  ", " ").Trim();

    private async Task<ProbeResult> ConnectionAsync(CancellationToken ct)
    {
        var (kind, gateway) = ActiveConnection();
        if (gateway is null) return new ProbeResult(StepState.Problem, "Sin conexión a la red");
        var pings = new List<int?>();
        for (int i = 0; i < 5; i++) { pings.Add(await pinger.PingAsync(gateway, ct)); await Task.Delay(200, ct); }
        var ok = pings.Where(p => p.HasValue).Select(p => p!.Value).ToList();
        int lossPct = 100 * (pings.Count - ok.Count) / pings.Count;
        if (ok.Count == 0) return new ProbeResult(StepState.Done, $"{kind} · el router no responde al ping");
        string loss = lossPct == 0 ? "sin pérdida" : $"{lossPct} % de pérdida";
        return new ProbeResult(lossPct > 0 ? StepState.Problem : StepState.Done, $"{kind} · {ok.Max()} ms al router · {loss}");
    }

    private async Task<ProbeResult> ServerAsync(GameEntry? game, int? pid, CancellationToken ct)
    {
        if (game is null || pid is null) return new ProbeResult(StepState.Skipped, "Se revisa cuando abras el juego");
        IPAddress? ip = null;
        for (int i = 0; i < 10 && ip is null; i++) { ip = locator.FindServer(pid.Value); if (ip is null) await Task.Delay(500, ct); }
        if (ip is null) return new ProbeResult(StepState.Skipped, $"{game.Name}: aún no se conecta a una partida");
        int? ms = await pinger.PingAsync(ip, ct);
        return ms is null
            ? new ProbeResult(StepState.Done, $"{game.Name}: el servidor no responde al ping")
            : new ProbeResult(StepState.Done, $"{game.Name}: {ms} ms al servidor");
    }

    public static (string Kind, IPAddress? Gateway) ActiveConnection()
    {
        var nic = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .Select(n => (n, gw: n.GetIPProperties().GatewayAddresses.Select(g => g.Address)
                .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(IPAddress.Any))))
            .FirstOrDefault(x => x.gw is not null);
        if (nic.n is null) return ("Sin conexión", null);
        string kind = nic.n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? "Wi-Fi" : "Ethernet";
        return (kind, nic.gw);
    }
}
