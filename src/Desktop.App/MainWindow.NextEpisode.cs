using System.Windows;
using Core.Domain;
using Infrastructure;

namespace Desktop.App;

public partial class MainWindow
{
    ChannelRow? _playingRow, _nextEpisode;
    int _episodeLookup;

    void ResetNextEpisode()
    {
        ++_episodeLookup;
        _playingRow = _nextEpisode = null;
        NextEpisode.Visibility = Visibility.Collapsed;
        NextEpisode.ToolTip = null;
        NextEpisode.IsEnabled = false;
    }

    async void FindNextEpisode(ChannelRow row, ChannelStore store, int lookup)
    {
        if (row.Kind != MediaKind.Series) return;
        try
        {
            var next = await Task.Run(() => store.ReadNextEpisode(row));
            if (!IsLoaded || !IsWatching || lookup != _episodeLookup || !ReferenceEquals(store, _store)) return;
            _nextEpisode = next;
            NextEpisode.Visibility = next is null ? Visibility.Collapsed : Visibility.Visible;
            NextEpisode.IsEnabled = next is not null;
            NextEpisode.ToolTip = next?.Name;
        }
        catch (Exception) { /* A reprodução não depende da consulta de episódios. */ }
    }

    async void OnNextEpisode(object sender, RoutedEventArgs e)
    {
        if (!IsWatching || _playingRow is not { } row || _nextEpisode is null) return;
        int lookup = _episodeLookup;
        var store = _store;
        NextEpisode.IsEnabled = false;
        try
        {
            var next = await Task.Run(() => store.ReadNextEpisode(row));
            if (!IsLoaded || !IsWatching || lookup != _episodeLookup || !ReferenceEquals(store, _store)) return;
            if (next is null)
            {
                _nextEpisode = null;
                NextEpisode.Visibility = Visibility.Collapsed;
                Status.Text = "Próximo episódio indisponível.";
                return;
            }
            Play(next);
        }
        catch (Exception)
        {
            if (lookup == _episodeLookup) Status.Text = "Não foi possível abrir o próximo episódio.";
        }
        finally
        {
            if (lookup == _episodeLookup) NextEpisode.IsEnabled = _nextEpisode is not null;
        }
    }

    async void OfferNextAfterEnd(ChannelRow ended, ChannelStore store, int sequence)
    {
        try
        {
            var next = await Task.Run(() => store.ReadNextEpisode(ended));
            bool StillOnHome() => IsLoaded && !IsWatching && sequence == _seq &&
                ReferenceEquals(store, _store) && Editor.Visibility != Visibility.Visible && Home.Visibility == Visibility.Visible && !_saving;
            if (next is null || !StillOnHome()) return;
            if (_performance.AutoNextEpisode) { Play(next); return; }
            if (MessageBox.Show(this, $"Episódio concluído.\n\nAssistir agora: {next.Name}?",
                "Próximo episódio", MessageBoxButton.YesNo, MessageBoxImage.Question,
                MessageBoxResult.Yes) == MessageBoxResult.Yes && StillOnHome())
                Play(next);
        }
        catch (Exception) { /* Manter a biblioteca acessível se a consulta falhar. */ }
    }
}
