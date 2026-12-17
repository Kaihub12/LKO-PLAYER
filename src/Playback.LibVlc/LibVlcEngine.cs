using Core.Domain;
using LibVLCSharp.Shared;
namespace Playback.LibVlc;

// Criar e usar na thread da interface.
public sealed class LibVlcEngine : IPlaybackEngine
{
    readonly LibVLC _vlc;
    readonly SynchronizationContext _ui = SynchronizationContext.Current
        ?? throw new InvalidOperationException("O player requer uma thread com dispatcher.");
    Uri? _source;
    bool _isVideo;
    int _generation;
    volatile int _nativeGeneration;
    bool _nativeActive;
    Task? _stopping;
    bool _stopFailed;
    int _attempts;
    bool _retrying;
    volatile bool _disposed;
    PlaybackOptions _options = new();
    bool _everPlayed, _softwareFallback;
    int _buffering;
    readonly PlaybackWatchdog _watchdog = new();
    CancellationTokenSource? _retryCancellation;
    bool _paused;
    public bool CanRetry => !_disposed && _source is not null && !_retrying;
    public bool UsingSoftwareFallback => _softwareFallback;
    public string RequestedMode => $"Buffer: {_options.NetworkBufferMs} ms · " +
        (_options.SoftwareDecoding || _softwareFallback ? "Software solicitado" : "Aceleração automática solicitada");
    public MediaPlayer Player { get; }
    public int MediaGeneration => _generation;
    public bool CanControl => _nativeActive && !_disposed && !_retrying && _source is not null;
    public bool CanSelectTracks => CanControl && Player.State is VLCState.Playing or VLCState.Paused;
    public event Action<PlaybackState>? StateChanged;
    public event Action<bool>? BufferingChanged;

    public LibVlcEngine()
    {
        LibVLCSharp.Shared.Core.Initialize();
        _vlc = new LibVLC("--network-caching=1500", "--quiet", "--no-video-title-show");
        try { Player = new MediaPlayer(_vlc); }
        catch { _vlc.Dispose(); throw; }
        Player.Opening += (_, _) => Post(PlaybackState.Opening);
        Player.Buffering += (_, e) =>
        {
            int generation = _nativeGeneration;
            if (generation == 0) return;
            int active = e.Cache < 100 ? 1 : 0;
            if (Interlocked.Exchange(ref _buffering,active) != active)
            {
                _ui.Post(_ =>
                {
                    if (generation != _generation || !CanControl) return;
                    _watchdog.Buffering(active == 1, Environment.TickCount64);
                    BufferingChanged?.Invoke(active == 1);
                }, null);
            }
        };
        Player.Paused += (_, _) => Post(PlaybackState.Paused);
        Player.Playing += (_, _) => Post(PlaybackState.Playing);
        Player.EncounteredError += (_, _) => Post(PlaybackState.Error);
        Player.EndReached += (_, _) => Post(PlaybackState.Ended);
    }

    // Os callbacks nativos só enfileiram eventos. A interface descarta os da mídia anterior.
    void Post(PlaybackState state)
    {
        var generation = _nativeGeneration;
        if (generation == 0) return;
        _ui.Post(_ =>
        {
            if (generation != _generation || !CanControl) return;
            if (state == PlaybackState.Error || (state == PlaybackState.Ended && !_isVideo))
            {
                Retry(generation);
                return;
            }
            if (state == PlaybackState.Playing) { _everPlayed = true; _paused=false; _watchdog.Playing(Environment.TickCount64); }
            if (state == PlaybackState.Paused) { _paused=true; _watchdog.Pause(); }
            if (state == PlaybackState.Ended) { _source = null; _watchdog.Reset(); }
            StateChanged?.Invoke(state);
        }, null);
    }

    // Uma única reconexão pendente por tentativa, com esperas de 1, 2 e 4 segundos.
    async void Retry(int generation)
    {
        if (_disposed || _retrying || _source is null || generation != _generation) return;
        if (_watchdog.Stable(Environment.TickCount64)) _attempts = 0;
        _watchdog.Reset();
        _paused=false;
        BeginStop();
        if (_attempts >= 3)
        {
            _source = null;
            StateChanged?.Invoke(PlaybackState.Error);
            return;
        }
        if (_options.CanTrySoftware(_everPlayed, _softwareFallback, _attempts))
            _softwareFallback = true;
        _retrying = true;
        var delay = TimeSpan.FromSeconds(1 << _attempts++);
        using var cancellation = new CancellationTokenSource();
        _retryCancellation = cancellation;
        try
        {
            // Registrar a espera antes de notificar consumidores, que podem parar/trocar a mídia.
            StateChanged?.Invoke(PlaybackState.Reconnecting);
            await Task.Delay(delay,cancellation.Token);
            if (!cancellation.IsCancellationRequested && generation == _generation && _source is { } source) Start(source);
        }
        catch (OperationCanceledException) { }
        catch (Exception)
        {
            if (generation == _generation && !_disposed) { _retrying=false; _source=null; StateChanged?.Invoke(PlaybackState.Error); }
        }
        finally { if (ReferenceEquals(_retryCancellation,cancellation)) _retryCancellation=null; }
    }

