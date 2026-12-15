using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Core.Domain;
using Desktop.App;
using Infrastructure;

static class Program
{
    [STAThread]
    static int Main()
    {
        var folder = Directory.CreateTempSubdirectory("lko-gallery-");
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/Desktop.App;component/PlayerStyles.xaml")
        });
        app.DispatcherUnhandledException += (_, e) =>
        {
            Console.Error.WriteLine(e.Exception);
            e.Handled = true;
            app.Shutdown(1);
        };
        app.Startup += async (_, _) =>
        {
            MainWindow? window = null;
            try
            {
                var store = new CatalogLibrary(folder.FullName,new Dpapi()).Open(1);
                store.Replace(Enumerable.Range(1,120).Select(i => new Channel(
                    "movie-"+i,"Filme "+i,"Filmes","https://example.test/movie/"+i+".mp4",Kind:MediaKind.Movie))
                    .Concat(Enumerable.Range(1,60).Select(i => new Channel(
                    "series-"+i,"Série "+i+" S01E01","Séries","https://example.test/series/"+i+".mp4",Kind:MediaKind.Series))));
                store.SaveProgress("movie-1",new PlaybackProgress(15000,60000));
                window = new MainWindow(folder.FullName) { Width=1200,Height=740,WindowState=WindowState.Normal };
                app.MainWindow = window;
                window.Show();
                await Wait(() => ((ItemsControl)window.FindName("HomeShelves")).Items.Count>0);
                var gallery = (ListBox)window.FindName("SeriesCards");
                for (int round=0;round<3;round++)
                {
                    Click(window,"MoviesNav");
                    await Wait(() => gallery.IsVisible && gallery.Items.Count>0 && Find<ProgressBar>(gallery) is not null);
                    window.Width = round switch { 0 => 720, 1 => 910, _ => 1366 };
                    window.Height = round == 0 ? 480 : 700;
                    await Wait(() => gallery.Tag is PosterLayout layout && layout == PosterLayout.Fit(gallery.ActualWidth));
                    var fit = (PosterLayout)gallery.Tag;
                    if (fit.Columns*(fit.CardWidth+12)>gallery.ActualWidth+1) throw new InvalidOperationException("Cartões excedem a largura da galeria.");
                    Click(window,"SeriesNext");
                    await Wait(() => gallery.Items.Count>0 && ((TextBlock)window.FindName("SeriesPageLabel")).Text.Contains("2"));
                    Click(window,"SeriesNav");
                    await Wait(() => gallery.IsVisible && gallery.Items.Count>0 && Find<ProgressBar>(gallery) is not null);
                    Click(window,"HomeNav");
                    await Wait(() => ((ItemsControl)window.FindName("HomeShelves")).Items.Count>0);
                }
                Console.WriteLine("Galeria WPF preenchida: filmes, séries, paginação, tamanhos lógicos 720/910/1366 e retorno ao início aprovados.");
                window.Close();
                app.Shutdown(0);
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e);
                window?.Close();
                app.Shutdown(1);
            }
        };
        try { return app.Run(); }
        finally { try { folder.Delete(true); } catch (IOException) { } }
    }

    static void Click(Window window,string name) =>
        ((Button)window.FindName(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    static async Task Wait(Func<bool> condition)
    {
        var end=DateTime.UtcNow.AddSeconds(20);
        while (!condition())
        {
            if(DateTime.UtcNow>=end) throw new TimeoutException("Galeria WPF não apresentou o resultado esperado.");
            await Task.Delay(80);
        }
        await Task.Delay(150);
    }
    static T? Find<T>(DependencyObject parent) where T:DependencyObject
    {
        if (parent is T result) return result;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)
            if(Find<T>(VisualTreeHelper.GetChild(parent,i)) is T child) return child;
        return null;
    }
}
