using Velkor.Core.Games;
using Velkor.Core.Network;

namespace Velkor.Core.Sessions;

/// <summary>Guarda cada partida: duración, ping medio, picos y pérdida. Cada muestra cuenta una sola vez.</summary>
public sealed class SessionRecorder(ISessionStore store, TimeProvider time)
{
    private GameEntry? _game;
    private string _connection = "";
    private DateTimeOffset _start;
    private long _sum;
    private int _ok, _total, _spikes;

    public bool Recording => _game is not null;

    public void Start(GameEntry game, string connection)
    {
        _game = game; _connection = connection; _start = time.GetUtcNow();
        _sum = 0; _ok = 0; _total = 0; _spikes = 0;
    }

    public void Observe(PingSample sample, int? medianMs)
    {
        if (_game is null) return;
        _total++;
        if (sample.Ms is not { } ms) return;
        _ok++; _sum += ms;
        if (PingWindow.IsSpike(ms, medianMs, _ok)) _spikes++;
    }

    public GameSession? Stop()
    {
        if (_game is null) return null;
        var s = new GameSession(_game.Id, _start, time.GetUtcNow(),
            _ok == 0 ? null : (int)Math.Round((double)_sum / _ok),
            _spikes,
            _total == 0 ? 0 : Math.Round(100.0 * (_total - _ok) / _total, 1),
            _connection);
        _game = null;
        store.Add(s);
        return s;
    }
}
