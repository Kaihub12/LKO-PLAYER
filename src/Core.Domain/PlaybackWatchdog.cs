namespace Core.Domain;

// Relógio monotônico fornecido pelo consumidor. Pausa e espera de reconexão
// não contam como travamento, nem a reprodução normal sem mudança de posição.
public sealed class PlaybackWatchdog
{
    long? _opening, _buffering;
    public void Start(long now) { _opening=now; _buffering=null; }
    public void Reset() { _opening=_buffering=null; }
    public void Playing() { _opening=null; }
    public void Buffering(bool active,long now)
    {
        if (active) _buffering ??= now;
        else _buffering=null;
    }
    public bool Expired(long now,bool paused,bool retrying)
        => !paused && !retrying &&
            ((_opening is long opening && now-opening>=30000) ||
             (_buffering is long buffering && now-buffering>=45000));
}