    public void Open(Uri source) => Open(source, new PlaybackOptions());

    public void Open(Uri source, PlaybackOptions options) => Open(source, options, MediaKind.Unknown);

    public void Open(Uri source, PlaybackOptions options, MediaKind kind)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        CancelRetry();
        _options = options.Normalized();
        _isVideo = VodPolicy.IsVideo(source, kind);
        _attempts = 0;
        _everPlayed = _softwareFallback = false;
        Start(source);
    }

    // Stop do VLC 3 aguarda as threads nativas, inclusive em falhas de rede.
    // Só há uma parada em voo. Enquanto ela drena, nenhum controle acessa a mídia.
    void BeginStop()
    {
        if (!_nativeActive) return;
        _nativeActive = false;
        _nativeGeneration = 0;
        _stopping = Task.Run(() =>
        {
            bool failed = false;
            try { Player.Stop(); }
            catch (Exception) { failed = true; }
            if (_disposed) return;
            _ui.Post(_ =>
            {
                _stopping = null;
                _stopFailed = failed;
                StartPending();
            }, null);
        });
    }

    void Start(Uri source)
    {
        ++_generation;
        BeginStop();
        _source = source;
        _paused = _retrying = false;
        StartPending();
    }

    void StartPending()
    {
        // Novas seleções durante a parada substituem a anterior sem abrir intermediárias.
        if (_disposed || _stopping is not null || _retrying || _source is not { } source) return;
        if (_stopFailed)
        {
            _source = null;
            StateChanged?.Invoke(PlaybackState.Error);
            return;
        }
        Interlocked.Exchange(ref _buffering, 0);
        _watchdog.Start(Environment.TickCount64);
        _nativeGeneration = _generation;
        _nativeActive = true;
        try
        {
            Player.NetworkCaching = (uint)_options.NetworkBufferMs;
            Player.EnableHardwareDecoding = !_options.SoftwareDecoding && !_softwareFallback;
            using var media = new Media(_vlc, source);
            // Quedas breves de HTTP são retomadas pelo próprio VLC antes do ciclo de reconexão.
            media.AddOption(":http-reconnect");
            if (!Player.Play(media)) Post(PlaybackState.Error);
        }
        catch (Exception) { Post(PlaybackState.Error); }
    }

    public IReadOnlyList<PlaybackTrack> GetTracks(PlaybackTrackKind kind)
    {
        if (!CanSelectTracks) return [];
        var descriptions = kind == PlaybackTrackKind.Audio ? Player.AudioTrackDescription : Player.SpuDescription;
        var selected = kind == PlaybackTrackKind.Audio ? Player.AudioTrack : Player.Spu;
        return PlaybackTracks.Options(descriptions.Select(d => (d.Id, (string?)d.Name)), selected, kind);
    }

    public bool SelectTrack(PlaybackTrackKind kind, int id, int generation)
    {
        if (generation != _generation || !CanSelectTracks || !GetTracks(kind).Any(t => t.Id == id))
            return false;
        return kind == PlaybackTrackKind.Audio ? Player.SetAudioTrack(id) : Player.SetSpu(id);
    }

    public void CheckHealth()
    {
        if (!CanControl) return;
        long now = Environment.TickCount64;
        if (_isVideo)
        {
            long? position = null;
            if (!_paused && Player.IsSeekable)
            {
                long length = Player.Length, time = Player.Time;
                if (time >= 0 && time < length) position = time;
            }
            _watchdog.ObserveVodPosition(position, now);
        }
        if (_watchdog.Stable(now)) _attempts = 0;
        if (_watchdog.Expired(now, _paused, _retrying)) Retry(_generation);
    }
    void CancelRetry()
    {
        _retryCancellation?.Cancel();
        _retryCancellation=null;
        _retrying=false;
        _watchdog.Reset();
    }
    public void TogglePause() { if (CanControl) Player.Pause(); }
    public void Seek(long target)
    {
        if (!CanControl || !Player.IsSeekable) return;
        if (_isVideo) _watchdog.SeekRequested();
        Player.Time = target;
    }
    public void Stop()
    {
        if (_disposed) return;
        CancelRetry();
        _source = null;
        _generation++;
        BeginStop();
        StateChanged?.Invoke(PlaybackState.Idle);
    }
    public int Volume { get => CanControl ? Player.Volume : 0; set { if (CanControl) Player.Volume = Math.Clamp(value, 0, 100); } }
    public bool Mute { get => CanControl && Player.Mute; set { if (CanControl) Player.Mute = value; } }
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        CancelRetry();
        _source = null;
        _generation++;
        // Não liberar o handle enquanto Stop ainda o utiliza. A tarefa não usa o dispatcher.
        BeginStop();
        _stopping?.GetAwaiter().GetResult();
        Player.Dispose();
        _vlc.Dispose();
    }
}
