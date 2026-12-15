using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Core.Domain;
using Infrastructure;

namespace Desktop.App;

public sealed record CinemaShelf(string Title, string Filter, IReadOnlyList<VodCard> Cards);

public partial class MainWindow
{
    CancellationTokenSource? _homeArtworkCancellation;
    VodCard? _heroCard;

    void CancelHomeArtwork()
    {
        _homeArtworkCancellation?.Cancel();
        _homeArtworkCancellation = null;
        _heroCard = null;
    }

    bool HomeCurrent(ChannelStore store, int seq) =>
        IsLoaded && seq == _seq && ReferenceEquals(store, _store) && Home.Visibility == Visibility.Visible;

    async Task PopulateHomeShelves(ChannelStore store, int seq)
    {
        var last = _lastPlayed;
        var data = await Task.Run(() =>
        {
            List<CinemaShelf> shelves = [];
            void Add(string title, string filter, IEnumerable<VodCard> cards)
            {
                var list = cards.Take(12).ToArray();
                if (list.Length > 0) shelves.Add(new(title, filter, list));
            }
            Add("Minha lista", "favorites", store.Search("", "", true, 12).Select(row => new VodCard(row)));
            Add("Séries favoritas", "series", store.ReadSeries("", "", favorites: true).Titles.Select(title => new VodCard(title)));
            Add("Filmes da biblioteca", "movies", store.Search("", "", false, 12, kind: MediaKind.Movie).Select(row => new VodCard(row)));
            Add("Séries da biblioteca", "series", store.ReadSeries("", "").Titles.Select(title => new VodCard(title)));
            Add("TV ao vivo", "live", store.Search("", "", false, 12, kind: MediaKind.Live).Select(row => new VodCard(row)));
            Add("Assistidos recentemente", "recent", store.Search("", "", false, 12, recents: true).Select(row => new VodCard(row)));
            var featured = last ?? shelves.SelectMany(s => s.Cards).Select(c => c.Movie)
                .FirstOrDefault(row => row is not null && row.Kind == MediaKind.Movie);
            return (Shelves: shelves, Featured: featured, Details: featured is null ? null : store.ReadDetails(featured));
        });
        if (!HomeCurrent(store, seq)) return;
        HomeShelves.ItemsSource = data.Shelves;
        if (data.Featured is { } featured)
        {
            _heroCard = new VodCard(featured);
            _lastPlayed = featured;
            HeroTitle.Text = featured.Name;
            HeroLabel.Text = featured.Progress is not null ? "CONTINUAR ASSISTINDO" : last is null ? "DA SUA BIBLIOTECA" : "ÚLTIMO ACESSO";
            WatchLast.Content = featured.Progress is not null ? "▶  Continuar" : "▶  Assistir";
            WatchLast.Visibility = Visibility.Visible;
            HeroDetails.Visibility = featured.Kind == MediaKind.Movie ? Visibility.Visible : Visibility.Collapsed;
            if (data.Details is { } details && details.Metadata.Synopsis.Length > 0)
                HeroBody.Text = details.Metadata.Synopsis.Length > 220 ? details.Metadata.Synopsis[..220] + "…" : details.Metadata.Synopsis;
            else if (last is null) HeroBody.Text = featured.Group;
        }

        using var cancellation = new CancellationTokenSource();
        _homeArtworkCancellation = cancellation;
        var mode = _performance;
        try
        {
            var cards = data.Shelves.SelectMany(s => s.Cards).ToList();
            if (_heroCard is { } hero) cards.Insert(0, hero);
            // Limitar a carga inicial; o restante fica disponível nas galerias paginadas.
            foreach (var batch in cards.Take(mode.Economy ? 18 : 36).Chunk(mode.ArtworkConcurrency))
            {
                var images = await Task.WhenAll(batch.Select(card => Task.Run(async () =>
                {
                    try
                    {
                        var address = card.Movie is { } movie ? store.ArtworkFor(movie) :
                            card.Series is { } series ? store.ArtworkFor(series) : null;
                        return await PosterLoader.LoadAsync(address, cancellation.Token,
                            mode.ArtworkMaxDimension, mode.AutomaticArtwork).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception) { return null; }
                }, cancellation.Token)));
                if (cancellation.IsCancellationRequested || !HomeCurrent(store, seq)) return;
                for (int i = 0; i < batch.Length; i++)
                {
                    batch[i].Artwork = images[i];
                    if (ReferenceEquals(batch[i], _heroCard)) HeroArtwork.Source = images[i];
                }
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            if (ReferenceEquals(_homeArtworkCancellation, cancellation)) _homeArtworkCancellation = null;
        }
    }

    void OnHeroDetails(object sender, RoutedEventArgs e)
    {
        if (_heroCard is null || sender is not Button button) return;
        button.DataContext = _heroCard;
        OnGalleryDetails(button, e);
    }

    void OnHomeShelfAll(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: CinemaShelf shelf }) return;
        ResetFilters(shelf.Filter);
        if (shelf.Title == "Séries favoritas") OnlyFavorites.IsChecked = true;
        Refresh();
    }

    void OnShelfScroll(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.Parent is not DockPanel panel) return;
        var scroll = panel.Children.OfType<ScrollViewer>().FirstOrDefault();
        if (scroll is null) return;
        scroll.ScrollToHorizontalOffset(scroll.HorizontalOffset +
            (button.Tag as string == "-1" ? -1 : 1) * Math.Max(142, scroll.ViewportWidth - 30));
    }
}
