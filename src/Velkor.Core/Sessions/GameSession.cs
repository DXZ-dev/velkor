namespace Velkor.Core.Sessions;

/// <summary>Una partida del historial. AvgPingMs null = no se pudo medir.</summary>
public sealed record GameSession(string GameId, DateTimeOffset Start, DateTimeOffset End, int? AvgPingMs, int Spikes, double LossPercent, string Connection);

public interface ISessionStore
{
    void Add(GameSession session);
    IReadOnlyList<GameSession> Recent(int count);
}
