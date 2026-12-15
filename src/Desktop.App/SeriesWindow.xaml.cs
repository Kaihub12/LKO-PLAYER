using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Infrastructure;

namespace Desktop.App;

public partial class SeriesWindow : Window
{
    readonly ChannelStore _store;
    readonly string _group;
    string _text;
    SeriesTitle? _initial;
    int _seriesOffset, _episodeOffset, _seriesSequence, _detailSequence, _metadataSequence;
    bool _closed, _seriesBusy, _detailBusy, _moreSeries, _moreEpisodes;
    public ChannelRow? SelectedEpisode { get; private set; }

    public SeriesWindow(ChannelStore store, string text, string group, SeriesTitle? initial = null)
    {
        _store = store; _group = group; _text = text; _initial = initial;
        InitializeComponent();
        SearchTitle.Text = text;
        Loaded += (_, _) => LoadSeries();
        Closed += (_, _) => { _closed = true; ++_seriesSequence; ++_detailSequence; };
    }

    void OnSearchKey(object sender, KeyEventArgs e)
    { if (e.Key == Key.Enter) OnSearch(sender, e); }
    void OnSearch(object sender, RoutedEventArgs e)
    {
        _text = SearchTitle.Text.Trim(); _seriesOffset = 0; LoadSeries();
    }
    void OnPrevSeries(object sender, RoutedEventArgs e)
    {
        if (_seriesBusy || _seriesOffset == 0) return;
        _seriesOffset -= ChannelStore.SeriesPageSize; LoadSeries();
    }
    void OnNextSeries(object sender, RoutedEventArgs e)
    {
        if (_seriesBusy || !_moreSeries) return;
        _seriesOffset += ChannelStore.SeriesPageSize; LoadSeries();
    }

    async void LoadSeries()
    {
        var seq = ++_seriesSequence;
        ++_detailSequence;
        _seriesBusy = true;
        PrevSeries.IsEnabled = NextSeries.IsEnabled = false;
        Titles.ItemsSource = null;
        Seasons.ItemsSource = Episodes.ItemsSource = null;
        Watch.IsEnabled = PrevEpisode.IsEnabled = NextEpisode.IsEnabled = false;
        Feedback.Text = "Carregando séries…";
        var text = _text; var offset = _seriesOffset;
        try
        {
            var page = await Task.Run(() => _store.ReadSeries(text, _group, offset));
            if (_closed || seq != _seriesSequence) return;
            Titles.ItemsSource = page.Titles;
            if (_initial is { } initial)
            {
                _initial = null;
                // A seleção exata deve aparecer mesmo se a busca por substring retornar mais de 50 títulos.
                var exact = page.Titles.FirstOrDefault(x => x.Title == initial.Title && x.Group == initial.Group);
                if (exact is null)
                {
                    Titles.ItemsSource = page.Titles.Prepend(initial).ToList();
                    exact = initial;
                }
                Titles.SelectedItem = exact;
            }
            _moreSeries = page.HasMore;
            Feedback.Text = (page.Titles.Count == 0 ? "Nenhuma série agrupada encontrada." :
                $"Séries {offset+1}–{offset+page.Titles.Count}. Selecione um título.") +
                (page.Ungrouped > 0 ? $" {page.Ungrouped} item(ns) sem numeração reconhecida na categoria; veja a lista normal." : "");
        }
        catch (Exception) { if (!_closed && seq == _seriesSequence) Feedback.Text = "Não foi possível consultar séries."; }
        finally
        {
            if (!_closed && seq == _seriesSequence)
            {
                _seriesBusy = false; PrevSeries.IsEnabled = offset > 0; NextSeries.IsEnabled = _moreSeries;
            }
        }
    }

