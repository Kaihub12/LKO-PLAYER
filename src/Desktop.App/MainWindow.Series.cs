using System.Windows;
using System.Windows.Controls;
using Infrastructure;

namespace Desktop.App;

public partial class MainWindow
{
    bool _flatSeries, _galleryMore;
    int _galleryOffset;

    void OnToggleSeriesView(object sender, RoutedEventArgs e)
    {
        _flatSeries = !_flatSeries;
        _galleryOffset = 0;
        _limit = 200;
        Refresh();
    }

    void OnPrevGallery(object sender, RoutedEventArgs e)
    {
        if (_galleryOffset < ChannelStore.SeriesPageSize) return;
        _galleryOffset -= ChannelStore.SeriesPageSize;
        Refresh();
    }

    void OnNextGallery(object sender, RoutedEventArgs e)
    {
        if (!_galleryMore) return;
        _galleryOffset += ChannelStore.SeriesPageSize;
        Refresh();
    }

    async Task LoadGallery(ChannelStore store, string text, string group, int seq)
    {
        int offset = _galleryOffset;
        _galleryMore = false;
        SeriesPrev.IsEnabled = SeriesNext.IsEnabled = false;
        SeriesCards.ItemsSource = null;
        SeriesHint.Text = "Carregando séries…";
        Results.Text = "Biblioteca de séries";
        SeriesPageLabel.Text = "";
        try
        {
            var result = await Task.Run(() => store.ReadSeries(text, group, offset));
            if (seq != _seq || !ReferenceEquals(store, _store)) return;
            SeriesCards.ItemsSource = result.Titles;
            SeriesScroll.ScrollToTop();
            _galleryMore = result.HasMore;
            SeriesPageLabel.Text = $"Página {offset / ChannelStore.SeriesPageSize + 1:N0}";
            Results.Text = result.Titles.Count == 0 ? "Nenhuma série encontrada" :
                $"Séries {offset + 1:N0}–{offset + result.Titles.Count:N0}";
            SeriesHint.Text = (result.Titles.Count == 0 ? "Tente outra busca ou consulte episódios avulsos." :
                "Escolha uma série para acessar suas temporadas.") +
                (result.Ungrouped > 0 ? $" {result.Ungrouped:N0} itens sem numeração reconhecida estão disponíveis em Ver episódios avulsos." : "");
        }
        catch (Exception)
        {
            if (seq == _seq) SeriesHint.Text = "Não foi possível carregar as séries.";
        }
        finally
        {
            if (seq == _seq)
            {
                SeriesPrev.IsEnabled = offset > 0;
                SeriesNext.IsEnabled = _galleryMore;
            }
        }
    }

    void OnOpenSeries(object sender, RoutedEventArgs e)
    {
        if (IsWatching || _saving || sender is not Button { DataContext: SeriesTitle title }) return;
        var store = _store;
        _epgDialog = true;
        try
        {
            var browser = new SeriesWindow(store, title.Title, title.Group, title) { Owner = this };
            if (browser.ShowDialog() == true && ReferenceEquals(store, _store) && browser.SelectedEpisode is { } row)
            {
                Play(row);
                Refresh();
            }
        }
        catch (Exception) { Status.Text = "Não foi possível abrir as temporadas."; }
        finally { _epgDialog = false; }
    }
}
