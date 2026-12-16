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
        PauseHeroArtwork();
        _heroCard = null;
    }

    void PauseHeroArtwork()
    {
        _homeArtworkCancellation?.Cancel();
        _homeArtworkCancellation = null;
    }

    bool HomeCurrent(ChannelStore store, int seq) =>
        IsLoaded && seq == _seq && ReferenceEquals(store, _store) && Home.Visibility == Visibility.Visible;

    async Task PopulateHomeShelves(ChannelStore store, int seq, CancellationToken token)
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
            Add("Minha lista", "favorites", ShelfSelection.Merge(
                store.Search("", "", true, 12, token: token).Select(row => new VodCard(row)),
                store.ReadSeries("", "", favorites: true, token: token).Titles.Select(title => new VodCard(title)),12));
            Add("Filmes da biblioteca", "movies", store.Search("", "", false, 12, kind: MediaKind.Movie, token: token).Select(row => new VodCard(row)));
            Add("Séries da biblioteca", "series", store.ReadSeries("", "", token: token).Titles.Select(title => new VodCard(title)));
            Add("TV ao vivo", "live", store.Search("", "", false, 12, kind: MediaKind.Live, token: token).Select(row => new VodCard(row)));
            Add("Assistidos recentemente", "recent", store.Search("", "", false, 12, recents: true, token: token).Select(row => new VodCard(row)));
            var featured = last ?? shelves.SelectMany(s => s.Cards).Select(c => c.Movie)
                .FirstOrDefault(row => row is not null && row.Kind == MediaKind.Movie);
            return (Shelves: shelves, Featured: featured, Details: featured is null ? null : store.ReadDetails(featured));
        }, token);
        if (!HomeCurrent(store, seq)) return;
        HomeShelves.ItemsSource = data.Shelves;
        _ = Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,new Action(SchedulePosterScan));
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

        // A capa do destaque tem prioridade; prateleiras usam apenas o viewport.
        await LoadHeroArtwork(store, seq);
    }

    async Task LoadHeroArtwork(ChannelStore store, int seq)
    {
        if (!HomeCurrent(store, seq) || WindowState == WindowState.Minimized ||
            _homeArtworkCancellation is not null || _heroCard is not { Artwork: null } hero) return;
        using var cancellation = new CancellationTokenSource();
        _homeArtworkCancellation = cancellation;
        var mode = _performance;
        try
        {
            var image = await Task.Run(async () =>
            {
                return await LoadCardArtwork(store,hero,mode,mode.AutomaticArtwork,cancellation.Token,priority:ArtworkPriority.Selected).ConfigureAwait(false);
            },cancellation.Token);
            if (!cancellation.IsCancellationRequested && HomeCurrent(store,seq) && WindowState != WindowState.Minimized && ReferenceEquals(_heroCard,hero))
            {
                hero.Artwork = image;
                HeroArtwork.Source = image;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception) { }
        finally
        {
            if (ReferenceEquals(_homeArtworkCancellation,cancellation)) _homeArtworkCancellation = null;
        }
    }

    void OnHeroDetails(object sender, RoutedEventArgs e)
    {
        if (_heroCard is { } card) OpenDetailsPage(card);
    }

    void OnHomeCategory(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: string group }) return;
        ResetFilters();
        _ready = false;
        Groups.SelectedItem = group;
        _ready = true;
        Refresh();
    }

    void OnFavoriteKind(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string kind }) return;
        ResetFilters(kind);
        OnlyFavorites.IsChecked = true;
        Refresh();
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