    async void OnTitle(object sender, SelectionChangedEventArgs e)
    {
        if (Seasons is null || Episodes is null) return;
        Seasons.ItemsSource = Episodes.ItemsSource = null;
        Watch.IsEnabled = PrevEpisode.IsEnabled = NextEpisode.IsEnabled = false;
        var seq = ++_detailSequence;
        if (Titles.SelectedItem is not SeriesTitle title) return;
        try
        {
            var seasons = await Task.Run(() => _store.ReadSeasons(title));
            if (_closed || seq != _detailSequence) return;
            Seasons.ItemsSource = seasons;
            if (seasons.Count > 0) Seasons.SelectedIndex = 0;
        }
        catch (Exception) { if (!_closed && seq == _detailSequence) Feedback.Text = "Não foi possível consultar temporadas."; }
    }
    void OnSeason(object sender, SelectionChangedEventArgs e)
    {
        if (Episodes is null) return;
        _episodeOffset = 0; LoadEpisodes();
    }
    void OnPrevEpisode(object sender, RoutedEventArgs e)
    {
        if (_detailBusy || _episodeOffset == 0) return;
        _episodeOffset -= ChannelStore.EpisodePageSize; LoadEpisodes();
    }
    void OnNextEpisode(object sender, RoutedEventArgs e)
    {
        if (_detailBusy || !_moreEpisodes) return;
        _episodeOffset += ChannelStore.EpisodePageSize; LoadEpisodes();
    }

    async void LoadEpisodes()
    {
        var seq = ++_detailSequence;
        Episodes.ItemsSource = null;
        Watch.IsEnabled = PrevEpisode.IsEnabled = NextEpisode.IsEnabled = false;
        if (Titles.SelectedItem is not SeriesTitle title || Seasons.SelectedItem is not int season) return;
        _detailBusy = true;
        var offset = _episodeOffset;
        try
        {
            var page = await Task.Run(() => _store.ReadEpisodes(title, season, offset));
            if (_closed || seq != _detailSequence) return;
            Episodes.ItemsSource = page.Episodes;
            _moreEpisodes = page.HasMore;
            Feedback.Text = $"{title.Title} · Temporada {season} · {page.Episodes.Count} episódio(s) nesta página.";
        }
        catch (Exception) { if (!_closed && seq == _detailSequence) Feedback.Text = "Não foi possível consultar episódios."; }
        finally
        {
            if (!_closed && seq == _detailSequence)
            {
                _detailBusy = false; PrevEpisode.IsEnabled = offset > 0; NextEpisode.IsEnabled = _moreEpisodes;
            }
        }
    }
    async void OnEpisode(object sender, SelectionChangedEventArgs e)
    {
        int seq = ++_metadataSequence;
        if (Watch is null || EpisodeInfo is null || EpisodeSynopsis is null) return;
        Watch.IsEnabled = Episodes.SelectedItem is EpisodeRow;
        Watch.Content = "Assistir episódio";
        EpisodeInfo.Text = EpisodeSynopsis.Text = "";
        if (Episodes.SelectedItem is not EpisodeRow row) return;
        try
        {
            var details = await Task.Run(() => _store.ReadDetails(row.Channel));
            if (_closed || seq != _metadataSequence || !ReferenceEquals(row, Episodes.SelectedItem)) return;
            if (details is null) { Watch.IsEnabled = false; EpisodeInfo.Text = "Episódio indisponível."; return; }
            EpisodeInfo.Text = details.Metadata.Year is int year ? $"Ano informado: {year}" : "";
            if (details.Channel.Progress is { } progress)
            {
                EpisodeInfo.Text += (EpisodeInfo.Text.Length > 0 ? " · " : "") + "Posição salva: " + progress.TimeLabel;
                Watch.Content = "Continuar episódio";
            }
            EpisodeSynopsis.Text = details.Metadata.Synopsis.Length == 0
                ? "Sinopse do episódio não fornecida." : details.Metadata.Synopsis;
        }
        catch (Exception) { if (!_closed && seq == _metadataSequence) EpisodeSynopsis.Text = "Detalhes indisponíveis."; }
    }
    void OnDoubleClick(object sender, MouseButtonEventArgs e) => OnWatch(sender, e);
    void OnWatch(object sender, RoutedEventArgs e)
    {
        if (Episodes.SelectedItem is not EpisodeRow row) return;
        SelectedEpisode = row.Channel; DialogResult = true;
    }
}
