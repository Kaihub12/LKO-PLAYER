using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Core.Domain;
using Infrastructure;
using Playback.LibVlc;
namespace Desktop.App;

public partial class MainWindow : Window
{
    const string AllGroups = "Todas as categorias";
    readonly CatalogLibrary _library;
    ChannelStore _store;
    int _active;
    LibVlcEngine? _playback;
    LibVlcEngine _engine => _playback ??= CreateEngine();
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(85) };
    int _limit = 200, _seq;
    CancellationTokenSource? _searchCancellation;
    int _groupsGeneration;
    bool _ready, _full;
    MediaKind? _mediaKind;
    bool IsWatching => PlayerPane.Visibility == Visibility.Visible;
    ChannelRow? _lastPlayed;

    // Abertura e migrações SQLite podem aguardar outro escritor. Somente a construção
    // dos controles deve ocorrer de volta no dispatcher.
    internal static async Task<MainWindow> CreateAsync(string? folder = null)
    {
        folder ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "IptvDesktop");
        var initial = await Task.Run(() =>
        {
            Directory.CreateDirectory(folder);
            var library = new CatalogLibrary(folder, new Dpapi());
            var numbers = library.Numbers();
            return (library, numbers, store: library.Open(numbers[0]), mode: PerformanceSettings.Load(folder));
        });
        return new MainWindow(folder, initial.library, initial.numbers, initial.store, initial.mode);
    }

    MainWindow(string folder, CatalogLibrary library, List<int> numbers, ChannelStore store, PerformanceMode mode)
    {
        _settingsFolder = folder;
        _performance = mode;
        _library = library;
        _active = numbers[0];
        _store = store;
        _posterScan.Tick += (_, _) => ScanPosterViewport();
        _artworkRetryTimer.Tick += (_, _) => RetryVisibleArtwork();
        InitializeComponent();
        ApplyPerformanceMode();
        _sleep.Tick += (_, _) =>
        {
            _sleep.Stop();
            SleepMenu.SelectedIndex = 0;
            ShowHome();
            Status.Text = "Temporizador encerrado.";
        };
        _timer.Tick += (_, _) => { _timer.Stop(); _limit = 200; Refresh(); };
        _progressTimer.Tick += (_, _) => SampleVideo();
        _healthTimer.Tick += (_, _) => _playback?.CheckHealth();
        _bufferLabelTimer.Tick += (_, _) => ShowDelayedBufferLabel();
        _playbackEpgTimer.Tick += (_, _) => UpdatePlaybackEpg();
        Loaded += (_, _) => { StartEpgTimer(); StartSeriesSync(); };
        Closing += (_, _) => LeaveMiniPlayer();
        Closed += (_, _) =>
        {
            StopSeriesSync();
            CloseDetailsPage();
            CancelArtwork();
            StopPlaybackEpg();
            _epgTimer.Stop();
            _epgCancellation?.Cancel();
            _importCancellation?.Cancel();
            ++_groupsGeneration;
            InvalidateSearch();
            _sleep.Stop();
            _healthTimer.Stop();
            ResetBufferLabel();
            FinishVideo();
            if (_playback is { } engine)
            {
                engine.StateChanged -= OnPlaybackState;
                engine.BufferingChanged -= OnBufferingChanged;
                Video.MediaPlayer = null;
                engine.Dispose();
            }
        };
        PreviewKeyDown += OnKey;
        // Janela minimizada não baixa nem decodifica capas.
        StateChanged += (_, _) =>
        {
            ResetSeriesSync();
            if (WindowState == WindowState.Minimized)
            {
                CancelViewportArtwork();
                PauseHeroArtwork();
            }
            else
            {
                SchedulePosterScan();
                _ = LoadHeroArtwork(_store, _seq);
            }
        };
        Loaded += (_, _) => PruneInstalledVersions();
        foreach (var n in numbers) AddCatalog(n);
        Catalogs.SelectedIndex = 0;
        Loaded += (_, _) => LoadGroups();
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041) || SystemParameters.HighContrast) return;
        int dark = 1;
        const int immersiveDarkMode = 20;
        DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, immersiveDarkMode, ref dark, sizeof(int));
    }

    async void LoadGroups()
    {
        var generation = ++_groupsGeneration;
        var store = _store;
        _ready = false;
        Groups.IsEnabled = false;
        Groups.ItemsSource = new[] { AllGroups };
        ShowHome();
        try
        {
            var groups = await Task.Run(() => store.Groups().Prepend(AllGroups).ToList());
            // É permitido pesquisar enquanto a lista de categorias carrega.
            if (generation != _groupsGeneration || !ReferenceEquals(store, _store)) return;
            _ready = false;
            try
            {
                Groups.ItemsSource = groups;
                Groups.SelectedIndex = 0;
                Groups.IsEnabled = true;
                if (Home.Visibility == Visibility.Visible) RenderCategories();
            }
            finally { _ready = true; }
        }
        catch (Exception)
        {
            if (generation == _groupsGeneration) Status.Text = "Não foi possível carregar as categorias.";
        }
    }

    void RenderCategories()
    {
        HomeCategories.ItemsSource = Groups.Items.Cast<string>().Skip(1).Take(24).ToArray();
        CategoryShelf.Visibility = HomeCategories.Items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    void InvalidateSearch()
    {
        ++_seq;
        _timer.Stop();
        _searchCancellation?.Cancel();
        PendingSection.Visibility = Visibility.Collapsed;
        PendingMatches.ItemsSource = null;
    }

    void ResetFilters(string filter = "all")
    {
        _ready = false;
        _flatSeries = false;
        _galleryOffset = 0;
        _mediaKind = filter switch { "live" => MediaKind.Live, "movies" => MediaKind.Movie, "series" => MediaKind.Series, "unknown" => MediaKind.Unknown, _ => null };
        Query.Clear();
        _timer.Stop();
        Groups.SelectedIndex = 0;
        OnlyRecent.IsChecked = filter == "recent";
        OnlyFavorites.IsChecked = filter == "favorites";
        _limit = 200;
        _ready = true;
    }

    void Highlight(Button selected, string title)
    {
        PageTitle.Text = title;
        foreach (var button in new[] { HomeNav, ChannelsNav, LiveNav, MoviesNav, SeriesNav, UnknownNav, FavoritesNav, RecentNav })
            button.Style = (Style)FindResource(button == selected ? "CinemaActiveNav" : "CinemaNav");
    }

    void OnHome(object sender, RoutedEventArgs e) => ShowHome();

    async void ShowHome()
    {
        CloseDetailsPage();
        if (IsWatching)
        {
            FullScreen(false);
            FinishVideo();
            _playback?.Stop();
            SetPlayerLayout(false);
        }
        CancelArtwork();
        ClearPosterGallery();
        ResetFilters();
        Highlight(HomeNav, "Início");
        Browser.Visibility = Visibility.Collapsed;
        List.ItemsSource = null;
        Home.Visibility = Visibility.Visible;
        Home.ScrollToTop();
        Status.Text = "";
        _lastPlayed = null;
        WatchLast.Visibility = Visibility.Collapsed;
        HomeShelves.ItemsSource = null;
        RenderCategories();
        HeroLabel.Text = "BIBLIOTECA";
        HeroTitle.Text = "Carregando lista…";
        HeroBody.Text = HomeInfo.Text = ChannelCount.Text = FavoriteCount.Text = RecentCount.Text = "";
        FirstSteps.Visibility = WatchActions.Visibility = HomeProgress.Visibility = Visibility.Collapsed;
        HomeProgress.DataContext = null;
        HeroArtwork.Source = null;
        HeroDetails.Visibility = Visibility.Collapsed;
        ContinueCards.ItemsSource = null;
        ContinueShelf.Visibility = Visibility.Collapsed;
        InvalidateSearch();
        var seq = _seq;
        var store = _store;
        using var load = new CancellationTokenSource();
        _searchCancellation = load;
        try
        {
            var summary = await Task.Run(store.Summary, load.Token);
            if (seq != _seq) return;
            RenderHome(summary);
            var continuing = await Task.Run(() => store.ReadContinueWatching(), load.Token);
            if (seq != _seq || !ReferenceEquals(store, _store)) return;
            ContinueCards.ItemsSource = continuing;
            ContinueShelf.Visibility = continuing.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (summary.Channels > 0) await PopulateHomeShelves(store, seq, load.Token);
        }
        catch (Exception)
        {
            if (seq == _seq)
            {
                Status.Text = "Não foi possível carregar o resumo da lista.";
                if (WatchActions.Visibility != Visibility.Visible && FirstSteps.Visibility != Visibility.Visible)
                    HeroTitle.Text = "Resumo indisponível";
            }
        }
        finally { if (ReferenceEquals(_searchCancellation, load)) _searchCancellation = null; }
    }

    static string CountLabel(long n, string singular, string plural) => $"{n:N0} {(n == 1 ? singular : plural)}";

    void RenderHome(LibrarySummary summary)
    {
        _lastPlayed = summary.LastPlayed;
        bool empty = summary.Channels == 0;
        FirstSteps.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        WatchActions.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
        WatchLast.Visibility = _lastPlayed is null ? Visibility.Collapsed : Visibility.Visible;
        ViewAll.Style = (Style)FindResource(_lastPlayed is null ? (object)"Primary" : typeof(Button));
        var progress = _lastPlayed?.Progress;
        WatchLast.Content = progress is null ? "▶  Assistir" : "▶  Continuar";
        HomeProgress.DataContext = progress;
        HomeProgress.Visibility = progress is null ? Visibility.Collapsed : Visibility.Visible;
        HeroLabel.Text = progress is not null ? "CONTINUAR ASSISTINDO" : empty ? "PRIMEIROS PASSOS" : _lastPlayed is null ? "LISTA ATIVA" : "ÚLTIMO CANAL";
        HeroTitle.Text = empty ? "Adicione sua lista" : _lastPlayed?.Name ?? _library.Label(_active);
        HeroBody.Text = progress is not null ? $"Você parou em {progress.TimeLabel}" : empty
            ? "Escolha um arquivo M3U ou use o link do seu provedor para começar a assistir."
            : _lastPlayed is null ? "Escolha um canal na sua biblioteca para começar a assistir."
            : "Abra o último canal que você acessou ou explore outros canais da lista.";
        HomeInfo.Text = empty ? "" : CountLabel(summary.Groups, "categoria", "categorias");
        ChannelCount.Text = empty ? "Explorar a lista" : CountLabel(summary.Channels, "item", "itens");
        FavoriteCount.Text = empty ? "Itens salvos" : CountLabel(summary.Favorites, "item salvo", "itens salvos");
        RecentCount.Text = empty ? "Últimos acessos" : CountLabel(summary.Recent, "item acessado", "itens acessados");
    }

    void OnCinemaSearch(object sender, RoutedEventArgs e)
    {
        ResetFilters();
        Refresh();
        Query.Focus();
    }

    void OnContinueCard(object sender, RoutedEventArgs e)
    {
        if (_saving || IsWatching || sender is not Button { DataContext: ChannelRow row }) return;
        Play(row);
        Refresh();
    }

    void OnShortcut(object sender, RoutedEventArgs e)
    {
        ResetFilters(((Button)sender).Tag as string ?? "all");
        Refresh();
    }

    async void PruneInstalledVersions()
    {
        await Task.Delay(TimeSpan.FromSeconds(20));
        if (IsLoaded && !_updating) await Task.Run(GithubUpdate.PruneOldVersions);
    }

    void OnMoreMenuClick(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is Button) MoreMenu.IsExpanded = false;
    }

    // Favoritar e "Mostrar mais" não devolvem a lista ao topo.
    double? _restoreOffset;
    static ScrollViewer? FindScroll(DependencyObject root)
    {
        if (root is ScrollViewer viewer) return viewer;
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
            if (FindScroll(System.Windows.Media.VisualTreeHelper.GetChild(root, i)) is { } found) return found;
        return null;
    }

    // A consulta roda fora da thread da interface. Só o resultado mais recente é exibido.
    async void Refresh(DetailOrigin? bookmark = null)
    {
        if (!_ready) return;
        var restore = _restoreOffset;
        _restoreOffset = null;
        CloseDetailsPage();
        CancelArtwork();
        InvalidateSearch();
        var seq = _seq;
        var store = _store;
        var (text, limit) = (Query.Text, _limit);
        var group = Groups.SelectedIndex > 0 ? Groups.SelectedItem as string ?? "" : "";
        var alphabetical = Alphabetical.IsChecked == true;
        var (fav, recent) = (OnlyFavorites.IsChecked == true, OnlyRecent.IsChecked == true);
        FavoriteKinds.Visibility = fav && !IsWatching ? Visibility.Visible : Visibility.Collapsed;
        Home.Visibility = Visibility.Collapsed;
        HomeShelves.ItemsSource = null;
        HeroArtwork.Source = null;
        Browser.Visibility = Visibility.Visible;
        var kind = _mediaKind;
        var (section, sectionTitle) = kind switch
        {
            MediaKind.Live => (LiveNav, "TV ao vivo"),
            MediaKind.Movie => (MoviesNav, "Filmes"),
            MediaKind.Series => (SeriesNav, "Séries"),
            MediaKind.Unknown => (UnknownNav, "Sem classificação"),
            _ => (ChannelsNav, "Todos os conteúdos")
        };
        Highlight(kind is not null ? section : recent ? RecentNav : fav ? FavoritesNav : ChannelsNav,
            kind is not null ? sectionTitle : recent && fav ? "Favoritos recentes" : recent ? "Recentes" : fav ? "Favoritos" : sectionTitle);
        bool seriesSection = kind == MediaKind.Series && !IsWatching;
        bool grouped = seriesSection && !_flatSeries && !recent;
        SeriesBrowser.Visibility = seriesSection && !recent ? Visibility.Visible : Visibility.Collapsed;
        SeriesBrowser.Content = _flatSeries ? "Ver séries agrupadas" : "Ver episódios avulsos";
        bool movieGallery = kind == MediaKind.Movie && !IsWatching;
        SeriesGallery.Visibility = grouped || movieGallery ? Visibility.Visible : Visibility.Collapsed;
        if (!grouped && !movieGallery) ClearPosterGallery();
        List.ItemsSource = null;
        List.Visibility = grouped || movieGallery ? Visibility.Collapsed : Visibility.Visible;
        More.Visibility = Empty.Visibility = Visibility.Collapsed;
        if (!IsWatching) Status.Text = "";
        using var search = new CancellationTokenSource();
        _searchCancellation = search;
        var token = search.Token;
        try
        {
            if (grouped || movieGallery)
            {
                ClearHistory.Visibility = Visibility.Collapsed;
                await LoadGallery(store, text, group, seq, movieGallery, fav, recent, alphabetical, token);
                return;
            }
            ClearHistory.Visibility = recent ? Visibility.Visible : Visibility.Collapsed;
            Results.Text = "Buscando…";
            var globalSearch = !IsWatching && kind is null && !recent && !string.IsNullOrWhiteSpace(text);
            var (rows, pending) = await Task.Run(() => globalSearch
                ? store.SearchLibrary(text, group, fav, limit + 1, alphabetical, token)
                : (store.Search(text, group, fav, limit + 1, recent, alphabetical, kind, token: token),
                   (IReadOnlyList<SeriesTitle>)Array.Empty<SeriesTitle>()), token);
            if (seq != _seq || !ReferenceEquals(store, _store)) return;
            if (pending.Count > 0 && !IsWatching)
            {
                PendingMatches.ItemsSource = pending.Select(title => new VodCard(title)).ToArray();
                PendingSection.Visibility = Visibility.Visible;
            }
            bool hasMore = rows.Count > limit;
            if (hasMore) rows.RemoveAt(limit);
            List.ItemsSource = rows;
            if (restore is { } offset && !IsWatching)
                _ = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => { if (seq == _seq) FindScroll(List)?.ScrollToVerticalOffset(offset); }));
            if (IsWatching && _playingId is long playing)
            {
                List.SelectedValue = playing;
                if (_scrollToPlaying && List.SelectedItem is ChannelRow selected)
                    List.ScrollIntoView(selected);
                _scrollToPlaying = false;
            }
            More.Visibility = hasMore ? Visibility.Visible : Visibility.Collapsed;
            var displayed = rows.Count + PendingMatches.Items.Count;
            Empty.Visibility = displayed == 0 ? Visibility.Visible : Visibility.Collapsed;
            Results.Text = hasMore ? $"{displayed:N0} itens exibidos" : CountLabel(displayed, "item", "itens");
            if (displayed != 0) return;

            var searching = kind is not null || group.Length > 0 || !string.IsNullOrWhiteSpace(text) || (fav && recent);
            var import = !searching && !fav && !recent && !IsWatching;
            EmptyTitle.Text = searching ? "Nenhum resultado" : fav ? "Sem favoritos" : recent ? "Sem canais recentes" : "Sua lista está vazia";
            EmptyBody.Text = searching ? "Tente outra busca ou remova os filtros."
                : fav ? "Use a estrela ao lado de um canal para salvá-lo aqui."
                : recent ? "Os canais que você abrir aparecerão aqui."
                : "Importe uma lista M3U para ver os canais.";
            EmptyAction.Content = import ? "Importar lista" : "Ver todos os conteúdos";
            EmptyAction.Tag = import ? "import" : "all";
        }
        catch (Exception) { if (seq == _seq) Results.Text = "Não foi possível buscar os conteúdos."; }
        finally
        {
            if (ReferenceEquals(_searchCancellation, search)) _searchCancellation = null;
            if (bookmark is not null && seq == _seq)
                _ = Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() => RestoreDetailOrigin(bookmark, seq)));
        }
    }

    void OnBrowseSeriesMatches(object sender, RoutedEventArgs e)
    {
        if (_saving || IsWatching || !PendingSection.IsVisible) return;
        _mediaKind = MediaKind.Series;
        _flatSeries = false;
        _galleryOffset = 0;
        Refresh();
    }

    void OnEmptyAction(object sender, RoutedEventArgs e)
    {
        if (EmptyAction.Tag as string == "import") OnImportPanel(sender, e);
        else OnShortcut(sender, e);
    }

    void OnClearQuery(object sender, RoutedEventArgs e)
    {
        Query.Clear();
        Query.Focus();
    }

    void OnFilter(object s, RoutedEventArgs e)
    {
        if (!_ready) return;
        _galleryOffset = 0;
        if (s == Query)
        {
            InvalidateSearch();
            _timer.Start();
            return;
        }
        _timer.Stop();
        _limit = 200;
        Refresh();
    }

    void OnMore(object s, RoutedEventArgs e) { _restoreOffset = FindScroll(List)?.VerticalOffset; _limit += 200; Refresh(); }

    readonly HashSet<(ChannelStore, string)> _pendingFavorites = [];

    async void OnFavorite(object s, RoutedEventArgs e)
    {
        if (_saving || s is not Button { DataContext: ChannelRow row }) return;
        var store = _store;
        var seq = _seq;
        if (!_pendingFavorites.Add((store, row.Key))) return;
        try
        {
            await Task.Run(() => store.ToggleFavorite(row.Key));
            if (seq == _seq && ReferenceEquals(store, _store)) { _restoreOffset = FindScroll(List)?.VerticalOffset; Refresh(); }
        }
        catch (Exception) { if (seq == _seq) Status.Text = "Não foi possível atualizar o favorito."; }
        finally { _pendingFavorites.Remove((store, row.Key)); }
    }
}
