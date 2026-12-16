using System.Windows;
using System.Windows.Threading;

namespace Desktop.App;

public partial class MainWindow
{
    readonly DispatcherTimer _seriesSyncTimer = new();
    CancellationTokenSource? _seriesSyncCancellation;
    bool _seriesSyncEnabled;

    void StartSeriesSync()
    {
        if (_seriesSyncEnabled) return;
        _seriesSyncEnabled = true;
        _seriesSyncTimer.Tick += SeriesSyncTick;
        Query.TextChanged += OnSeriesPriorityChanged;
        Catalogs.SelectionChanged += OnSeriesPriorityChanged;
        Editor.IsVisibleChanged += OnSeriesVisibilityChanged;
        PlayerPane.IsVisibleChanged += OnSeriesVisibilityChanged;
        DetailsPage.IsVisibleChanged += OnSeriesVisibilityChanged;
        ScheduleSeriesSync(2000);
    }

    void StopSeriesSync()
    {
        _seriesSyncEnabled = false;
        _seriesSyncTimer.Stop();
        _seriesSyncTimer.Tick -= SeriesSyncTick;
        Query.TextChanged -= OnSeriesPriorityChanged;
        Catalogs.SelectionChanged -= OnSeriesPriorityChanged;
        Editor.IsVisibleChanged -= OnSeriesVisibilityChanged;
        PlayerPane.IsVisibleChanged -= OnSeriesVisibilityChanged;
        DetailsPage.IsVisibleChanged -= OnSeriesVisibilityChanged;
        _seriesSyncCancellation?.Cancel();
    }

    void OnSeriesPriorityChanged(object sender, RoutedEventArgs args) => ResetSeriesSync();
    void OnSeriesVisibilityChanged(object sender, DependencyPropertyChangedEventArgs args) => ResetSeriesSync();

    void ResetSeriesSync()
    {
        _seriesSyncCancellation?.Cancel();
        ScheduleSeriesSync(400);
    }

    void ScheduleSeriesSync(int delayMs)
    {
        _seriesSyncTimer.Stop();
        if (!_seriesSyncEnabled || IsWatching || DetailsPage.IsVisible || WindowState==WindowState.Minimized || Editor.Visibility == Visibility.Visible) return;
        _seriesSyncTimer.Interval = TimeSpan.FromMilliseconds(delayMs);
        _seriesSyncTimer.Start();
    }

    async void SeriesSyncTick(object? sender, EventArgs e)
    {
        _seriesSyncTimer.Stop();
        if (!_seriesSyncEnabled || _seriesSyncCancellation is not null) return;
        if (_saving || IsWatching || DetailsPage.IsVisible || WindowState==WindowState.Minimized || Editor.Visibility == Visibility.Visible)
        {
            ScheduleSeriesSync(2000);
            return;
        }
        using var ct = new CancellationTokenSource();
        _seriesSyncCancellation = ct;
        int delay = 2000;
        try
        {
            bool loaded = await _store.SyncNextSeriesAsync(Query.Text, ct.Token,matchingOnly:!string.IsNullOrWhiteSpace(Query.Text));
            // Evita reabrir o SQLite a cada dois segundos em listas sem pendências.
            delay = !loaded ? 30000 : _performance.Economy ? 2000 : 500;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception) { /* O atraso para repetir a consulta é persistido no banco. */ }
        finally
        {
            _seriesSyncCancellation = null;
            if (!_seriesSyncTimer.IsEnabled) ScheduleSeriesSync(ct.IsCancellationRequested ? 400 : delay);
        }
    }
}
