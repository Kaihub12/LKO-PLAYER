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
    readonly LibVlcEngine _engine = new();
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    int _limit = 200, _seq;
    bool _ready, _full;
    MediaKind? _mediaKind;
    bool IsWatching => PlayerPane.Visibility == Visibility.Visible;
    ChannelRow? _lastPlayed;

    public MainWindow() : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "IptvDesktop")) { }

    internal MainWindow(string folder)
    {
        Directory.CreateDirectory(folder);
        _settingsFolder = folder;
        _performance = PerformanceSettings.Load(folder);
        _library = new CatalogLibrary(folder, new Dpapi());
        var numbers = _library.Numbers();
        _active = numbers[0];
        _store = _library.Open(_active);
        _posterScan.Tick += (_, _) => ScanPosterViewport();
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
        _healthTimer.Tick += (_, _) => _engine.CheckHealth();
        _playbackEpgTimer.Tick += (_, _) => UpdatePlaybackEpg();
        _engine.StateChanged += OnPlaybackState;
        _engine.BufferingChanged += OnBufferingChanged;
        Loaded += (_, _) => { Video.MediaPlayer = _engine.Player; StartEpgTimer(); StartSeriesSync(); };
        Closed += (_, _) =>
        {
            StopSeriesSync();
            CloseDetailsPage();
            CancelArtwork();
            StopPlaybackEpg();
            _epgTimer.Stop();
            _epgCancellation?.Cancel();
            _importCancellation?.Cancel();
            ++_seq;
            _timer.Stop();
            _sleep.Stop();
            _healthTimer.Stop();
            FinishVideo();
            _engine.StateChanged -= OnPlaybackState;
            _engine.BufferingChanged -= OnBufferingChanged;
            Video.MediaPlayer = null;
            _engine.Dispose();
        };
        PreviewKeyDown += OnKey;
        foreach (var n in numbers) AddCatalog(n);
        Catalogs.SelectedIndex = 0;
        LoadGroups();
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

    void LoadGroups(List<string>? groups = null)
    {
        _ready = false;
        List.ItemsSource = null;
        Groups.ItemsSource = (groups ?? _store.Groups()).Prepend(AllGroups).ToList();
        ShowHome();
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
            _engine.Stop();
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
        HomeCategories.ItemsSource = Groups.Items.Cast<object>().OfType<string>().Skip(1).Take(24).ToArray();
        CategoryShelf.Visibility = HomeCategories.Items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        HeroArtwork.Source = null;
        HeroDetails.Visibility = Visibility.Collapsed;
        ContinueCards.ItemsSource = null;
        ContinueShelf.Visibility = Visibility.Collapsed;
        var seq = ++_seq;
        var store = _store;
        try
        {
            var summary = await Task.Run(store.Summary);
            if (seq != _seq) return;
            RenderHome(summary);
            var continuing = await Task.Run(() => store.ReadContinueWatching());
            if (seq != _seq || !ReferenceEquals(store, _store)) return;
            ContinueCards.ItemsSource = continuing;
            ContinueShelf.Visibility = continuing.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (summary.Channels > 0) await PopulateHomeShelves(store, seq);
        }
        catch (Exception)
        {
            if (seq == _seq) Status.Text = "Não foi possível carregar o resumo da lista.";
        }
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
        ChannelCount.Text = empty ? "Explorar a lista" : CountLabel(summary.Channels, "canal", "canais");
        FavoriteCount.Text = empty ? "Canais salvos" : CountLabel(summary.Favorites, "canal salvo", "canais salvos");
        RecentCount.Text = empty ? "Últimos acessos" : CountLabel(summary.Recent, "canal acessado", "canais acessados");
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

    // A consulta roda fora da thread da interface. Só o resultado mais recente é exibido.
    async void Refresh()
    {
        if (!_ready) return;
        CloseDetailsPage();
        CancelArtwork();
        var seq = ++_seq;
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
        if (grouped || movieGallery)
        {
            More.Visibility = Empty.Visibility = ClearHistory.Visibility = Visibility.Collapsed;
            await LoadGallery(store, text, group, seq, movieGallery, fav, recent, alphabetical);
            return;
        }
        ClearHistory.Visibility = recent ? Visibility.Visible : Visibility.Collapsed;
        if (!IsWatching) Status.Text = "";
        try
        {
            var rows = await Task.Run(() => store.Search(text, group, fav, limit + 1, recent, alphabetical, kind));
            if (seq != _seq) return;
            bool hasMore = rows.Count > limit;
            if (hasMore) rows.RemoveAt(limit);
            List.ItemsSource = rows;
            if (IsWatching && _playingId is long playing)
            {
                List.SelectedValue = playing;
                if (_scrollToPlaying && List.SelectedItem is ChannelRow selected)
                    List.ScrollIntoView(selected);
                _scrollToPlaying = false;
            }
            More.Visibility = hasMore ? Visibility.Visible : Visibility.Collapsed;
            Empty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            Results.Text = hasMore ? $"{limit:N0} itens exibidos" : CountLabel(rows.Count, "item", "itens");
            if (rows.Count != 0) return;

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
        catch (Exception) { if (seq == _seq) Status.Text = "Não foi possível buscar os canais."; }
    }

    void OnEmptyAction(object sender, RoutedEventArgs e)
    {
        if (EmptyAction.Tag as string == "import") OnImportPanel(sender, e);
        else OnShortcut(sender, e);
    }

    void OnFilter(object s, RoutedEventArgs e)
    {
        if (!_ready) return;
        _galleryOffset = 0;
        if (s == Query) { ++_seq; _timer.Stop(); _timer.Start(); return; }
        _timer.Stop();
        _limit = 200;
        Refresh();
    }

    void OnMore(object s, RoutedEventArgs e) { _limit += 200; Refresh(); }

    void OnFavorite(object s, RoutedEventArgs e)
    {
        if (s is not Button { DataContext: ChannelRow row }) return;
        try { _store.ToggleFavorite(row.Key); Refresh(); }
        catch (Exception) { Status.Text = "Não foi possível atualizar o favorito."; }
    }
}
