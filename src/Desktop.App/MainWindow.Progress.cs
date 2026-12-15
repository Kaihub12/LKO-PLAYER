using System.Windows;
using System.Windows.Threading;
using Core.Domain;
using Infrastructure;

namespace Desktop.App;

public partial class MainWindow
{
    readonly DispatcherTimer _progressTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    VideoSession? _session;
    string? _progressKey;
    PlaybackProgress? _storedProgress;
    long _lastSave;

    void BeginVideo(Uri source, ChannelRow row)
    {
        if (!VodPolicy.IsVideo(source, row.Kind)) return;
        _progressKey = row.Key;
        _lastSave = Environment.TickCount64;
        // Uma linha exibida pode ser anterior ao último salvamento.
        try { _storedProgress = _store.LoadProgress(row.Key); }
        catch (Exception) { Status.Text = "Não foi possível consultar a posição salva."; }
        _session = new VideoSession(_storedProgress);
    }

    void OnVideoState(PlaybackState state)
    {
        if (_session is null) return;
        switch (state)
        {
            case PlaybackState.Playing:
                _progressTimer.Start();
                SampleVideo();
                break;
            case PlaybackState.Paused:
                SampleVideo();
                SaveVideo();
                break;
            case PlaybackState.Reconnecting:
            case PlaybackState.Error:
                _progressTimer.Stop();
                SaveVideo();
                _session.Reconnect();
                break;
        }
    }

    void SampleVideo()
    {
        if (_session is null || !_progressTimer.IsEnabled) return;
        var player = _engine.Player;
        var duration = player.Length;
        var position = player.Time;
        if (!player.IsSeekable || duration <= 0 || position < 0 || position > duration) return;
        var target = _session.Observe(position, duration, true);
        if (target.HasValue) player.Time = target.Value;
        Timeline.DataContext = new PlaybackProgress(position, duration);
        Timeline.Visibility = _full ? Visibility.Collapsed : Visibility.Visible;
        if (Environment.TickCount64 - _lastSave >= 10000) SaveVideo();
    }

    void SaveVideo(bool finished = false)
    {
        _lastSave = Environment.TickCount64;
        if (_progressKey is null || _session is null) return;
        var mark = finished ? null : _session.Checkpoint;
        if (mark == _storedProgress) return;
        try
        {
            _store.SaveProgress(_progressKey, mark);
            _storedProgress = mark;
        }
        catch (Exception) { Status.Text = "Não foi possível salvar o progresso do vídeo."; }
    }

    void FinishVideo(bool finished = false)
    {
        if (!finished) SampleVideo();
        _progressTimer.Stop();
        SaveVideo(finished);
        _session = null;
        _progressKey = null;
        _storedProgress = null;
        Timeline.DataContext = null;
        Timeline.Visibility = Visibility.Collapsed;
    }

    void OnRestart(object sender, RoutedEventArgs e)
    {
        if (_session is null || !_engine.Player.IsSeekable) return;
        _session.SeekRequested(0);
        _engine.Player.Time = 0;
        Status.Text = "Voltando ao início do vídeo…";
    }
}
