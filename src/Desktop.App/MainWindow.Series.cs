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

    void ClearPosterGallery()
    {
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
        _galleryMore = false;
        SeriesPrev.IsEnabled = SeriesNext.IsEnabled = false;
        ClearPosterGallery();
        LoadArtwork.IsEnabled = false;
        LoadArtwork.Content = "Carregar capas";
        SeriesHint.Text = movies ? "Carregando filmes…" : "Carregando séries…";
        Results.Text = movies ? "Biblioteca de filmes" : "Biblioteca de séries";
        SeriesPageLabel.Text = "";
        try
        {
            List<VodCard> cards;
            long ungrouped = 0;
            bool more;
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
                var result = await Task.Run(() => store.ReadSeries(text, group, offset, favorites: fav, token: token), token);
                cards = result.Titles.Select(title => new VodCard(title)).ToList();
                more = result.HasMore;
                ungrouped = result.Ungrouped;
            }
            if (seq != _seq || !ReferenceEquals(store, _store)) return;
            SetPosterGallery(cards);
            _galleryMore = more;
            LoadArtwork.IsEnabled = cards.Count > 0;
            SeriesPageLabel.Text = $"Página {offset / ChannelStore.SeriesPageSize + 1:N0}";
            string kind = movies ? "Filmes" : "Séries";
            Results.Text = cards.Count == 0 ? "Nenhum conteúdo encontrado" :
                $"{kind} {offset + 1:N0}–{offset + cards.Count:N0}";
            SeriesHint.Text = (cards.Count == 0 ? "Tente outra busca ou consulte episódios avulsos." :
                movies ? "Escolha um filme para assistir." : fav ? "Suas séries favoritas. Use episódios avulsos para favoritos individuais." : "Escolha uma série para acessar suas temporadas.") +
                (ungrouped > 0 ? $" {ungrouped:N0} itens sem numeração reconhecida estão disponíveis em Ver episódios avulsos." : "");
            // Capas automáticas são consultadas pelos contêineres realizados da galeria.
            // O botão manual continua permitindo consultar a página inteira.
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception)
        {
            if (seq == _seq) SeriesHint.Text = "Não foi possível carregar os conteúdos.";
        }
        finally
        {
            if (seq == _seq)
            {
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
        if (card.Series is not null || card.Movie?.Kind == MediaKind.Movie) { OpenDetailsPage(card, sender as Button); return; }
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
