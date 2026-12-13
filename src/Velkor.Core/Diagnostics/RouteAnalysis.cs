using System.Net;
using System.Text.RegularExpressions;

namespace Velkor.Core.Diagnostics;

/// <summary>Un salto del camino: dirección (null si no contesta) y los pings de los 30 s.</summary>
public sealed record HopStats(int Ttl, IPAddress? Address, IReadOnlyList<int?> Samples)
{
    public int? MedianMs => Sorted is { Count: > 0 } s ? s[s.Count / 2] : null;
    public int LossPct => Samples.Count == 0 ? 0 : 100 * Samples.Count(x => x is null) / Samples.Count;
    public int? JitterMs => Sorted is { Count: > 2 } s ? s[(int)(s.Count * 0.95) - (s.Count >= 20 ? 0 : 1)] - s[s.Count / 2] : null;
    public bool Answered => Samples.Any(x => x is not null);
    private List<int>? Sorted => Samples.Where(x => x is not null).Select(x => x!.Value).Order().ToList();
}

public sealed record WifiInfo(int SignalPercent, int Channel)
{
    public bool Is24GHz => Channel is > 0 and <= 14;

    /// <summary>Lee la salida de “netsh wlan show interfaces” (en cualquier idioma: busca el % y el canal).</summary>
    public static WifiInfo? ParseNetsh(string text)
    {
        var sig = Regex.Match(text, @":\s*(\d{1,3})\s*%");
        var ch = Regex.Match(text, @"^\s*(Channel|Canal|Kanal|Canale)\s*:\s*(\d+)", RegexOptions.Multiline | RegexOptions.IgnoreCase);
        return sig.Success ? new WifiInfo(int.Parse(sig.Groups[1].Value), ch.Success ? int.Parse(ch.Groups[2].Value) : 0) : null;
    }
}

public sealed record RouteSegment(string Name, int? MedianMs, int LossPct, bool Problem, string Detail);

/// <param name="Automatic">true = Velkor lo puede aplicar con un clic; false = lo tiene que hacer el usuario.</param>
public sealed record Fix(string Id, string Title, string Detail, bool Automatic);

public sealed record RouteReport(IReadOnlyList<RouteSegment> Segments, IReadOnlyList<Fix> Fixes, string Verdict, string Technical);

/// <summary>
/// Lee el camino hasta el servidor como lo haría un técnico: una pérdida en un salto intermedio solo cuenta si
/// sigue hasta el final (muchos routers ignoran los pings a propósito).
/// </summary>
public static class RouteAnalyzer
{
    public const int LossLimitPct = 2;

