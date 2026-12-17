namespace Core.Domain;

// Relógio monotônico fornecido pelo consumidor. Só reprodução sem interrupção
// devolve o orçamento de reconexões. Tempo em pausa ou em buffer não conta.
public sealed class PlaybackWatchdog
{
    long? _opening, _buffering, _playing;
    bool _started, _paused;

    public void Start(long now) { Reset(); _opening = now; }
    public void Reset()
    {
        _opening = _buffering = _playing = null;
        _started = _paused = false;
    }

    public void Pause()
    {
        _opening = _playing = null;
        _started = false;
        _paused = true;
    }

    public void Playing(long now)
    {
        _opening = null;
        if (_paused && _buffering is not null) _buffering = now;
        _paused = false;
        _started = true;
        if (_buffering is null) _playing ??= now;
    }

    public void Buffering(bool active, long now)
    {
        if (active)
        {
            _buffering ??= now;
            _playing = null;
        }
        else
        {
            _buffering = null;
            if (_started) _playing ??= now;
        }
    }

    public bool Stable(long now) => _playing is long since && now - since >= 30000;

    public bool Expired(long now, bool paused, bool retrying)
        => !paused && !retrying &&
            ((_opening is long opening && now - opening >= 30000) ||
             (_buffering is long buffering && now - buffering >= 45000));
}
