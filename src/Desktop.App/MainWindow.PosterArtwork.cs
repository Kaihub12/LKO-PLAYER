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
    readonly DispatcherTimer _artworkRetryTimer = new() { Interval = TimeSpan.FromSeconds(60) };
    readonly HashSet<Image> _artworkRetried = [];
    readonly HashSet<Image> _artworkRetryPending = [];

    void ResetArtworkRetry(Image image)
    {
        _artworkRetried.Remove(image);
        _artworkRetryPending.Remove(image);
    }

    void QueueArtworkRetry(Image image)
    {
        if (!_performance.AutomaticArtwork || !_artworkRetried.Add(image)) return;
        _artworkRetryPending.Add(image);
        if (!_artworkRetryTimer.IsEnabled) _artworkRetryTimer.Start();
    }

    void RetryVisibleArtwork()
    {
        _artworkRetryTimer.Stop();
        foreach (var image in _artworkRetryPending)
        {
            _posterAttempted.Remove(image);
            _rowAttempted.Remove(image);
        }
        _artworkRetryPending.Clear();
        SchedulePosterScan();
    }

    void SchedulePosterScan()
    {
        if (WindowState != WindowState.Minimized && !_posterScan.IsEnabled) _posterScan.Start();
    }
    void OnArtworkScrollChanged(object sender, ScrollChangedEventArgs e) => SchedulePosterScan();
    void OnArtworkSizeChanged(object sender, SizeChangedEventArgs e) => SchedulePosterScan();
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
        ResetArtworkRetry(image);
        if (image.IsLoaded) SchedulePosterScan();
    }
    void OnPosterArtworkVisible(object sender, DependencyPropertyChangedEventArgs e) => SchedulePosterScan();
    void OnPosterArtworkUnloaded(object sender, RoutedEventArgs e)
    {
        var image = (Image)sender;
        CancelPosterArtwork(image);
        _posterImages.Remove(image);
        _posterAttempted.Remove(image);
        ResetArtworkRetry(image);
    }

    static void CancelPosterArtwork(Image image)
    {
        if (image.Tag is CancellationTokenSource old) old.Cancel();
        image.Tag = null;
    }

    void CancelViewportArtwork()
    {
        _posterScan.Stop();
        _artworkRetryTimer.Stop();
        _artworkRetryPending.Clear();
        _artworkRetried.Clear();
        foreach (var image in _posterImages) CancelPosterArtwork(image);
        _posterAttempted.Clear();
        CancelRowViewport();
    }

    // O Image ainda sem Source pode medir zero. A área do cartão/logo já
    // existe: é ela que determina se vale consultar a capa, não o bitmap.
    internal static bool InViewport(Image image, double prefetch = 0)
    {
        if (!image.IsLoaded || !image.IsVisible) return false;
        try
        {
            FrameworkElement? anchor = VisualTreeHelper.GetParent(image) as FrameworkElement;
            if (anchor is null || !anchor.IsVisible || anchor.ActualWidth <= 0 || anchor.ActualHeight <= 0)
                return false;
            for (DependencyObject? parent = VisualTreeHelper.GetParent(anchor); parent is not null;
                 parent = VisualTreeHelper.GetParent(parent))
            {
                if (parent is not ScrollContentPresenter && parent is not Window) continue;
                var viewport = (FrameworkElement)parent;
                var bounds = anchor.TransformToAncestor(viewport).TransformBounds(new Rect(anchor.RenderSize));
                if (viewport.ActualWidth <= 0 || viewport.ActualHeight <= 0) return false;
                // Uma pequena margem antecipa a próxima fileira ao rolar, sem
                // carregar o catálogo inteiro. O próprio cartão continua sendo a âncora.
                if (!ArtworkViewport.Intersects(bounds.X+prefetch,bounds.Y+prefetch,bounds.Width,bounds.Height,
                    viewport.ActualWidth+2*prefetch,viewport.ActualHeight+2*prefetch)) return false;
            }
            return true;
        }
        catch (InvalidOperationException) { return false; }
        catch (ArgumentException) { return false; }
    }

    void ScanPosterViewport()
    {
        _posterScan.Stop();
        if (!IsLoaded || WindowState == WindowState.Minimized) return;
        if (_saving || _artworkCancellation is not null) { SchedulePosterScan(); return; }
        var visible = new List<Image>();
        foreach (var image in _posterImages.ToArray())
        {
            if (InViewport(image,160)) visible.Add(image);
            else
            {
                CancelPosterArtwork(image);
                _posterAttempted.Remove(image);
                ResetArtworkRetry(image);
            }
        }
        // Primeiro os cartões realmente visíveis; depois a pequena área de antecipação.
        visible = visible.OrderByDescending(image => InViewport(image)).ToList();
        int available = _performance.ArtworkConcurrency - visible.Count(i => i.Tag is CancellationTokenSource);
        available = ScanRowViewport(available);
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
        var priority = InViewport(image) ? (Query.Text.Length>0 ? ArtworkPriority.Search : ArtworkPriority.Visible) : ArtworkPriority.Prefetch;
        using var cancellation = new CancellationTokenSource();
        image.Tag = cancellation;
        try
        {
            var artwork = await Task.Run(async () =>
            {
                cancellation.Token.ThrowIfCancellationRequested();
                return await LoadCardArtwork(store,card,mode,mode.AutomaticArtwork,cancellation.Token,priority:priority).ConfigureAwait(false);
            }, cancellation.Token);
            if (!cancellation.IsCancellationRequested && ReferenceEquals(image.Tag, cancellation) &&
                seq == _seq && ReferenceEquals(store, _store) && ReferenceEquals(image.DataContext, card) &&
                InViewport(image,160) && card.Artwork is null)
            {
                card.Artwork = artwork;
                if (artwork is null) QueueArtworkRetry(image);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception)
        {
            PosterLoader.RecordPipelineFailure();
            if (ReferenceEquals(image.Tag,cancellation) && !cancellation.IsCancellationRequested && InViewport(image,160)) QueueArtworkRetry(image);
        }
        finally
        {
            if (ReferenceEquals(image.Tag,cancellation))
            {
                image.Tag = null;
                if (cancellation.IsCancellationRequested || !InViewport(image,160)) _posterAttempted.Remove(image);
                if (IsLoaded) SchedulePosterScan();
            }
        }
    }
}