    public static RouteReport Analyze(IReadOnlyList<HopStats> hops, string connection, WifiInfo? wifi)
    {
        bool isWifi = connection == "Wi-Fi";
        var router = hops.FirstOrDefault();
        var server = hops.Count > 1 ? hops[^1] : null;
        var middle = hops.Skip(1).Take(Math.Max(0, hops.Count - 2)).ToList();
        int provEnd = Math.Min(middle.Count, Math.Max(1, middle.Count / 2));
        var provider = middle.Take(provEnd).ToList();
        var internet = middle.Skip(provEnd).ToList();
        int serverLoss = server is { Answered: true } ? server.LossPct : 0;

        // Router
        bool routerSlow = router?.MedianMs is { } rm && rm > (isWifi ? 10 : 5);
        bool routerJitter = router?.JitterMs is { } rj && rj > (isWifi ? 25 : 10);
        bool routerLoss = router is { Answered: true } && router.LossPct >= LossLimitPct;
        bool routerProblem = routerSlow || routerJitter || routerLoss;

        // Proveedor: salto grande de latencia en sus equipos, o pérdida que sigue hasta el servidor
        int? provMed = provider.Select(h => h.MedianMs).LastOrDefault(m => m is not null);
        bool provJump = provMed is { } pm && router?.MedianMs is { } r0 && pm - r0 > 40;
        bool provLoss = provider.Any(h => h.Answered && h.LossPct >= LossLimitPct) && serverLoss >= LossLimitPct && !routerLoss;
        bool provProblem = provJump || provLoss;

        int? netMed = internet.Select(h => h.MedianMs).LastOrDefault(m => m is not null);
        bool netLoss = internet.Any(h => h.Answered && h.LossPct >= LossLimitPct) && serverLoss >= LossLimitPct && !routerLoss && !provLoss;

        var segs = new List<RouteSegment>
        {
            new("Tu PC → router", router?.MedianMs, router?.LossPct ?? 0, routerProblem,
                isWifi ? WifiDetail(wifi) : "Por cable"),
        };
        if (provider.Count > 0)
            segs.Add(new("Proveedor", provMed, provider.Max(h => h.Answered ? h.LossPct : 0), provProblem,
                provProblem ? "La demora empieza en tu compañía de internet" : "La red de tu compañía de internet"));
        if (internet.Count > 0)
            segs.Add(new("Internet", netMed, 0, netLoss, netLoss ? "Pérdida entre tu proveedor y el servidor" : "Camino hasta el servidor"));
        if (server is not null)
            segs.Add(new("Servidor", server.MedianMs, serverLoss, false,
                server.Answered ? (serverLoss >= LossLimitPct ? $"{serverLoss} % de pérdida al llegar" : "Llega bien") : "El servidor no responde al ping (es normal en algunos juegos)"));

        var fixes = new List<Fix>();
        if (routerProblem && isWifi)
        {
            fixes.Add(new("cable", "Conecta la PC con cable", "Es lo que más quita los picos: el Wi-Fi comparte el aire con todos los aparatos de la casa", false));
            if (wifi is { Is24GHz: true })
                fixes.Add(new("5ghz", "Usa la red de 5 GHz", "Estás en 2,4 GHz (canal " + wifi.Channel + "), que va más lento y tiene más interferencias", false));
            if (wifi is { SignalPercent: < 60 })
                fixes.Add(new("closer", "Acércate al router", $"La señal está al {wifi.SignalPercent} %", false));
            fixes.Add(new("wifiscan", "Pausar la búsqueda de redes Wi-Fi mientras juegas", "Windows deja de buscar otras redes cada minuto", true));
            fixes.Add(new("nicpower", "Quitar el ahorro de energía de la tarjeta", "La tarjeta no se duerme a mitad de partida", true));
        }
        else if (routerProblem)
        {
            fixes.Add(new("downloads", "Frenar descargas mientras juegas", "Algo de tu casa está usando la conexión a la vez", true));
            fixes.Add(new("nicpower", "Quitar el ahorro de energía de la tarjeta", "La tarjeta no se duerme a mitad de partida", true));
            fixes.Add(new("router-restart", "Reinicia el router", "Apágalo 30 segundos; si pasa seguido, puede estar viejo o saturado", false));
        }
        if (provProblem)
            fixes.Add(new("isp", "Avisa a tu compañía de internet", "El problema está en su red: diles la hora y que la demora empieza en sus equipos (detalles técnicos abajo)", false));
        if (netLoss)
            fixes.Add(new("route", "Prueba otra región del juego", "El camino hasta este servidor pierde paquetes; otra región puede ir por otro camino", false));

        string verdict = routerProblem ? (isWifi ? "El problema está en tu Wi-Fi" : "El problema está entre tu PC y el router")
            : provProblem ? "El problema está en tu compañía de internet"
            : netLoss ? "El problema está en el camino hasta el servidor"
            : "Tu conexión está bien";
        string tech = string.Join("\n", hops.Select(h =>
            $"{h.Ttl,2}  {h.Address?.ToString() ?? "*",-16} {(h.MedianMs is { } m ? m + " ms" : "—"),7}  pérdida {h.LossPct} %" +
            (h.JitterMs is { } j ? $"  variación {j} ms" : "")));
        return new RouteReport(segs, fixes, verdict, tech);
    }

    private static string WifiDetail(WifiInfo? w) => w is null ? "Wi-Fi"
        : $"Wi-Fi {(w.Is24GHz ? "2,4 GHz" : "5 GHz")} · señal {w.SignalPercent} %";
}
