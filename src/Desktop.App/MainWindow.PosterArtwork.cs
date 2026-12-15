using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Core.Domain;
using Infrastructure;

namespace Desktop.App;

public partial class MainWindow
{
    readonly HashSet<Image> _posterImages = [];
    readonly HashSet<Image> _posterAttempted = [];
    readonly DispatcherTimer _posterScan = new() { Interval = TimeSpan.FromMilliseconds(80) };

    void SchedulePosterScan()
    {
        if (!_posterScan.IsEnabled) _posterScan.Start();
    }
    void OnArtworkScrollChanged(object sender, ScrollChangedEventArgs e) => SchedulePosterScan();
    void OnPosterArtworkLoaded(object sender, RoutedEventArgs e)
    {
        _posterImages.Add((Image)sender);
        SchedulePosterScan();
    }
    void OnPosterArtworkChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        var image = (Image)sender;
        CancelPosterArtwork(image);
        _posterAttempted.Remove(image);
        if (image.IsLoaded) SchedulePosterScan();
    }
    void OnPosterArtworkVisible(object sender, DependencyPropertyChangedEventArgs e) => SchedulePosterScan();
    void OnPosterArtworkUnloaded(object sender, RoutedEventArgs e)
    {
        var image = (Image)sender;
        CancelPosterArtwork(image);
        _posterImages.Remove(image);
        _posterAttempted.Remove(image);
    }

    static void CancelPosterArtwork(Image image)
    {
        if (image.Tag is CancellationTokenSource old) old.Cancel();
        image.Tag = null;
    }

    void CancelViewportArtwork()
    {
        _posterScan.Stop();
        foreach (var image in _posterImages) CancelPosterArtwork(image);
        _posterAttempted.Clear();
    }

    static bool InViewport(Image image)
    {
        if (!image.IsLoaded || !image.IsVisible || image.ActualWidth <= 0 || image.ActualHeight <= 0) return false;
        try
        {
            for (DependencyObject? parent = VisualTreeHelper.GetParent(image); parent is not null;
                 parent = VisualTreeHelper.GetParent(parent))
            {
                if (parent is not ScrollContentPresenter && parent is not Window) continue;
                var viewport = (FrameworkElement)parent;
                var bounds = image.TransformToAncestor(viewport).TransformBounds(new Rect(image.RenderSize));
                if (!ArtworkViewport.Intersects(bounds.X,bounds.Y,bounds.Width,bounds.Height,
                    viewport.ActualWidth,viewport.ActualHeight)) return false;
            }
            return true;
        }
        catch (InvalidOperationException) { return false; }
    }

    void ScanPosterViewport()
    {
        _posterScan.Stop();
        if (!IsLoaded || _saving || _artworkCancellation is not null) return;
        var visible = new List<Image>();
        foreach (var image in _posterImages)
        {
            if (InViewport(image)) visible.Add(image);
            else
            {
                CancelPosterArtwork(image);
                _posterAttempted.Remove(image);
            }
        }
        int available = _performance.ArtworkConcurrency - visible.Count(i => i.Tag is CancellationTokenSource);
        if (available <= 0) return;
        foreach (var image in visible)
        {
            if (image.Tag is not null || image.DataContext is not VodCard card || card.Artwork is not null ||
                !_posterAttempted.Add(image)) continue;
            LoadPosterArtwork(image,card);
            if (--available == 0) break;
        }
    }

    async void LoadPosterArtwork(Image image,VodCard card)
    {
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
                InViewport(image) && card.Artwork is null)
                card.Artwork = artwork;
        }
        catch (OperationCanceledException) { }
        catch (Exception) { }
        finally
        {
            if (ReferenceEquals(image.Tag,cancellation))
            {
                image.Tag = null;
                if (!InViewport(image)) _posterAttempted.Remove(image);
                if (IsLoaded) SchedulePosterScan();
            }
        }
    }
}
