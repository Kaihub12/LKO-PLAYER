using System.Windows;
using System.Windows.Controls;
using Infrastructure;

namespace Desktop.App;

public partial class MainWindow
{
    void OnRowArtworkLoaded(object sender,RoutedEventArgs e) => LoadRowArtwork((Image)sender);
    void OnRowArtworkChanged(object sender,DependencyPropertyChangedEventArgs e) => LoadRowArtwork((Image)sender);
    void OnRowArtworkVisible(object sender,DependencyPropertyChangedEventArgs e) => LoadRowArtwork((Image)sender);
    void OnRowArtworkUnloaded(object sender,RoutedEventArgs e) => CancelRowArtwork((Image)sender);

    static void CancelRowArtwork(Image image)
    {
        if (image.Tag is CancellationTokenSource old) old.Cancel();
        image.Tag = null;
        image.Source = null;
    }

    async void LoadRowArtwork(Image image)
    {
        CancelRowArtwork(image);
        if (!image.IsLoaded || !image.IsVisible || image.DataContext is not ChannelRow row) return;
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
                var address = store.ArtworkFor(row);
                return await PosterLoader.LoadAsync(address,cancellation.Token,160,mode.AutomaticArtwork).ConfigureAwait(false);
            },cancellation.Token);
            if (!cancellation.IsCancellationRequested && ReferenceEquals(image.Tag,cancellation) &&
                seq == _seq && ReferenceEquals(store,_store) && ReferenceEquals(image.DataContext,row) && image.IsVisible)
                image.Source = artwork;
        }
        catch (OperationCanceledException) { }
        catch (Exception) { }
        finally { if (ReferenceEquals(image.Tag,cancellation)) image.Tag = null; }
    }
}
