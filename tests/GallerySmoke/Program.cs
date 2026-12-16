using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Security.Cryptography;
using System.Text;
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
                var library = new CatalogLibrary(folder.FullName,new Dpapi());
                var store = library.Open(1);
                library.Open(2);
                async IAsyncEnumerable<Channel> Items()
                {
                    await Task.Yield();
                    foreach (var item in Enumerable.Range(1,120).Select(i => new Channel(
                    "movie-"+i,"Filme "+i,"Filmes","https://example.test/movie/"+i+".mp4",Kind:MediaKind.Movie, Artwork:"https://example.test/poster/"+i+".png"))
                    .Concat(Enumerable.Range(1,60).Select(i => new Channel(
                    "series-"+i,"Série "+i+" S01E01","Séries","https://example.test/series/"+i+".mp4",Kind:MediaKind.Series, Artwork:"https://example.test/series-poster/"+i+".png")))) yield return item;
                }
                await store.ReplaceAsync(Items(),rememberedSource:XtreamApiSource.CreateLocation("https://example.invalid","fixture","fixture"));
                SeedArtwork(folder.FullName,store);
                store.SaveProgress("movie-1",new PlaybackProgress(15000,60000));
                store.RecordPlayed("movie-1");
                var open = Stopwatch.StartNew();
                window = await MainWindow.CreateAsync(folder.FullName);
                window.ContentRendered += (_, _) => open.Stop();
                window.Width = 1200;
                window.Height = 740;
                window.WindowState = WindowState.Normal;
                app.MainWindow = window;
                window.Show();
                await Wait(() => ((ItemsControl)window.FindName("HomeShelves")).Items.Count>0);
                await Wait(() => !open.IsRunning && ((ComboBox)window.FindName("Groups")).IsEnabled);
                await Wait(() => HasPoster((DependencyObject)window.FindName("HomeShelves")));
                Console.WriteLine("Capas locais carregadas automaticamente na home.");
                if (((ProgressBar)window.FindName("HomeProgress")).Value != 0.25)
                    throw new InvalidOperationException("Progresso da tela inicial incorreto.");
                Click(window, "RefreshCatalogNav");
                await Wait(() => ((FrameworkElement)window.FindName("RefreshSections")).IsVisible);
                if (((TextBox)window.FindName("Source")).Text.Length > 0 ||
                    ((FrameworkElement)window.FindName("ConfirmEdit")).IsVisible)
                    throw new InvalidOperationException("Seleção de atualização expôs a entrada de importação.");
                Click(window, "CancelEdit");
                await Wait(() => !((FrameworkElement)window.FindName("Editor")).IsVisible);
                Click(window,"HeroDetails");
                await Wait(() => ((Button)window.FindName("DetailWatch")).IsEnabled &&
                    ((ProgressBar)window.FindName("DetailProgress")).Value == 0.25);
                Click(window,"DetailBack");

                var query = (TextBox)window.FindName("Query");
                var results = (ListBox)window.FindName("List");
                var search = new Stopwatch();
                bool Found() => results.Items.Count == 1 && results.Items[0] is ChannelRow { Key: "movie-120" };
                ((INotifyCollectionChanged)results.Items).CollectionChanged += (_, _) =>
                {
                    if (search.IsRunning && Found()) search.Stop();
                };
                Click(window,"ChannelsNav");
                query.Text = "Série";
                query.Text = "Filme 1";
                search.Start();
                query.Text = "Filme 120";
                await Wait(() => Found() && !search.IsRunning);
                if (((FrameworkElement)window.FindName("PendingSection")).IsVisible)
                    throw new InvalidOperationException("Catálogo normal exibiu séries pendentes.");
                Click(window,"ClearQuery");
                await Wait(() => query.Text.Length == 0 && results.Items.Count == 180);
                Console.WriteLine($"WPF sintético (180 itens), janela até ContentRendered: {open.ElapsedMilliseconds} ms, " +
                    $"digitação até resultado da busca: {search.ElapsedMilliseconds} ms.");

                var catalogs = (ComboBox)window.FindName("Catalogs");
                query.Text = "Filme 120";
                catalogs.SelectedIndex = 1;
                await Wait(() => ((FrameworkElement)window.FindName("FirstSteps")).IsVisible &&
                    ((ComboBox)window.FindName("Groups")).Items.Count == 1);
                if (query.Text.Length != 0 || results.Items.Count != 0 ||
                    ((ProgressBar)window.FindName("HomeProgress")).IsVisible)
                    throw new InvalidOperationException("A troca de lista preservou dados da consulta anterior.");
                catalogs.SelectedIndex = 0;
                await Wait(() => ((ItemsControl)window.FindName("HomeShelves")).Items.Count > 0 &&
                    ((ProgressBar)window.FindName("HomeProgress")).Value == 0.25);

                var gallery = (ListBox)window.FindName("SeriesCards");
                for (int round=0;round<3;round++)
                {
                    Click(window,"MoviesNav");
                    await Wait(() => gallery.IsVisible && gallery.Items.Count>0 && Find<ProgressBar>(gallery) is not null);
                    if (round == 0)
                    {
                        await Wait(() => HasPoster(gallery));
                        var progress = Find<ProgressBar>(gallery);
                        if (progress?.Value != 0.25 || !progress.IsVisible)
                            throw new InvalidOperationException("Binding do progresso do primeiro filme incorreto.");
                    }
                    window.Width = round switch { 0 => 720, 1 => 910, _ => 1366 };
                    window.Height = round == 0 ? 480 : 700;
                    await Wait(() => gallery.Tag is PosterLayout layout && layout == PosterLayout.Fit(gallery.ActualWidth));
                    var fit = (PosterLayout)gallery.Tag;
                    if (fit.Columns*(fit.CardWidth+12)>gallery.ActualWidth+1) throw new InvalidOperationException("Cartões excedem a largura da galeria.");
                    Click(window,"SeriesNext");
                    await Wait(() => gallery.Items.Count>0 && ((TextBlock)window.FindName("SeriesPageLabel")).Text.Contains("2"));
                    Click(window,"SeriesNav");
                    await Wait(() => gallery.IsVisible && gallery.Items.Count>0 && Find<ProgressBar>(gallery) is not null);
                    query.Text = "Série 2";
                    Click(window,"HomeNav");
                    await Wait(() => ((ItemsControl)window.FindName("HomeShelves")).Items.Count>0);
                }
                if (gallery.IsVisible || query.Text.Length != 0)
                    throw new InvalidOperationException("Consulta anterior reabriu a galeria.");
                Console.WriteLine("Galeria WPF preenchida: filmes, séries, paginação, tamanhos lógicos 720/910/1366 e retorno ao início aprovados.");
                await CheckMiniPlayer(window);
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

    static bool HasPoster(DependencyObject parent)
    {
        if (parent is Image { Source: not null, DataContext: VodCard card } && card.Artwork is not null) return true;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)
            if(HasPoster(VisualTreeHelper.GetChild(parent,i))) return true;
        return false;
    }

    // Miniaturas sintéticas gravadas no mesmo cache persistente usado pela aplicação.
    // Sem rede: AutomaticArtwork permanece false, mas o viewport deve consultar o cache.
    static void SeedArtwork(string folder, ChannelStore store)
    {
        var bitmap = BitmapSource.Create(2,2,96,96,PixelFormats.Bgra32,null,
            new byte[] { 255,0,255,255, 0,255,0,255, 0,255,0,255, 255,0,255,255 },8);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var buffer = new MemoryStream();
        encoder.Save(buffer);
        var cache = new ArtworkDiskCache(Path.Combine(folder,"artwork-cache"),300_000_000);
        void Put(string? address,string identity,int dimension)
        {
            if (address is null) throw new InvalidOperationException("Fixture sem endereço de capa.");
            var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(address+"\n"+dimension+"\n"+identity)));
            cache.Put(key,buffer.ToArray());
        }
        foreach(var row in store.Search("","",false,12,kind:MediaKind.Movie))
        {
            Put(store.ArtworkFor(row),ChannelStore.ArtworkIdentity(row),340);
            Put(store.ArtworkFor(row),ChannelStore.ArtworkIdentity(row),160);
        }
        foreach(var series in store.ReadSeries("","").Titles)
            Put(store.ArtworkFor(series),ChannelStore.ArtworkIdentity(series),340);
    }

    // Exercita a janela e os controles, sem acionar a rede ou criar outra sessão VLC.
    static async Task CheckMiniPlayer(MainWindow window)
    {
        var video = window.FindName("Video");
        var bar = (FrameworkElement)window.FindName("MiniBar");
        var controls = (FrameworkElement)window.FindName("ControlsBar");
        var library = (FrameworkElement)window.FindName("Library");
        var bounds = window.RestoreBounds;
        void Press(Key key) => window.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,
            PresentationSource.FromVisual(window)!, Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });

        window.SetPlayerLayout(true);
        Click(window, "MiniPlayer");
        await Wait(() => window.Topmost && bar.IsVisible && !controls.IsVisible && !library.IsVisible);
        Click(window, "RestorePlayer");
        await Wait(() => !window.Topmost && controls.IsVisible && library.IsVisible);
        if (window.MinWidth != 680 || window.MinHeight != 440 ||
            Math.Abs(window.RestoreBounds.Width - bounds.Width) > 2 || Math.Abs(window.RestoreBounds.Height - bounds.Height) > 2)
            throw new InvalidOperationException("Dimensões da janela não foram restauradas após o mini-player.");

        Click(window, "MiniPlayer");
        Press(Key.F);
        await Wait(() => !window.Topmost && !bar.IsVisible && window.WindowStyle == WindowStyle.None);
        Press(Key.Escape);
        await Wait(() => window.WindowStyle == WindowStyle.SingleBorderWindow && controls.IsVisible);
        Click(window, "MiniPlayer");
        Press(Key.Escape);
        await Wait(() => !window.Topmost && !bar.IsVisible && controls.IsVisible);
        Click(window, "MiniPlayer");
        Click(window, "MiniStop");
        await Wait(() => !window.Topmost && !bar.IsVisible && library.IsVisible &&
            ((ItemsControl)window.FindName("HomeShelves")).Items.Count > 0);
        if (video is null || !ReferenceEquals(video, window.FindName("Video")))
            throw new InvalidOperationException("A superfície de vídeo mudou na troca de modo.");
        Console.WriteLine("Mini-player WPF, restauração, tela cheia, Esc e retorno ao início aprovados sem reprodução.");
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
