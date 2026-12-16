using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Core.Domain;
using Infrastructure;
using Playback.LibVlc;

namespace Desktop.App;

public partial class MainWindow
{
    readonly DispatcherTimer _healthTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    WindowState _previousState;
    long? _playingId;
    bool _scrollToPlaying;
    PlaybackState _lastPlaybackState;
    ChannelRow? _previousChannel;

    // Não carregar DLLs, plugins e decodificadores ao navegar pela biblioteca.
    LibVlcEngine CreateEngine()
    {
        var engine = new LibVlcEngine();
        try
        {
            Video.MediaPlayer = engine.Player;
            engine.StateChanged += OnPlaybackState;
            engine.BufferingChanged += OnBufferingChanged;
            return engine;
        }
        catch
        {
            engine.Dispose();
            throw;
        }
    }

    void OnPreviousChannel(object sender, RoutedEventArgs e)
    {
        if (IsWatching && _previousChannel is { } previous) Play(previous);
    }

    void OnBufferingChanged(bool buffering)
    {
        if (!IsWatching) return;
        if (buffering) PlaybackStateLabel.Text = "CARREGANDO BUFFER";
        else if (PlaybackStateLabel.Text == "CARREGANDO BUFFER")
            PlaybackStateLabel.Text = _lastPlaybackState == PlaybackState.Playing ? (_playingRow?.Kind == MediaKind.Live ? "AO VIVO" : "REPRODUZINDO") : _lastPlaybackState == PlaybackState.Paused ? "PAUSADO" : "AGUARDANDO VÍDEO";
    }

    void OnPlaybackState(PlaybackState state)
    {
        if (!IsWatching) return;
        _lastPlaybackState = state;
        PlaybackStateLabel.Text = state switch
        {
            PlaybackState.Opening => "ABRINDO",
            PlaybackState.Buffering => "CARREGANDO BUFFER",
            PlaybackState.Reconnecting => "RECONECTANDO",
            PlaybackState.Paused => "PAUSADO",
            PlaybackState.Error => "FALHA NA REPRODUÇÃO",
            PlaybackState.Playing => _playingRow?.Kind == MediaKind.Live ? "AO VIVO" : "REPRODUZINDO",
            _ => ""
        };
        if (state != PlaybackState.Buffering) TrackMenu.IsEnabled = state is PlaybackState.Playing or PlaybackState.Paused;
        PlayingTitle.ToolTip = _engine.RequestedMode + " (configuração solicitada, não confirmação do decoder efetivo)";
        if (state == PlaybackState.Buffering) return;
        if (state is not (PlaybackState.Playing or PlaybackState.Paused) && TrackMenu.ContextMenu is { } menu) menu.IsOpen = false;
        if (state == PlaybackState.Ended)
        {
            var ended = _playingRow;
            var store = _store;
            FinishVideo(finished: true);
            ShowHome();
            if (ended?.Kind == MediaKind.Series) OfferNextAfterEnd(ended, store, _seq);
            return;
        }
        RetryPlayback.Visibility = state == PlaybackState.Error ? Visibility.Visible : Visibility.Collapsed;
        Pause.Content = state == PlaybackState.Paused ? "\uE768" : "\uE769";
        Status.Text = state switch
        {
            PlaybackState.Opening => "Abrindo…",
            PlaybackState.Paused => "Pausado",
            PlaybackState.Reconnecting => _engine.UsingSoftwareFallback
                ? "Reconectando com decodificação por software…"
                : "Conexão interrompida. Reconectando…",
            PlaybackState.Error => "Não foi possível reproduzir. Verifique o servidor, o acesso e o formato.",
            _ => ""
        };
        OnVideoState(state);
    }

