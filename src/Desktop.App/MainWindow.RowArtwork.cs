using System.Windows;
using System.Windows.Controls;
using Infrastructure;
using Core.Domain;

namespace Desktop.App;

public partial class MainWindow
{
    readonly HashSet<Image> _rowImages = [];
    readonly HashSet<Image> _rowAttempted = [];

    void OnRowArtworkLoaded(object sender,RoutedEventArgs e)
    {
        _rowImages.Add((Image)sender);
        SchedulePosterScan();
    }
    void OnRowArtworkChanged(object sender,DependencyPropertyChangedEventArgs e)
    {
        var image = (Image)sender;
        CancelRowArtwork(image, true);
        _rowAttempted.Remove(image);
        ResetArtworkRetry(image);
        if (image.IsLoaded) SchedulePosterScan();
    }
    void OnRowArtworkVisible(object sender,DependencyPropertyChangedEventArgs e) => SchedulePosterScan();
    void OnRowArtworkUnloaded(object sender,RoutedEventArgs e)
    {
        var image = (Image)sender;
        CancelRowArtwork(image, true);
        _rowImages.Remove(image);
        _rowAttempted.Remove(image);
        ResetArtworkRetry(image);
    }

    static void CancelRowArtwork(Image image, bool clear = false)
    {
        if (image.Tag is CancellationTokenSource old) old.Cancel();
        image.Tag = null;
        if (clear) image.Source = null;
    }

    void CancelRowViewport()
    {
        foreach (var image in _rowImages) CancelRowArtwork(image, true);
        _rowAttempted.Clear();
    }

    // Compartilha o orçamento do viewport com os pôsteres; não consulta linhas fora da tela.
    int ScanRowViewport(int available)
    {
        var visible = new List<Image>();
        foreach (var image in _rowImages)
        {
            if (InViewport(image)) visible.Add(image);
            else
            {
                CancelRowArtwork(image);
                _rowAttempted.Remove(image);
                ResetArtworkRetry(image);
            }
        }
        available -= visible.Count(i => i.Tag is CancellationTokenSource);
        if (available <= 0) return available;
        foreach (var image in visible)
        {
            if (image.Tag is not null || image.Source is not null ||
                image.DataContext is not ChannelRow row || !_rowAttempted.Add(image)) continue;
            LoadRowArtwork(image, row);
            if (--available == 0) break;
        }
        return available;
    }

    async void LoadRowArtwork(Image image, ChannelRow row)
    {
        var store = _store;
        var seq = _seq;
        var mode = _performance;
        var priority = Query.Text.Length>0 ? ArtworkPriority.Search : ArtworkPriority.Visible;
        using var cancellation = new CancellationTokenSource();
        image.Tag = cancellation;
        try
        {
            var artwork = await Task.Run(() => LoadCardArtwork(store,new VodCard(row),mode,mode.AutomaticArtwork,
                cancellation.Token,160,priority),cancellation.Token);
            if (!cancellation.IsCancellationRequested && ReferenceEquals(image.Tag,cancellation) &&
                seq == _seq && ReferenceEquals(store,_store) && ReferenceEquals(image.DataContext,row) &&
                WindowState != WindowState.Minimized && InViewport(image))
            {
                image.Source = artwork;
                if (artwork is null) QueueArtworkRetry(image);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception)
        {
            PosterLoader.RecordPipelineFailure();
            if (ReferenceEquals(image.Tag,cancellation) && !cancellation.IsCancellationRequested && InViewport(image)) QueueArtworkRetry(image);
        }
        finally
        {
            if (ReferenceEquals(image.Tag,cancellation))
            {
                image.Tag = null;
                if (cancellation.IsCancellationRequested || !InViewport(image)) _rowAttempted.Remove(image);
                if (IsLoaded) SchedulePosterScan();
            }
        }
    }
}
