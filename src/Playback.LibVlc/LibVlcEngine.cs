using Core.Domain;
using LibVLCSharp.Shared;
namespace Playback.LibVlc;

// Criar e usar na thread da interface.
public sealed class LibVlcEngine : IPlaybackEngine
{
    readonly LibVLC _vlc;
    readonly SynchronizationContext _ui = SynchronizationContext.Current!;
    Uri? _source;
    int _generation, _attempts;
    DateTime _playingSince;
    public MediaPlayer Player { get; }
    public event Action<PlaybackState>? StateChanged;

    public LibVlcEngine()
    {
        LibVLCSharp.Shared.Core.Initialize();
        _vlc = new LibVLC("--network-caching=1500");
        Player = new MediaPlayer(_vlc) { EnableHardwareDecoding = true };
        Player.Opening += (_, _) => Post(PlaybackState.Opening);
        Player.Paused += (_, _) => Post(PlaybackState.Paused);
        Player.Playing += (_, _) => _ui.Post(_ => { _playingSince = DateTime.UtcNow; StateChanged?.Invoke(PlaybackState.Playing); }, null);
        Player.EncounteredError += (_, _) => Fail();
        Player.EndReached += (_, _) => Fail();
    }

    void Post(PlaybackState s) => _ui.Post(_ => StateChanged?.Invoke(s), null);

    // Até 3 tentativas (1, 2, 4 s); trocar de canal cancela as antigas.
    void Fail()
    {
        var generation = _generation;
        _ui.Post(async _ =>
        {
            if (generation != _generation) return;
            if (_playingSince != default && DateTime.UtcNow - _playingSince > TimeSpan.FromSeconds(30)) _attempts = 0;
            _playingSince = default;
            if (_attempts >= 3) { StateChanged?.Invoke(PlaybackState.Error); return; }
            StateChanged?.Invoke(PlaybackState.Reconnecting);
            await Task.Delay(TimeSpan.FromSeconds(1 << _attempts++));
            if (generation == _generation) Start();
        }, null);
    }

    public void Open(Uri source) { _generation++; _attempts = 0; _source = source; Start(); }
    void Start() { using var media = new Media(_vlc, _source!); Player.Play(media); }
    public void TogglePause() => Player.Pause();
    public void Stop() { _generation++; Player.Stop(); StateChanged?.Invoke(PlaybackState.Idle); }
    public int Volume { get => Player.Volume; set => Player.Volume = Math.Clamp(value, 0, 100); }
    public bool Mute { get => Player.Mute; set => Player.Mute = value; }
    public void Dispose() { _generation++; Player.Dispose(); _vlc.Dispose(); }
}
