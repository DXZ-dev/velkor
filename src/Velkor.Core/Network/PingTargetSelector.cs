using System.Net;
using Velkor.Core.Games;

namespace Velkor.Core.Network;

public sealed record PingTarget(IPAddress Address, string Label);
public sealed record RegionTarget(string Name, IPAddress Address);
public sealed record RegionMeasurement(string Name, IPAddress Address, IReadOnlyList<int?> Samples);

/// <summary>
/// Elige a dónde medir el ping: el servidor real de la partida; si no responde al ping (muchos juegos,
/// p. ej. Fortnite en AWS, lo bloquean), la región oficial más cercana del juego; si no hay, Internet.
/// Nunca se inventa un número: el rótulo dice siempre qué se está midiendo.
/// </summary>
public sealed class PingTargetSelector(IPAddress internet)
{
    /// <summary>Fallos seguidos para dar un servidor por “no responde al ping”.</summary>
    public const int SilentAfter = 5;

    private readonly Dictionary<IPAddress, int> _misses = [];
    private readonly HashSet<IPAddress> _silent = [];

    public bool IsServerSilent(IPAddress server) => _silent.Contains(server);

    /// <summary>Resultado de un ping al destino actual.</summary>
    public void Report(IPAddress target, int? ms)
    {
        if (ms is not null) { _misses[target] = 0; return; }
        int n = _misses.GetValueOrDefault(target) + 1;
        _misses[target] = n;
        if (n >= SilentAfter) _silent.Add(target);
    }

    public PingTarget Choose(GameEntry? game, IPAddress? server, RegionTarget? region)
    {
        if (game is null) return new(internet, "Internet");
        if (server is not null && !IsServerSilent(server))
            return new(server, $"{game.Name} · servidor de la partida");
        if (region is not null)
            return new(region.Address, $"{game.Name} · región {region.Name}");
        return server is not null
            ? new(internet, $"Internet (el servidor de {game.Name} no responde al ping)")
            : new(internet, "Internet");
    }
}

public static class RegionPicker
{
    /// <summary>La región con menor ping mediano entre las que respondieron (un pico suelto no cuenta); null si ninguna.</summary>
    public static RegionMeasurement? Closest(IEnumerable<RegionMeasurement> measured) =>
        measured
            .Select(m => (m, ok: m.Samples.Where(x => x is not null).Select(x => x!.Value).Order().ToList()))
            .Where(t => t.ok.Count > 0)
            .OrderBy(t => t.ok[t.ok.Count / 2])
            .Select(t => t.m)
            .FirstOrDefault();
}
