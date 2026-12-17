namespace Core.Domain;

// Relógio monotônico fornecido pelo consumidor. Só reprodução sem interrupção
// devolve o orçamento de reconexões. Tempo em pausa ou em buffer não conta.
public sealed class PlaybackWatchdog
{
    const long StallMs = 45000;
    long? _opening, _buffering, _playing;
    long? _vodPosition, _vodChanged;
    bool _started, _paused;

    public void Start(long now) { Reset(); _opening = now; }
    public void Reset()
    {
        _opening = _buffering = _playing = null;
        _started = _paused = false;
        ClearPosition();
    }

    public void Pause()
    {
        _opening = _playing = null;
        _started = false;
        _paused = true;
        ClearPosition();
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
            ClearPosition();
        }
        else
        {
            _buffering = null;
            if (_started) _playing ??= now;
        }
    }

    void ClearPosition() => _vodPosition = _vodChanged = null;

    public void SeekRequested()
    {
        ClearPosition();
        if (_started) _playing = null;
    }

    // Somente VOD com relógio consultável: alguns decodificadores travam sem
    // notificar erro ou buffering. Pausa, seeks e metadados inválidos zeram a janela.
    public void ObserveVodPosition(long? position, long now)
    {
        if (!_started || _paused || _buffering is not null || position is not >= 0)
        {
            ClearPosition();
            return;
        }
        if (position != _vodPosition)
        {
            _vodPosition = position;
            _vodChanged = now;
            _playing ??= now;
        }
        else _playing = null; // Não devolver tentativas com o relógio parado.
    }

    public bool Stable(long now) => _playing is long since && now - since >= 30000;

    public bool Expired(long now, bool paused, bool retrying)
        => !paused && !retrying &&
            ((_opening is long opening && now - opening >= 30000) ||
             (_buffering is long buffering && now - buffering >= StallMs) ||
             (_vodChanged is long changed && now - changed >= StallMs));
}
