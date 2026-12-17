namespace Core.Domain;

// A interface pode receber o progresso de buffer antes do estado de abertura do VLC.
public sealed class PlaybackBufferIndicator
{
    bool _buffering, _playingBufferVisible;

    public PlaybackState TransportState { get; private set; }
    public PlaybackState VisibleState => (_buffering && TransportState == PlaybackState.Opening) || _playingBufferVisible
        ? PlaybackState.Buffering : TransportState;
    public bool DelayPending => TransportState == PlaybackState.Playing && _buffering && !_playingBufferVisible;

    public void StateChanged(PlaybackState state)
    {
        // Se o buffer da abertura já estava visível, não piscar ao chegar Playing.
        _playingBufferVisible = state == PlaybackState.Playing && _buffering && VisibleState == PlaybackState.Buffering;
        TransportState = state;
        if (state is PlaybackState.Idle or PlaybackState.Ended or PlaybackState.Error or PlaybackState.Reconnecting)
            ResetBuffering();
    }

    public void BufferingChanged(bool active)
    {
        _buffering = active;
        if (!active) _playingBufferVisible = false;
    }

    public void DelayElapsed()
    {
        if (DelayPending) _playingBufferVisible = true;
    }

    public void ResetBuffering() => _buffering = _playingBufferVisible = false;
}
