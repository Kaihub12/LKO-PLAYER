using System.Windows;
using System.Windows.Controls;
using Infrastructure;
using Core.Domain;
using System.ComponentModel;
using System.Windows.Media;

namespace Desktop.App;

public partial class MainWindow
{
    bool _flatSeries, _galleryMore;
    int _galleryOffset, _posterColumns;
    bool _posterRebuildQueued;
    List<VodCard>? _galleryCards;

    sealed record GalleryView(int Generation, bool Movies, string Text, string Group, int Offset, bool Favorites,
        bool Recent, bool Alphabetical)
    {
        public bool DefaultSeriesPage => !Movies && Text.Length == 0 && Group.Length == 0 && Offset == 0 && !Favorites && !Recent;
    }
    GalleryView? _mountedGallery;
    // Uma única página, apenas metadados. A geração muda ao importar, restaurar ou trocar de lista.
    // Não reter bitmaps nem guardar conteúdo de uma pesquisa para outra.
    (GalleryView View, SeriesGalleryPage Page)? _lastSeriesPage;

    void OnRetryGallery(object sender, RoutedEventArgs e)
    {
        if (!_saving && !IsWatching && SeriesGallery.IsVisible && GalleryRetry.IsVisible) Refresh();
    }

    static List<VodCard> CardsFor(SeriesGalleryPage page) => page.LooseEpisodes.Count > 0
        ? page.LooseEpisodes.Select(row => new VodCard(row)).ToList()
        : page.Grouped.Titles.Select(title => new VodCard(title)).ToList();

    void ClearPosterGallery()
    {
        _mountedGallery = null;
        _galleryCards = null;
        SeriesCards.ItemsSource = null;
    }

    void SetPosterGallery(List<VodCard> cards)
    {
        _galleryCards = cards;
        _posterColumns = 0;
        QueuePosterRebuild();
    }

