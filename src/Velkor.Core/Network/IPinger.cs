using System.Net;

namespace Velkor.Core.Network;

public interface IPinger
{
    /// <summary>Latencia en ms, o null si no responde.</summary>
    Task<int?> PingAsync(IPAddress ip, CancellationToken ct);
}

public interface IGameServerLocator
{
    /// <summary>IP del servidor con el que habla el proceso del juego, o null si no se encuentra.</summary>
    IPAddress? FindServer(int processId);
}
