using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Core.Domain;
using Infrastructure;

namespace Desktop.App;

public partial class MainWindow
{
    CancellationTokenSource? _epgCancellation;
    readonly DispatcherTimer _epgTimer = new() { Interval = TimeSpan.FromMinutes(1) };
    DateTimeOffset _nextEpgCheck = DateTimeOffset.MinValue;
    bool _epgDialog;
    readonly DispatcherTimer _playbackEpgTimer = new() { Interval = TimeSpan.FromSeconds(30) };
    int _playbackEpgSequence;
    bool _playbackEpgBusy;

    void StartPlaybackEpg(ChannelRow row)
    {
        StopPlaybackEpg();
        if (row.Kind != MediaKind.Live) return;
        PlaybackEpgPanel.Visibility = Visibility.Visible;
        PlaybackEpgText.Text = "Consultando programação…";
        _playbackEpgTimer.Start();
        UpdatePlaybackEpg();
    }
    void StopPlaybackEpg()
    {
        ++_playbackEpgSequence;
        _playbackEpgBusy = false;
        _playbackEpgTimer.Stop();
        PlaybackEpgPanel.Visibility = Visibility.Collapsed;
        PlaybackEpgText.Text = "";
    }
    async void UpdatePlaybackEpg()
    {
        if (_playbackEpgBusy || !IsWatching || _playingRow is not { Kind: MediaKind.Live } row) return;
        var store = _store; int seq = _playbackEpgSequence;
        _playbackEpgBusy = true;
        try
        {
            var lookup = await Task.Run(() => store.LookupEpg(row.TvgId,row.Name,DateTimeOffset.UtcNow));
            if (seq != _playbackEpgSequence || !IsLoaded || !IsWatching || !ReferenceEquals(store,_store)) return;
            PlaybackEpgText.Text = !lookup.HasGuide ? "Nenhum guia nesta lista. Use Importar EPG para adicionar um XMLTV." :
                lookup.Match.Status == EpgMatchStatus.Matched ?
                "Agora: " + EpgTitles(lookup.Schedule.Current) + "\nA seguir: " + EpgTitles(lookup.Schedule.Next) :
                lookup.Match.Status == EpgMatchStatus.Ambiguous ? "Mais de uma associação no guia. Confira os identificadores do XMLTV." : "Canal sem correspondência no guia. Confira o identificador ou nome no XMLTV.";
        }
        catch (Exception) { if (seq == _playbackEpgSequence) PlaybackEpgText.Text = "Programação indisponível."; }
        finally { if (seq == _playbackEpgSequence) _playbackEpgBusy = false; }
    }
    static string EpgTitles(IReadOnlyList<EpgProgramme> programmes) => programmes.Count == 0 ? "Sem informações" :
        string.Join(" / ",programmes.Take(3).Select(p=>p.Title)) + (programmes.Count > 3 ? " (+ outros)" : "");
    void OnPlayingEpg(object sender,RoutedEventArgs e)
    {
        if (_playingRow is not { Kind: MediaKind.Live } row || _epgCancellation is not null) return;
        _epgDialog = true;
        try { new EpgWindow(_store,row) { Owner = this }.ShowDialog(); }
        finally { _epgDialog = false; }
    }

    void StartEpgTimer()
    {
        _epgTimer.Tick += (_, _) => CheckEpg();
        _epgTimer.Start();
    }

    async void CheckEpg()
    {
        if (_epgCancellation is not null || _epgDialog || _saving || Editor.Visibility == Visibility.Visible
            || !IsLoaded || DateTimeOffset.UtcNow < _nextEpgCheck) return;
        await RefreshSavedEpgAsync(false);
    }

    async Task RefreshSavedEpgAsync(bool manual)
    {
        if (_epgCancellation is not null) return;
        var store = _store;
        var now = DateTimeOffset.UtcNow;
        _nextEpgCheck = now.AddMinutes(30);
        using var cancellation = new CancellationTokenSource();
        _epgCancellation = cancellation;
        try
        {
            var saved = await Task.Run(() =>
            {
                store.PruneEpg(now);
                return store.ReadEpgSource();
            });
            if (saved is null || (!manual && !saved.IsDue(now)) || cancellation.IsCancellationRequested) return;
            if (IsLoaded && ReferenceEquals(store, _store))
            {
                EpgImport.Content = "Cancelar EPG";
                if (manual) Status.Text = "Atualizando programação…";
            }
            var fetch = await EpgSourceLoader.FetchAsync(saved.Subscription.Source, saved.Subscription.Validators, cancellation.Token);
            await Task.Run(() =>
            {
                var completed = DateTimeOffset.UtcNow;
                if (fetch.Guide is null) store.ConfirmEpgUnchanged(saved, fetch.Validators, completed, cancellation.Token);
                else store.ReplaceRemoteEpg(fetch, saved.Subscription.Source, true, completed, cancellation.Token, saved.Revision);
            });
            if (IsLoaded && ReferenceEquals(store, _store) && manual)
                Status.Text = fetch.Guide is null ? "Guia já atualizado." : "Programação atualizada.";
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception error)
        {
            if (IsLoaded && ReferenceEquals(store, _store) && manual)
                Status.Text = EpgSourceLoader.Describe(error) + " O guia não foi substituído; a lista de canais não mudou.";
        }
        finally
        {
            _epgCancellation = null;
            if (IsLoaded) EpgImport.Content = "Importar EPG";
        }
    }

