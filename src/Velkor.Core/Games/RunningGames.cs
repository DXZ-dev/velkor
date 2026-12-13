namespace Velkor.Core.Games;

/// <summary>Lleva la cuenta de los juegos abiertos. El Modo Juego se quita al cerrar el último.</summary>
public sealed class RunningGames
{
    private readonly Dictionary<int, GameEntry> _running = new();
    private readonly object _gate = new();

    public event Action<GameEntry, int>? FirstGameStarted;
    public event Action? LastGameExited;

    public (GameEntry Game, int Pid)? Current
    {
        get { lock (_gate) return _running.Count == 0 ? null : (_running.Last().Value, _running.Last().Key); }
    }

    public bool IsRunning(int pid)
    {
        lock (_gate) return _running.ContainsKey(pid);
    }

    public void OnStarted(int pid, GameEntry game)
    {
        bool first;
        lock (_gate)
        {
            if (!_running.TryAdd(pid, game)) return;
            first = _running.Count == 1;
        }
        if (first) FirstGameStarted?.Invoke(game, pid);
    }

    public void OnExited(int pid)
    {
        bool last;
        lock (_gate)
        {
            if (!_running.Remove(pid)) return;
            last = _running.Count == 0;
        }
        if (last) LastGameExited?.Invoke();
    }
}
