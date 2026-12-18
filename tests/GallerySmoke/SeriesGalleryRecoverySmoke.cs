using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Core.Domain;
using Desktop.App;
using Infrastructure;
using Microsoft.Data.Sqlite;

static partial class Program
{
    const string LooseGroup = "Séries | Especiais", LooseTitle = "Capítulo de abertura";

    static void SeedLooseGallery(ChannelStore store)
    {
        using var m3u = new StringReader($"""
            #EXTM3U
            #EXTINF:-1 group-title="{LooseGroup}",{LooseTitle}
            https://example.invalid/series/1.mp4
            """);
        store.Replace(M3uParser.Parse(m3u));
    }

    static async Task CheckSeriesGalleryRecovery(MainWindow window, string temporaryFolder)
    {
        var catalogs = (ComboBox)window.FindName("Catalogs");
        var groups = (ComboBox)window.FindName("Groups");
        var gallery = (ListBox)window.FindName("SeriesCards");
        var retry = (Button)window.FindName("GalleryRetry");
        var loading = (FrameworkElement)window.FindName("GalleryLoading");
        var query = (TextBox)window.FindName("Query");
        var hint = (TextBlock)window.FindName("SeriesHint");
        var results = (TextBlock)window.FindName("Results");
        void Select(int id) => catalogs.SelectedItem = catalogs.Items.Cast<ComboBoxItem>().Single(c => Equals(c.Tag, id));
        Select(4);
        await Wait(() => groups.IsEnabled && groups.Items.Contains(LooseGroup));
        Click(window, "SeriesNav");
        await Wait(() => !loading.IsVisible && FindPoster(gallery, LooseTitle) is not null);
        DependencyObject? parent = FindPoster(gallery, LooseTitle);
        while (parent is not null && parent is not Button) parent = VisualTreeHelper.GetParent(parent);
        if (parent is not Button { DataContext: VodCard { Movie.Kind: MediaKind.Series, Series: null } } card)
            throw new InvalidOperationException("O M3U sem numeração não abriu como episódio.");
        card.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Wait(() => ((Button)window.FindName("DetailWatch")).IsEnabled && ((TextBlock)window.FindName("DetailTitle")).Text == LooseTitle);
        if (((FrameworkElement)window.FindName("DetailSeries")).IsVisible)
            throw new InvalidOperationException("Inventou temporadas para um episódio avulso.");
        Click(window, "DetailBack");
        await Wait(() => gallery.IsVisible && !loading.IsVisible && gallery.Items.Count == 1);
        Click(window, "SeriesBrowser");
        await Wait(() => ((ListBox)window.FindName("List")).IsVisible && !gallery.IsVisible);
        Click(window, "HomeNav");
        await Wait(() => ((FrameworkElement)window.FindName("Home")).IsVisible);

        // Apenas o banco descartável dessa fixture. Induz uma falha de leitura real e reversível,
        // sem temporizadores falsos, rede, acesso ao banco do usuário ou reimportação.
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder
            { DataSource = Path.Combine(temporaryFolder, "catalogo-4.db"), Mode = SqliteOpenMode.ReadWrite, Pooling = false }.ToString());
        db.Open();
        void Schema(string sql) { using var cmd = db.CreateCommand(); cmd.CommandText = sql; cmd.ExecuteNonQuery(); }
        Schema("ALTER TABLE series_favorites RENAME TO smoke_saved_favorites");
        try
        {
            Click(window, "SeriesNav");
            await Wait(() => retry.IsVisible && !loading.IsVisible && FindPoster(gallery, LooseTitle) is not null);
            if (!hint.Text.Contains("mantidos")) throw new InvalidOperationException("Falha sem aviso da página mantida.");
            query.Text = "Filtro sem títulos";
            await Wait(() => retry.IsVisible && gallery.Items.Count == 0 && results.Text == "Biblioteca indisponível");
            query.Clear();
            await Wait(() => retry.IsVisible && FindPoster(gallery, LooseTitle) is not null);
        }
        finally { Schema("ALTER TABLE smoke_saved_favorites RENAME TO series_favorites"); }
        Click(window, "GalleryRetry");
        await Wait(() => !retry.IsVisible && !loading.IsVisible && results.Text.StartsWith("Episódios ") && FindPoster(gallery, LooseTitle) is not null);
        Select(2);
        await Wait(() => ((FrameworkElement)window.FindName("FirstSteps")).IsVisible && groups.IsEnabled);
        Click(window, "SeriesNav");
        await Wait(() => !loading.IsVisible && results.Text == "Nenhuma série nesta lista");
        if (gallery.Items.Count != 0 || retry.IsVisible) throw new InvalidOperationException("A lista vazia herdou dados/erro de outra.");
        Select(1);
        await Wait(() => ((ItemsControl)window.FindName("HomeShelves")).Items.Count > 0 && groups.IsEnabled);
        Console.WriteLine("Aba Séries WPF: M3U sem numeração → detalhes/Assistir, modo avulso, falha SQLite com página preservada, filtro e lista isolados, recuperação sem reimportar.");
    }
}