    void OnPosterGallerySizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.WidthChanged) QueuePosterRebuild();
    }

    void QueuePosterRebuild()
    {
        if (_posterRebuildQueued || _galleryCards is null) return;
        _posterRebuildQueued = true;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() =>
        {
            _posterRebuildQueued = false;
            if (IsLoaded && SeriesGallery.Visibility == Visibility.Visible) RebuildPosterRows();
        }));
    }

    void RebuildPosterRows()
    {
        if (_galleryCards is not { } cards || SeriesCards is null) return;
        var layout = PosterLayout.Fit(SeriesCards.ActualWidth);
        if (!Equals(SeriesCards.Tag,layout)) SeriesCards.Tag = layout;
        int columns = layout.Columns;
        if (columns == _posterColumns) return;
        _posterColumns = columns;
        SeriesCards.ItemsSource = cards.Chunk(columns).ToArray();
        SchedulePosterScan();
    }

    void OnToggleSeriesView(object sender, RoutedEventArgs e)
    {
        _flatSeries = !_flatSeries;
        _galleryOffset = 0;
        _limit = 200;
        Refresh();
    }

    void OnPrevGallery(object sender, RoutedEventArgs e)
    {
        if (_galleryOffset < ChannelStore.SeriesPageSize) return;
        _galleryOffset -= ChannelStore.SeriesPageSize;
        Refresh();
    }

    void OnNextGallery(object sender, RoutedEventArgs e)
    {
        if (!_galleryMore) return;
        _galleryOffset += ChannelStore.SeriesPageSize;
        Refresh();
    }

    async Task LoadGallery(ChannelStore store, string text, string group, int seq, bool movies, bool fav, bool recent, bool alphabetical, CancellationToken token)
    {
        int offset = _galleryOffset;
        var view = new GalleryView(_groupsGeneration, movies, text, group, offset, fav, recent, alphabetical);
        bool Current() => seq == _seq && ReferenceEquals(store, _store) && view.Generation == _groupsGeneration;
        if (_mountedGallery != view)
        {
            ClearPosterGallery();
            if (_lastSeriesPage is { } last && last.View == view)
            {
                SetPosterGallery(CardsFor(last.Page));
                _mountedGallery = view;
                _galleryMore = last.Page.HasMore;
            }
            else _galleryMore = false;
        }
        bool retained = _galleryCards is { Count: > 0 };
        SeriesPrev.IsEnabled = SeriesNext.IsEnabled = false;
        LoadArtwork.IsEnabled = false;
        LoadArtwork.Content = "Carregar capas";
        GalleryRetry.Visibility = Visibility.Collapsed;
        GalleryLoading.Visibility = Visibility.Visible;
        SeriesHint.Text = retained ? "Atualizando a página. Os títulos já carregados continuam disponíveis." : "Consultando a biblioteca local…";
        Results.Text = movies ? "Biblioteca de filmes" : "Biblioteca de séries";
        SeriesPageLabel.Text = retained ? $"Página {offset / ChannelStore.SeriesPageSize + 1:N0}" : "";
        try
        {
            List<VodCard> cards;
            long ungrouped = 0;
            bool loose = false, more;
            SeriesGalleryPage? seriesPage = null;
            if (movies)
            {
                var rows = await Task.Run(() => store.Search(text, group, fav, ChannelStore.SeriesPageSize + 1,
                    recent, alphabetical, MediaKind.Movie, offset, token), token);
                more = rows.Count > ChannelStore.SeriesPageSize;
                if (more) rows.RemoveAt(ChannelStore.SeriesPageSize);
                cards = rows.Select(row => new VodCard(row)).ToList();
            }
            else
            {
                seriesPage = await Task.Run(() => store.ReadSeriesGallery(text, group, offset, fav, alphabetical, token), token);
                cards = CardsFor(seriesPage);
                more = seriesPage.HasMore;
                loose = seriesPage.LooseEpisodes.Count > 0;
                ungrouped = seriesPage.Grouped.Ungrouped;
            }
            if (!Current()) return;
            if (view.DefaultSeriesPage && seriesPage is not null) _lastSeriesPage = (view, seriesPage);
            // Manter os mesmos contêineres, foco e bitmaps se o resultado ainda é idêntico.
            if (_mountedGallery != view || _galleryCards is not { } old || old.Count != cards.Count ||
                !old.Zip(cards).All(pair => pair.First.Series == pair.Second.Series &&
                    pair.First.Movie == pair.Second.Movie && pair.First.IsFavorite == pair.Second.IsFavorite))
                SetPosterGallery(cards);
            else SchedulePosterScan();
            _mountedGallery = view;
            _galleryMore = more;
            LoadArtwork.IsEnabled = cards.Count > 0;
            SeriesPageLabel.Text = cards.Count == 0 && offset == 0 ? "" : $"Página {offset / ChannelStore.SeriesPageSize + 1:N0}";
            string kind = movies ? "Filmes" : loose ? "Episódios" : "Séries";
            Results.Text = cards.Count > 0 ? $"{kind} {offset + 1:N0}–{offset + cards.Count:N0}" :
                fav ? "Nenhum favorito nesta seleção" : text.Length > 0 || group.Length > 0 ? "Nenhum resultado" :
                movies ? "Nenhum filme nesta lista" : "Nenhuma série nesta lista";
            SeriesHint.Text = loose ? "A lista não informa a numeração. Escolha um episódio para ver os detalhes e assistir." :
                cards.Count == 0
                    ? fav ? "Os títulos marcados com a estrela aparecem aqui." :
                      text.Length > 0 || group.Length > 0 ? "Tente outra busca ou limpe os filtros." :
                      "Confira a lista ativa ou atualize esta seção pelo menu da lista."
                    : movies ? "Escolha um filme para assistir." : "Escolha uma série para acessar suas temporadas.";
            if (!movies && !loose && ungrouped > 0)
                SeriesHint.Text += $" {ungrouped:N0} sem numeração em Ver episódios avulsos.";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!Current()) return;
            string reason = ex is Microsoft.Data.Sqlite.SqliteException { SqliteErrorCode: 5 or 6 }
                ? "A biblioteca local está ocupada." : "Não foi possível ler a biblioteca local.";
            Results.Text = retained ? "Exibindo a última página carregada" : "Biblioteca indisponível";
            SeriesHint.Text = reason + (retained ? " Os títulos desta página foram mantidos." : " Sua lista não foi apagada.");
            GalleryRetry.Visibility = Visibility.Visible;
            LoadArtwork.IsEnabled = retained;
            if (retained) SchedulePosterScan();
        }
        finally
        {
            if (Current())
            {
                GalleryLoading.Visibility = Visibility.Collapsed;
                SeriesPrev.IsEnabled = offset > 0;
                SeriesNext.IsEnabled = _galleryMore;
            }
        }
    }

    async void OnGalleryFavorite(object sender, RoutedEventArgs e)
    {
        if (_saving || IsWatching || sender is not Button { DataContext: VodCard card } button) return;
        var store = _store;
        var seq = _seq;
        button.IsEnabled = false;
        try
        {
            bool desired = !card.IsFavorite;
            bool saved = await Task.Run(() =>
            {
                if (card.Movie is { } movie) { store.ToggleFavorite(movie.Key); return true; }
                return card.Series is { } title && store.SetSeriesFavorite(title, desired);
            });
            if (seq != _seq || !ReferenceEquals(store, _store)) return;
            if (saved)
            {
                card.IsFavorite = desired;
                if (OnlyFavorites.IsChecked == true) { _galleryOffset = 0; Refresh(); }
                else Status.Text = desired ? "Adicionado aos favoritos." : "Removido dos favoritos.";
            }
            else Status.Text = "O título não está mais disponível.";
        }
        catch (Exception) { if (seq == _seq) Status.Text = "Não foi possível atualizar o favorito."; }
        finally { button.IsEnabled = true; }
    }

    void OnGalleryDetails(object sender, RoutedEventArgs e)
    {
        if (_saving || IsWatching || sender is not Button { DataContext: VodCard card }) return;
        OpenDetailsPage(card, sender as Button);
    }

    void OnOpenSeries(object sender, RoutedEventArgs e)
    {
        if (IsWatching || _saving || sender is not Button { DataContext: VodCard card }) return;
        if (card.Series is not null || card.Movie?.Kind is MediaKind.Movie or MediaKind.Series) { OpenDetailsPage(card, sender as Button); return; }
        if (card.Movie is { } row) { Play(row); Refresh(); }
    }

    CancellationTokenSource? _artworkCancellation;

    void CancelArtwork()
    {
        CancelHomeArtwork();
        CancelViewportArtwork();
        _artworkCancellation?.Cancel();
        _artworkCancellation = null;
    }

    async void OnLoadArtwork(object sender, RoutedEventArgs e)
    {
        if (_artworkCancellation is not null || _galleryCards is not { } cards) return;
        int seq = _seq;
        var store = _store;
        if (!_performance.AutomaticArtwork && MessageBox.Show(this, "As imagens fornecidas pela lista serão solicitadas aos respectivos servidores e as miniaturas ficarão no cache local. HTTP só será usado se habilitado nas configurações. Nenhuma busca externa. Continuar?",
            "Carregar capas", MessageBoxButton.YesNo, MessageBoxImage.Information, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        if (seq != _seq || !ReferenceEquals(cards, _galleryCards)) return;
        PosterLoader.ClearFailures();
        XtreamApiSource.ClearMovieInfoFailures();
        await LoadGalleryArtwork(cards, store, seq, allowNetwork: true);
    }

    async Task LoadGalleryArtwork(List<VodCard> cards, ChannelStore store, int seq, bool allowNetwork)
    {
        CancelArtwork();
        using var cancellation = new CancellationTokenSource();
        _artworkCancellation = cancellation;
        LoadArtwork.IsEnabled = false;
        LoadArtwork.Content = allowNetwork ? "Carregando…" : "Consultando cache…";
        try
        {
            var mode = _performance;
            int loaded = 0;
            // O modo econômico usa uma solicitação por vez e miniaturas menores.
            for (int i = 0; i < cards.Count; i += mode.ArtworkConcurrency)
            {
                var batch = cards.Skip(i).Take(mode.ArtworkConcurrency).ToArray();
                var images = await Task.WhenAll(batch.Select(card => Task.Run(async () =>
                {
                    return card.Artwork ?? await LoadCardArtwork(store,card,mode,allowNetwork,cancellation.Token).ConfigureAwait(false);
                }, cancellation.Token)));
                if (seq != _seq || cancellation.IsCancellationRequested) return;
                for (int j = 0; j < batch.Length; j++)
                {
                    if (images[j] is not null) batch[j].Artwork = images[j];
                    if (batch[j].Artwork is not null) loaded++;
                }
                LoadArtwork.Content = $"{Math.Min(i + batch.Length, cards.Count)}/{cards.Count} consultadas";
            }
            LoadArtwork.Content = loaded == cards.Count ? "Capas carregadas" :
                allowNetwork && loaded == 0 ? "Nenhuma capa disponível · tentar" :
                $"Carregar capas ({loaded}/{cards.Count})";
        }
        catch (OperationCanceledException) { }
        catch (Exception)
        {
            if (seq == _seq) LoadArtwork.Content = "Tentar capas novamente";
        }
        finally
        {
            if (ReferenceEquals(_artworkCancellation, cancellation))
            {
                _artworkCancellation = null;
                LoadArtwork.IsEnabled = true;
                SchedulePosterScan();
            }
        }
    }
}

public sealed class VodCard : INotifyPropertyChanged
{
    public ChannelRow? Movie { get; }
    public SeriesTitle? Series { get; }
    public VodCard(ChannelRow movie) { Movie = movie; _favorite = movie.Favorite; }
    public VodCard(SeriesTitle series) { Series = series; _favorite = series.Favorite; }
    bool _favorite;
    public bool IsFavorite
    {
        get => _favorite;
        set
        {
            _favorite = value;
            PropertyChanged?.Invoke(this, new(nameof(IsFavorite)));
            PropertyChanged?.Invoke(this, new(nameof(FavoriteGlyph)));
            PropertyChanged?.Invoke(this, new(nameof(FavoriteAction)));
            PropertyChanged?.Invoke(this, new(nameof(Detail)));
        }
    }
    public string FavoriteGlyph => IsFavorite ? "★" : "☆";
    public string FavoriteAction => IsFavorite ? "Remover dos favoritos" : "Adicionar aos favoritos";
    // Logos de canais têm formato livre: respiro evita que encostem nas bordas do cartão.
    public Thickness ArtworkMargin => new(Movie?.Kind == MediaKind.Live ? 14 : 0);
    public string Title => Movie?.Name ?? Series?.Title ?? "";
    public string Group => Movie?.Group ?? Series?.Group ?? "";
    public string KindLabel => Movie?.Kind switch { MediaKind.Live => "TV AO VIVO", MediaKind.Series => "EPISÓDIO", MediaKind.Unknown => "VÍDEO", _ => Movie is null ? "SÉRIE" : "FILME" };
    public double ProgressFraction => Movie?.Progress?.Fraction ?? 0;
    public string Detail => Series is { } s ? (s.Episodes == 0 ? "Consultar episódios" : $"{s.Seasons} temp. · {s.Episodes} ep.") :
        Movie?.Progress is { } progress ? $"Continuar · {progress.TimeLabel}" : IsFavorite ? "Favorito · Assistir" : "Assistir";
    ImageSource? _artwork;
    public ImageSource? Artwork
    {
        get => _artwork;
        set { _artwork = value; PropertyChanged?.Invoke(this, new(nameof(Artwork))); }
    }
    public event PropertyChangedEventHandler? PropertyChanged;
}
