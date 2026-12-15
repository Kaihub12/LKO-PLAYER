using System.Windows;
using System.Windows.Threading;

namespace Desktop.App;

public partial class MainWindow
{
    readonly DispatcherTimer _seriesSyncTimer = new() { Interval=TimeSpan.FromSeconds(2) };
    CancellationTokenSource? _seriesSyncCancellation;
    void StartSeriesSync()
    {
        _seriesSyncTimer.Tick += SeriesSyncTick;
        _seriesSyncTimer.Start();
    }
    void StopSeriesSync()
    {
        _seriesSyncTimer.Stop();
        _seriesSyncCancellation?.Cancel();
    }
    async void SeriesSyncTick(object? sender,EventArgs e)
    {
        if(!IsLoaded || _saving || IsWatching || Editor.Visibility==Visibility.Visible ||
            _seriesSyncCancellation is not null) return;
        using var ct=new CancellationTokenSource();
        _seriesSyncCancellation=ct;
        var store=_store;
        // Durante reprodução ou troca de lista, cancelar cooperativamente a tarefa de fundo.
        var check=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(500) };
        check.Tick += (_,_) => { if(!IsLoaded || IsWatching || _saving || Editor.Visibility==Visibility.Visible || !ReferenceEquals(store,_store)) ct.Cancel(); };
        check.Start();
        try { await store.SyncNextSeriesAsync(Query.Text,ct.Token); }
        catch(Exception) { /* Erro isolado; retry persistente no banco, sem segredos no log. */ }
        finally { check.Stop(); if(ReferenceEquals(_seriesSyncCancellation,ct)) _seriesSyncCancellation=null; }
    }
}