    void OnPlay(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: ChannelRow row }) Play(row);
    }

    void OnListKey(object s, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && List.SelectedItem is ChannelRow row && Keyboard.FocusedElement is ListBoxItem)
        {
            e.Handled = true;
            Play(row);
        }
    }

    void OnWatchLast(object sender, RoutedEventArgs e)
    {
        if (_lastPlayed is { } row) Play(row);
    }

    void Play(ChannelRow row)
    {
        try
        {
            var source = new Uri(_store.Url(row.Id));
            var engine = _engine;
            if (row.Kind != MediaKind.Live) _previousChannel = null;
            else if (_playingRow is { Kind: MediaKind.Live } prior && prior.Id != row.Id)
                _previousChannel = prior;
            PreviousChannel.Visibility = _previousChannel is null ? Visibility.Collapsed : Visibility.Visible;
            bool fromHome = Home.Visibility == Visibility.Visible;
            bool refreshProgress = _session is not null;
            FinishVideo();
            ResetNextEpisode();
            BeginVideo(source, row);
            SetPlayerLayout(true);
            PlayingTitle.Text = row.Name;
            RetryPlayback.Visibility = Visibility.Collapsed;
            _lastPlaybackState = PlaybackState.Opening;
            PlaybackStateLabel.Text = "ABRINDO";
            TrackMenu.IsEnabled = false;
            if (TrackMenu.ContextMenu is { } menu) menu.IsOpen = false;
            engine.Open(source, _performance.Playback, row.Kind);
            PlayingTitle.ToolTip = _engine.RequestedMode + " (configuração solicitada)";
            _playingId = row.Id;
            _playingRow = row;
            StartPlaybackEpg(row);
            FindNextEpisode(row, _store, _episodeLookup);
            try { _store.RecordPlayed(row.Key); }
            catch (Exception) { Status.Text = "Não foi possível salvar o histórico."; }
            if (fromHome || refreshProgress || OnlyRecent.IsChecked == true)
            {
                _scrollToPlaying = true;
                Refresh();
            }
            else List.SelectedValue = row.Id;
            List.Focus();
        }
        catch (Exception)
        {
            if (IsWatching) ShowHome();
            Status.Text = "Falha ao abrir o canal. Tente atualizar a lista.";
        }
    }

    void SetPlayerLayout(bool watching)
    {
        if (watching) _healthTimer.Start(); else _healthTimer.Stop();
        if (!watching)
        {
            _playingId = null;
            _previousChannel = null;
            PreviousChannel.Visibility = Visibility.Collapsed;
            StopPlaybackEpg();
            ResetNextEpisode();
            _scrollToPlaying = false;
            TrackMenu.IsEnabled = false;
            if (TrackMenu.ContextMenu is { } menu) menu.IsOpen = false;
        }
        Rail.Visibility = PageTitle.Visibility = watching ? Visibility.Collapsed : Visibility.Visible;
        PlayerPane.Visibility = Back.Visibility = watching ? Visibility.Visible : Visibility.Collapsed;
        LibraryColumn.Width = watching ? new GridLength(306) : new GridLength(1, GridUnitType.Star);
        VideoColumn.Width = watching ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        Library.Margin = watching ? new Thickness(12, 16, 12, 10) : new Thickness(24, 18, 24, 18);
        SearchBox.Width = watching ? 236 : 300;
        Groups.Width = watching ? 260 : 222;
    }

    readonly DispatcherTimer _sleep = new();

    void OnSleep(object sender, SelectionChangedEventArgs e)
    {
        _sleep.Stop();
        if (((ComboBox)sender).SelectedItem is ComboBoxItem item &&
            int.TryParse(item.Tag as string, out var minutes) && minutes > 0)
        {
            _sleep.Interval = TimeSpan.FromMinutes(minutes);
            _sleep.Start();
        }
    }

    void OnRewind(object sender, RoutedEventArgs e) => Seek(-10000);
    void OnForward(object sender, RoutedEventArgs e) => Seek(10000);

    void Seek(int offset)
    {
        if (!_engine.CanControl) return;
        var player = _engine.Player;
        var length = player.Length;
        var current = player.Time;
        if (!player.IsSeekable || length <= 0 || current < 0)
        {
            Status.Text = "Este conteúdo não permite saltos neste momento.";
            return;
        }
        var target = PlaybackSeek.Relative(current, offset, length);
        _session?.SeekRequested(target);
        player.Time = target;
        Status.Text = $"Posição solicitada: {new PlaybackProgress(target, length).TimeLabel}";
    }

    void OnTracks(object sender, RoutedEventArgs e)
    {
        if (!_engine.CanSelectTracks) return;
        try
        {
            var generation = _engine.MediaGeneration;
            var menu = new ContextMenu { PlacementTarget = TrackMenu, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            foreach (var kind in new[] { PlaybackTrackKind.Audio, PlaybackTrackKind.Subtitle })
            {
                var section = new MenuItem { Header = kind == PlaybackTrackKind.Audio ? "Faixas de áudio" : "Legendas" };
                var options = _engine.GetTracks(kind);
                if (options.Count == 0)
                    section.Items.Add(new MenuItem { Header = "Nenhuma faixa disponível", IsEnabled = false });
                foreach (var track in options)
                {
                    var item = new MenuItem
                    {
                        // TextBlock impede que sublinhados dos nomes sejam atalhos de menu.
                        Header = new TextBlock { Text = track.Label }, IsCheckable = true, IsChecked = track.Selected
                    };
                    item.Click += (_, _) =>
                    {
                        try
                        {
                            Status.Text = _engine.SelectTrack(kind, track.Id, generation)
                                ? "Faixa selecionada." : "A faixa não está mais disponível.";
                        }
                        catch (Exception) { Status.Text = "Não foi possível alterar a faixa."; }
                    };
                    section.Items.Add(item);
                }
                menu.Items.Add(section);
            }
            TrackMenu.ContextMenu = menu;
            menu.IsOpen = true;
        }
        catch (Exception) { Status.Text = "Não foi possível consultar as faixas desta mídia."; }
    }

    void OnRetryPlayback(object sender,RoutedEventArgs e)
    {
        if (_playingRow is { } row && _lastPlaybackState == PlaybackState.Error && IsWatching) Play(row);
    }
    void OnPause(object sender, RoutedEventArgs e) => _engine.TogglePause();
    void OnStop(object sender, RoutedEventArgs e) => ShowHome();
    void OnMute(object sender, RoutedEventArgs e)
    {
        if (!_engine.CanControl) return;
        _engine.Mute = !_engine.Mute;
        Sound.Content = _engine.Mute ? "\uE74F" : "\uE767";
    }
    void OnQuieter(object sender, RoutedEventArgs e) => _engine.Volume -= 5;
    void OnLouder(object sender, RoutedEventArgs e) => _engine.Volume += 5;
    void OnFull(object sender, RoutedEventArgs e) => FullScreen(true);

    void FullScreen(bool on)
    {
        if (!IsWatching || on == _full) return;
        _full = on;
        Timeline.Visibility = !on && Timeline.DataContext is PlaybackProgress ? Visibility.Visible : Visibility.Collapsed;
        ControlsBar.Visibility = Library.Visibility = PlayerHeader.Visibility =
            on ? Visibility.Collapsed : Visibility.Visible;
        LibraryColumn.Width = new GridLength(on ? 0 : 306);
        if (on) _previousState = WindowState;
        WindowState = WindowState.Normal;
        WindowStyle = on ? WindowStyle.None : WindowStyle.SingleBorderWindow;
        WindowState = on ? WindowState.Maximized : _previousState;
    }

    void OnKey(object s, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (Editor.Visibility == Visibility.Visible)
        {
            if (key == Key.Escape && !_saving) { CloseEditor(); e.Handled = true; }
            else if (key == Key.Enter && Source.IsKeyboardFocused)
            {
                OnConfirmEdit(s, e);
                e.Handled = true;
            }
            return;
        }
        if (_saving) return;
        if (DetailsPage.Visibility == Visibility.Visible && key == Key.Escape)
        {
            OnDetailBack(s, e); e.Handled = true; return;
        }
        if (key == Key.K && Keyboard.Modifiers == ModifierKeys.Control)
        {
            FullScreen(false);
            if (DetailsPage.Visibility == Visibility.Visible) OnCinemaSearch(s, e);
            Query.Focus();
            Query.SelectAll();
        }
        else if (!IsWatching && Keyboard.Modifiers == ModifierKeys.Control && key is Key.D1 or Key.D2 or Key.D3 or Key.D4 or Key.D5)
        {
            if (key == Key.D1) ShowHome();
            else OnShortcut(key switch { Key.D2 => LiveNav, Key.D3 => MoviesNav, Key.D4 => SeriesNav, _ => FavoritesNav },e);
        }
        else if (!IsWatching) return;
        else if (key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Alt) FullScreen(!_full);
        else if (key == Key.Escape && _full) FullScreen(false);
        else if (Keyboard.FocusedElement is TextBox or ComboBox or ComboBoxItem or Slider) return;
        else if (key == Key.Space && Keyboard.FocusedElement is not (Button or CheckBox)) _engine.TogglePause();
        else if (key == Key.Back && _previousChannel is not null)
        {
            if (!e.IsRepeat) OnPreviousChannel(s, e);
        }
        else if (key == Key.F) FullScreen(!_full);
        else if (key == Key.M) OnMute(s, e);
        else if (key is Key.Up or Key.Down && Keyboard.FocusedElement is not ListBoxItem) _engine.Volume += key == Key.Up ? 5 : -5;
        else return;
        e.Handled = true;
    }
}