    async void OnImportEpg(object sender, RoutedEventArgs e)
    {
        if (_epgCancellation is not null)
        {
            _epgCancellation.Cancel();
            return;
        }
        var store = _store;
        EpgSourceWindow picker;
        _epgDialog = true;
        try
        {
            picker = new EpgSourceWindow(store.HasSavedEpgSource()) { Owner = this };
            if (picker.ShowDialog() != true) return;
        }
        catch (Exception) { Status.Text = "Não foi possível abrir as configurações do EPG."; return; }
        finally { _epgDialog = false; }
        if (picker.ForgetSource)
        {
            try { store.ForgetEpgSource(); Status.Text = "Atualização automática desativada. Guia mantido."; }
            catch (Exception) { Status.Text = "Não foi possível remover a fonte salva."; }
            return;
        }
        if (picker.RefreshSource) { await RefreshSavedEpgAsync(true); return; }
        var source = picker.TakeSource();
        var remote = picker.Remote;
        var active = _active;
        if (MessageBox.Show(this, $"Substituir a programação EPG de “{ActiveName}” pela fonte escolhida? A lista de canais será mantida.",
            "Importar EPG", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;
        using var cancellation = new CancellationTokenSource();
        _epgCancellation = cancellation;
        EpgImport.Content = "Cancelar EPG";
        Status.Text = "Importando programação…";
        try
        {
            EpgImportResult result;
            if (remote)
            {
                var fetch = await EpgSourceLoader.FetchAsync(source, null, cancellation.Token);
                result = await Task.Run(() => store.ReplaceRemoteEpg(fetch, source, picker.RememberSource,
                    DateTimeOffset.UtcNow, cancellation.Token));
            }
            else
            {
                var guide = await EpgSourceLoader.LoadFileAsync(source, cancellation.Token);
                result = await Task.Run(() => store.ReplaceEpg(guide, DateTimeOffset.UtcNow, cancellation.Token));
            }
            _nextEpgCheck = DateTimeOffset.UtcNow.AddMinutes(30);
            if (!IsLoaded || _active != active || !ReferenceEquals(store, _store)) return;
            Status.Text = $"{result.Programmes:N0} programas importados.";
            MessageBox.Show(this, $"Canais no guia: {result.Channels:N0}\nProgramas: {result.Programmes:N0}\nRegistros inválidos: {result.Skipped:N0}\nFora do período: {result.OutsideWindow:N0}",
                "Guia importado", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            if (IsLoaded && ReferenceEquals(store, _store)) Status.Text = "Importação EPG cancelada.";
        }
        catch (Exception error)
        {
            if (IsLoaded && ReferenceEquals(store, _store))
                Status.Text = EpgSourceLoader.Describe(error) + " O guia não foi substituído; a lista de canais não mudou.";
        }
        finally
        {
            _epgCancellation = null;
            if (IsLoaded) EpgImport.Content = "Importar EPG";
        }
    }

    async void OnRefreshEpgQuick(object sender,RoutedEventArgs e)
    {
        if (_saving || _epgCancellation is not null || _epgDialog) return;
        try
        {
            if (!_store.HasSavedEpgSource()) { Status.Text="Nenhuma fonte EPG lembrada. Use Importar EPG."; return; }
            await RefreshSavedEpgAsync(true);
            if (IsWatching) UpdatePlaybackEpg();
        }
        catch (Exception) { Status.Text="Não foi possível atualizar o EPG. O guia anterior foi preservado."; }
    }

    void OnEpgInfo(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: ChannelRow row }) return;
        if (_epgCancellation is not null)
        {
            Status.Text = "Conclua ou cancele a importação do EPG antes de abrir a grade.";
            return;
        }
        new EpgWindow(_store, row) { Owner = this }.ShowDialog();
    }

    void OnEpgGrid(object sender, RoutedEventArgs e)
    {
        if (_epgCancellation is not null)
        {
            Status.Text = "Conclua ou cancele a importação EPG antes de abrir o guia.";
            return;
        }
        _epgDialog = true;
        var store = _store;
        try
        {
            var grid=new EpgGridWindow(store,ActiveName) { Owner=this };
            if(grid.ShowDialog()==true && grid.SelectedChannel is { } row && ReferenceEquals(store,_store))
            {
                var current=store.ReadDetails(row);
                if(current is not null && current.Channel.CanShowEpg) Play(current.Channel);
                else Status.Text="Canal não está mais disponível.";
            }
        }
        catch (Exception) { Status.Text="Não foi possível abrir o canal do guia."; }
        finally { _epgDialog = false; }
    }
}
