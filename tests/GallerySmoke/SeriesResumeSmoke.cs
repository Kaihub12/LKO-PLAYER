using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Core.Domain;
using Desktop.App;
using Infrastructure;

static partial class Program
{
    // Entra na série pelo mesmo cartão que o usuário abre. A seleção manual
    // permanece no primeiro episódio; o atalho retoma outro, inclusive de
    // outra temporada. Se o marcador mudar ele precisa de novo consentimento.
    static async Task CheckSeriesResume(MainWindow window,ChannelStore store)
    {
        const string title="Série de retomada";
        store.Replace([new("s-101",title+" S01E01","Séries","https://example.invalid/101.mp4",Kind:MediaKind.Series),
            new("s-204",title+" S02E04","Séries","https://example.invalid/204.mp4",Kind:MediaKind.Series)]);
        store.RecordPlayed("s-204");
        store.SaveProgress("s-204",new PlaybackProgress(23000,90000));
        var catalogs=(ComboBox)window.FindName("Catalogs");
        catalogs.SelectedItem=catalogs.Items.Cast<ComboBoxItem>().Single(c=>Equals(c.Tag,2));
        await Wait(()=>((ItemsControl)window.FindName("Groups")).Items.Contains("Séries") &&
            ((FrameworkElement)window.FindName("Home")).IsVisible);
        Click(window,"SeriesNav");
        var gallery=(ListBox)window.FindName("SeriesCards");
        await Wait(()=>gallery.IsVisible && FindPoster(gallery,title) is not null);
        DependencyObject? parent=FindPoster(gallery,title);
        while(parent is not null && parent is not Button) parent=VisualTreeHelper.GetParent(parent);
        if(parent is not Button card) throw new InvalidOperationException("Cartão de série sem botão.");
        card.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var resume=(Button)window.FindName("DetailResumeSeries");
        var selected=(ListBox)window.FindName("DetailEpisodes");
        var watch=(Button)window.FindName("DetailWatch");
        await Wait(()=>resume.IsVisible && resume.IsEnabled && watch.IsEnabled);
        if(!(resume.Content as string ?? "").Contains("T02 E04") ||
            selected.SelectedItem is not EpisodeRow {Season:1,Episode:1})
            throw new InvalidOperationException("O atalho confundiu o último episódio com a seleção manual.");

        store.RecordPlayed("s-101");
        store.SaveProgress("s-101",new PlaybackProgress(31000,90000));
        Click(window,"DetailResumeSeries");
        await Wait(()=>resume.IsVisible && resume.IsEnabled &&
            (resume.Content as string ?? "").Contains("T01 E01") &&
            ((TextBlock)window.FindName("DetailFeedback")).Text.Contains("mudou"));
        if(!((FrameworkElement)window.FindName("DetailsPage")).IsVisible)
            throw new InvalidOperationException("Abriu outro episódio sem o usuário selecionar a nova posição.");
        Console.WriteLine("Retomada por série: temporada posterior indicada; marcador alterado não inicia outra mídia.");
    }
}
