using System.Diagnostics;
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
    readonly DispatcherTimer _bufferLabelTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    bool _bufferingNow;

    void ResetBufferLabel()
    {
        _bufferLabelTimer.Stop();
        _bufferingNow = false;
    }

    string PlayingLabel => _playingRow?.Kind == MediaKind.Live ? "AO VIVO" : "REPRODUZINDO";

    void ShowDelayedBufferLabel()
    {
        _bufferLabelTimer.Stop();
        if (IsWatching && _bufferingNow && _lastPlaybackState == PlaybackState.Playing)
            PlaybackStateLabel.Text = "CARREGANDO BUFFER";
    }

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
        _bufferingNow = buffering;
        _bufferLabelTimer.Stop();
        if (_lastPlaybackState == PlaybackState.Playing)
        {
            if (buffering) _bufferLabelTimer.Start();
            else PlaybackStateLabel.Text = PlayingLabel;
        }
        else if (_lastPlaybackState == PlaybackState.Opening)
            PlaybackStateLabel.Text = buffering ? "CARREGANDO BUFFER" : "ABRINDO";
    }

    void OnPlaybackState(PlaybackState state)
    {
        if (!IsWatching) return;
        if (state == PlaybackState.Error) LeaveMiniPlayer();
        _lastPlaybackState = state;
        if (state is PlaybackState.Opening or PlaybackState.Reconnecting or PlaybackState.Error or PlaybackState.Ended or PlaybackState.Idle)
            ResetBufferLabel();
        else if (state == PlaybackState.Paused) _bufferLabelTimer.Stop();
        PlaybackStateLabel.Text = state switch
        {
            PlaybackState.Opening => "ABRINDO",
            PlaybackState.Buffering => "CARREGANDO BUFFER",
            PlaybackState.Reconnecting => "RECONECTANDO",
            PlaybackState.Paused => "PAUSADO",
            PlaybackState.Error => "FALHA NA REPRODUÇÃO",
            PlaybackState.Playing => PlayingLabel,
            _ => ""
        };
        if (state == PlaybackState.Playing)
        {
            if (_bufferingNow) _bufferLabelTimer.Start();
            UpdateSoundControl();
        }
        if (state != PlaybackState.Buffering) TrackMenu.IsEnabled = _playingRow is not null;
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
            var source = new Uri(_store.Url(row));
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
            ResetBufferLabel();
            _lastPlaybackState = PlaybackState.Opening;
            PlaybackStateLabel.Text = "ABRINDO";
            Status.Text = "Abrindo…";
            Pause.Content = "\uE769";
            TrackMenu.IsEnabled = false;
            if (TrackMenu.ContextMenu is { } menu) menu.IsOpen = false;
            TrackMenu.ContextMenu = null;
            _playingId = row.Id;
            _playingRow = row;
            engine.Open(source, _performance.Playback, row.Kind);
            PlayingTitle.ToolTip = _engine.RequestedMode + " (configuração solicitada)";
            TrackMenu.IsEnabled = true;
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

    internal void SetPlayerLayout(bool watching)
    {
        if (!watching) LeaveMiniPlayer();
        if (watching) _healthTimer.Start(); else _healthTimer.Stop();
        if (!watching)
        {
            ResetBufferLabel();
            _playingId = null;
            _previousChannel = null;
            PreviousChannel.Visibility = Visibility.Collapsed;
            StopPlaybackEpg();
            ResetNextEpisode();
            _scrollToPlaying = false;
            TrackMenu.IsEnabled = false;
            if (TrackMenu.ContextMenu is { } menu) menu.IsOpen = false;
            TrackMenu.ContextMenu = null;
        }
        Rail.Visibility = PageTitle.Visibility = watching ? Visibility.Collapsed : Visibility.Visible;
        PlayerPane.Visibility = Back.Visibility = watching ? Visibility.Visible : Visibility.Collapsed;
        LibraryColumn.Width = watching ? new GridLength(CompactPlayer ? 0 : 306) : new GridLength(1, GridUnitType.Star);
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
        var target = PlaybackSeek.Relative(current, offset, length, _session?.PendingSeekTarget);
        _session?.SeekRequested(target, current);
        _engine.Seek(target);
        Status.Text = $"Posição solicitada: {new PlaybackProgress(target, length).TimeLabel}";
    }

    void OnTracks(object sender, RoutedEventArgs e)
    {
        if (!IsWatching || _playingRow is not { } row) return;
        var menu = new ContextMenu { PlacementTarget = TrackMenu, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        try
        {
            var generation = _engine.MediaGeneration;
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
        }
        catch (Exception) { Status.Text = "Não foi possível consultar as faixas desta mídia."; }
        menu.Items.Add(new Separator());
        var external = new MenuItem { Header = "Abrir em player externo…" };
        external.Click += (_, _) => OpenExternalPlayer(row, choose: false);
        menu.Items.Add(external);
        if (_externalPlayer is not null)
        {
            var change = new MenuItem { Header = "Abrir em outro player…" };
            change.Click += (_, _) => OpenExternalPlayer(row, choose: true);
            menu.Items.Add(change);
        }
        TrackMenu.ContextMenu = menu;
        menu.IsOpen = true;
    }

    string? _externalPlayer;
    bool _openingExternal;

    async void OpenExternalPlayer(ChannelRow row, bool choose)
    {
        var store = _store;
        int selection = _episodeLookup;
        bool Current() => IsLoaded && IsWatching && ReferenceEquals(store, _store) &&
            ReferenceEquals(row, _playingRow) && selection == _episodeLookup;
        if (_openingExternal || !Current()) return;
        _openingExternal = true;
        try
        {
            var path = _externalPlayer;
            if (choose || path is null)
            {
                var picker = new Microsoft.Win32.OpenFileDialog
                {
                    Title = "Escolha um reprodutor local de confiança para esta sessão",
                    Filter = "Reprodutor local (*.exe)|*.exe",
                    CheckFileExists = true, DereferenceLinks = false, AddToRecent = false, RestoreDirectory = true
                };
                if (picker.ShowDialog(this) != true || !Current()) return;
                path = picker.FileName;
            }

            var warning = $"Abrir este conteúdo com o programa abaixo?\n\n{path}\n\n" +
                "O endereço completo pode incluir usuário, senha ou token. O programa receberá esse endereço " +
                "na linha de comando, que outros processos podem ler. O programa também pode guardar o endereço no histórico ou em registros.\n\n" +
                "Confirme apenas se confiar no programa. A reprodução interna será interrompida quando ele abrir.";
            if (MessageBox.Show(this, warning, "Usar player externo", MessageBoxButton.YesNo,
                MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes || !Current()) return;

            var command = await Task.Run(() => store.ExternalPlayerStart(path, row));
            if (!Current()) return;
            using var process = Process.Start(command);
            if (process is null || (process.HasExited && process.ExitCode != 0))
                throw new InvalidOperationException();
            _externalPlayer = path;
            ShowHome();
        }
        catch (Exception)
        {
            if (Current()) Status.Text = "Não foi possível abrir o player externo. Escolha um .exe local e verifique o acesso.";
        }
        finally { _openingExternal = false; }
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
        UpdateSoundControl();
    }
    void UpdateSoundControl()
    {
        if (!_engine.CanControl) return;
        bool muted = _engine.Mute;
        int volume = Math.Clamp(_engine.Volume, 0, 100);
        Sound.Content = muted || volume == 0 ? "\uE74F" : "\uE767";
        Sound.ToolTip = muted ? $"Som silenciado · volume {volume}%" : $"Volume {volume}% · silenciar";
    }
    void OnQuieter(object sender, RoutedEventArgs e) => ChangeVolume(-5);
    void OnLouder(object sender, RoutedEventArgs e) => ChangeVolume(5);

    void ChangeVolume(int step)
    {
        if (!_engine.CanControl) return;
        _engine.Volume += step;
        UpdateSoundControl();
        Status.Text = $"Volume {Math.Clamp(_engine.Volume, 0, 100)}%";
    }

    // Troca para o canal vizinho da lista exibida (Page Up / Page Down).
    void Zap(int step)
    {
        if (_playingRow is not { } current || List.ItemsSource is not IReadOnlyList<ChannelRow> rows) return;
        int index = 0;
        while (index < rows.Count && rows[index].Id != current.Id) index++;
        if (index == rows.Count) return;
        for (index += step; index >= 0 && index < rows.Count; index += step)
            if (rows[index].Kind == MediaKind.Live) { Play(rows[index]); return; }
    }
    void OnFull(object sender, RoutedEventArgs e) => FullScreen(true);

    // A mesma janela e o mesmo HWND de vídeo permanecem ativos na troca de modo.
    sealed record MiniRestore(Rect Bounds, WindowState State, double MinWidth, double MinHeight, bool Topmost);
    MiniRestore? _mini;
    bool CompactPlayer => _full || _mini is not null;

    void ApplyPlayerChrome()
    {
        Timeline.Visibility = !CompactPlayer && Timeline.DataContext is PlaybackProgress
            ? Visibility.Visible : Visibility.Collapsed;
        ControlsBar.Visibility = Library.Visibility = PlayerHeader.Visibility =
            CompactPlayer ? Visibility.Collapsed : Visibility.Visible;
        LibraryColumn.Width = new GridLength(CompactPlayer ? 0 : 306);
        MiniBar.Visibility = _mini is null ? Visibility.Collapsed : Visibility.Visible;
    }

    void OnMiniPlayer(object sender, RoutedEventArgs e)
    {
        if (!IsWatching || WindowState == WindowState.Minimized) return;
        if (_mini is not null) { LeaveMiniPlayer(); return; }
        FullScreen(false);
        var bounds = RestoreBounds;
        if (bounds.IsEmpty || !double.IsFinite(bounds.Left) || !double.IsFinite(bounds.Top)) return;
        _mini = new(bounds, WindowState, MinWidth, MinHeight, Topmost);
        var area = SystemParameters.WorkArea;
        bool primary = area.Contains(new Point(Left + ActualWidth / 2, Top + ActualHeight / 2));
        WindowState = WindowState.Normal;
        MinWidth = 320;
        MinHeight = 220;
        Width = 448;
        Height = 332;
        if (primary)
        {
            Left = Math.Max(area.Left, area.Right - Width - 16);
            Top = Math.Max(area.Top, area.Bottom - Height - 16);
        }
        Topmost = true;
        ApplyPlayerChrome();
        MiniBar.Focus();
    }

    void LeaveMiniPlayer()
    {
        if (_mini is not { } previous) return;
        _mini = null;
        Topmost = previous.Topmost;
        WindowState = WindowState.Normal;
        MinWidth = previous.MinWidth;
        MinHeight = previous.MinHeight;
        Width = previous.Bounds.Width;
        Height = previous.Bounds.Height;
        Left = previous.Bounds.Left;
        Top = previous.Bounds.Top;
        WindowState = previous.State;
        ApplyPlayerChrome();
    }

    void FullScreen(bool on)
    {
        if (!IsWatching || on == _full) return;
        if (on) LeaveMiniPlayer();
        _full = on;
        ApplyPlayerChrome();
        if (on) _previousState = WindowState;
        WindowState = WindowState.Normal;
        WindowStyle = on ? WindowStyle.None : WindowStyle.SingleBorderWindow;
        WindowState = on ? WindowState.Maximized : _previousState;
    }

    void OnKey(object s, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (UpdateOverlay.IsVisible)
        {
            if (key == Key.Escape && CancelUpdate.IsEnabled) OnCancelUpdate(s,e);
            return;
        }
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
            LeaveMiniPlayer();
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
        else if (key == Key.P && Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (!e.IsRepeat) OnMiniPlayer(s, e);
        }
        else if (key == Key.Escape && _mini is not null) LeaveMiniPlayer();
        else if (key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Alt) FullScreen(!_full);
        else if (key == Key.Escape && _full) FullScreen(false);
        else if (Keyboard.FocusedElement is TextBox or ComboBox or ComboBoxItem or Slider) return;
        else if (key == Key.Space && Keyboard.FocusedElement is not (Button or CheckBox)) _engine.TogglePause();
        else if (key == Key.Back && _previousChannel is not null)
        {
            if (!e.IsRepeat) OnPreviousChannel(s, e);
        }
        else if (key == Key.F) { if (!e.IsRepeat) FullScreen(!_full); }
        else if (key is Key.PageUp or Key.PageDown && _playingRow?.Kind == MediaKind.Live)
        {
            if (!e.IsRepeat) Zap(key == Key.PageUp ? -1 : 1);
        }
        else if (key is Key.Left or Key.Right && Keyboard.FocusedElement is not Button && _playingRow?.Kind != MediaKind.Live)
            Seek(key == Key.Left ? -10000 : 10000);
        else if (key == Key.M) { if (!e.IsRepeat) OnMute(s, e); }
        else if (key is Key.Up or Key.Down && Keyboard.FocusedElement is not ListBoxItem) ChangeVolume(key == Key.Up ? 5 : -5);
        else return;
        e.Handled = true;
    }
}
