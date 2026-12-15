using System.Windows;
using System.Windows.Controls;
using Infrastructure;

namespace Desktop.App;

public partial class MainWindow
{
    void OnPosterArtworkLoaded(object sender, RoutedEventArgs e) => LoadPosterArtwork((Image)sender);
    void OnPosterArtworkChanged(object sender, DependencyPropertyChangedEventArgs e) => LoadPosterArtwork((Image)sender);
    void OnPosterArtworkVisible(object sender, DependencyPropertyChangedEventArgs e) => LoadPosterArtwork((Image)sender);
    void OnPosterArtworkUnloaded(object sender, RoutedEventArgs e) => CancelPosterArtwork((Image)sender);

    static void CancelPosterArtwork(Image image)
    {
        if (image.Tag is CancellationTokenSource old) old.Cancel();
        image.Tag = null;
    }

    async void LoadPosterArtwork(Image image)
    {
        CancelPosterArtwork(image);
        if (!image.IsLoaded || !image.IsVisible || image.DataContext is not VodCard card || card.Artwork is not null) return;
        var store = _store;
        var seq = _seq;
        var mode = _performance;
        using var cancellation = new CancellationTokenSource();
        image.Tag = cancellation;
        try
        {
            var artwork = await Task.Run(async () =>
            {
                cancellation.Token.ThrowIfCancellationRequested();
                var address = card.Movie is { } row ? store.ArtworkFor(row) :
                    card.Series is { } title ? store.ArtworkFor(title) : null;
                return await PosterLoader.LoadAsync(address, cancellation.Token, mode.ArtworkMaxDimension,
                    mode.AutomaticArtwork).ConfigureAwait(false);
            }, cancellation.Token);
            if (!cancellation.IsCancellationRequested && ReferenceEquals(image.Tag, cancellation) &&
                seq == _seq && ReferenceEquals(store, _store) && ReferenceEquals(image.DataContext, card) &&
                image.IsVisible && card.Artwork is null)
                card.Artwork = artwork;
        }
        catch (OperationCanceledException) { }
        catch (Exception) { }
        finally { if (ReferenceEquals(image.Tag, cancellation)) image.Tag = null; }
    }
}
