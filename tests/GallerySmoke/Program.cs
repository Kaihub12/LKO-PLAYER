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
using System.Net;
using System.Net.Http;
using Core.Domain;
using Desktop.App;
using Infrastructure;

static partial class Program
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
                SeedLooseGallery(library.Open(4));
                async IAsyncEnumerable<Channel> Items()
                {
                    await Task.Yield();
                    foreach (var item in Enumerable.Range(1,120).Select(i => new Channel(
                    "movie-"+i,"Filme "+i,"Filmes","https://example.test/movie/"+i+".mp4",Kind:MediaKind.Movie, Artwork:"https://example.test/poster/"+i+".png"))
                    .Concat(Enumerable.Range(1,60).Select(i => new Channel(
                    "series-"+i,"Série "+i+" S01E01","Séries","https://example.test/series/"+i+".mp4",Kind:MediaKind.Series, Artwork:"https://example.test/series-poster/"+i+".png")))) yield return item;
                }
                await store.ReplaceAsync(Items(),rememberedSource:XtreamApiSource.CreateLocation("https://example.invalid","fixture","fixture"));
                // Preparar o disco antes do primeiro acesso do cache da aplicação:
                // cada ArtworkDiskCache mantém seu próprio índice em memória.
                SeedArtwork(folder.FullName,store);
                using var fixtureTraffic = new FixtureRequests();
                await SeedCacheOnlySeries(folder.FullName,library.Open(3));
                await CheckArtworkTransport(folder.FullName);
                var firstMovie = store.Search("","",false,1,kind:MediaKind.Movie).Single();
                var firstCached = await Task.Run(() => PosterLoader.LoadAsync(
                    store.ArtworkFor(firstMovie),CancellationToken.None,ChannelStore.ArtworkIdentity(firstMovie),340,false));
                if (firstCached is not BitmapSource { IsFrozen: true, PixelWidth: 2, PixelHeight: 2 })
                    throw new InvalidOperationException("Fixture de capa ausente no cache do player: "+PosterLoader.Diagnostics);
                Console.WriteLine("Miniatura do catálogo disponível no cache do player antes da montagem WPF.");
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
                var shelves = (ItemsControl)window.FindName("HomeShelves");
                await Wait(() => FindPoster(shelves) is not null);
                // A home tem destaque, categorias e continuar assistindo antes das prateleiras.
                // Não exigir download de um cartão fora do viewport: rolar até um cartão real.
                var firstPoster = FindPoster(shelves)!;
                (VisualTreeHelper.GetParent(firstPoster) as FrameworkElement ?? firstPoster).BringIntoView();
                await WaitArtwork(() => MainWindow.InViewport(firstPoster) && firstPoster.Source is not null,
                    "primeiro pôster visível da home");
                ((ScrollViewer)window.FindName("Home")).ScrollToTop();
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
                        await WaitArtwork(() => HasPoster(gallery),"galeria de filmes");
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
                    if (round == 0) await WaitArtwork(() => HasPoster(gallery),"galeria de séries");
                    query.Text = "Série 2";
                    Click(window,"HomeNav");
                    await Wait(() => ((ItemsControl)window.FindName("HomeShelves")).Items.Count>0);
                }
                if (gallery.IsVisible || query.Text.Length != 0)
                    throw new InvalidOperationException("Consulta anterior reabriu a galeria.");
                Console.WriteLine("Galeria WPF preenchida: filmes, séries, paginação, tamanhos lógicos 720/910/1366 e retorno ao início aprovados.");
                await CheckSeriesGalleryRecovery(window, folder.FullName);
                await CheckGalleryReturn(window);
                await CheckNavigationChrome(window);
                await CheckMiniPlayer(window);
                await CheckCacheOnlySeries(window,fixtureTraffic);
                await CheckSeriesResume(window,library.Open(2));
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

    static Image? FindPoster(DependencyObject parent,string? title = null)
    {
        if (parent is Image { DataContext: VodCard card } image && (title is null || card.Title == title)) return image;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)
            if(FindPoster(VisualTreeHelper.GetChild(parent,i),title) is { } found) return found;
        return null;
    }

    static async Task WaitArtwork(Func<bool> condition,string stage)
    {
        try { await Wait(condition); }
        catch (TimeoutException)
        {
            throw new TimeoutException(stage + ": " + PosterLoader.Diagnostics);
        }
    }

    sealed class FixtureImageHandler(byte[] bytes,string mime) : HttpMessageHandler
    {
        public int Requests { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Requests++;
            var content = new ByteArrayContent(bytes);
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(mime);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }
    }

    static async Task CheckArtworkTransport(string folder)
    {
        PosterLoader.Configure(folder,new PerformanceMode(false));
        var source = BitmapSource.Create(4,4,96,96,PixelFormats.Bgra32,null,
            Enumerable.Repeat((byte)255,64).ToArray(),16);
        foreach (var format in new[]{"jpeg","png"})
        {
            BitmapEncoder encoder = format == "jpeg" ? new JpegBitmapEncoder() : new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(source));
            using var buffer = new MemoryStream();
            encoder.Save(buffer);
            using var handler = new FixtureImageHandler(buffer.ToArray(),"image/"+format);
            using var client = new HttpClient(handler);
            string url = "https://example.test/fixture."+format;
            string identity = "transport-"+format;
            var downloaded = await Task.Run(() => PosterLoader.LoadAsync(url,CancellationToken.None,identity,340,true,client));
            if (downloaded is not BitmapSource { IsFrozen: true, PixelWidth: 4, PixelHeight: 4 })
                throw new InvalidOperationException("Download/decoder "+format+": "+PosterLoader.Diagnostics);
            var fromMemory = await Task.Run(() => PosterLoader.LoadAsync(url,CancellationToken.None,identity,340,false));
            if (fromMemory is null || handler.Requests != 1) throw new InvalidOperationException("Cache RAM "+format);
            PosterLoader.ClearCache(false);
            var fromDisk = await Task.Run(() => PosterLoader.LoadAsync(url,CancellationToken.None,identity,340,false));
            if (fromDisk is not BitmapSource { IsFrozen: true, PixelWidth: 4, PixelHeight: 4 })
                throw new InvalidOperationException("Cache disco "+format+": "+PosterLoader.Diagnostics);
            var economy = await Task.Run(() => PosterLoader.LoadAsync(url,CancellationToken.None,identity,160,false));
            if (economy is not BitmapSource { IsFrozen: true, PixelWidth: 4, PixelHeight: 4 } || handler.Requests!=1)
                throw new InvalidOperationException("Reuso persistente 340→160 "+format+": "+PosterLoader.Diagnostics);
            Console.WriteLine("HTTP 200 simulado, decode, RAM, disco e reuso econômico: "+format);
        }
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
        var bar = (DockPanel)window.FindName("MiniBar");
        var miniLabel = bar.Children.OfType<TextBlock>().Single();
        var playerLabel = (TextBlock)window.FindName("PlaybackStateLabel");
        var controls = (FrameworkElement)window.FindName("ControlsBar");
        var library = (FrameworkElement)window.FindName("Library");
        var bounds = window.RestoreBounds;
        void Press(Key key) => window.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,
            PresentationSource.FromVisual(window)!, Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });

        window.SetPlayerLayout(true);
        window.UpdatePlaybackLabel(PlaybackState.Reconnecting);
        window.OnBufferingChanged(true);
        window.UpdatePlaybackLabel(PlaybackState.Opening);
        if (playerLabel.Text != "CARREGANDO BUFFER")
            throw new InvalidOperationException("O player descartou o buffer que chegou antes da abertura.");
        Click(window, "MiniPlayer");
        await Wait(() => window.Topmost && bar.IsVisible && !controls.IsVisible && !library.IsVisible &&
            miniLabel.Text == "CARREGANDO BUFFER");
        window.UpdatePlaybackLabel(PlaybackState.Playing);
        if (playerLabel.Text != "CARREGANDO BUFFER")
            throw new InvalidOperationException("O rótulo do buffer piscou ao iniciar a reprodução.");
        window.UpdatePlaybackLabel(PlaybackState.Paused);
        await Wait(() => miniLabel.Text == "PAUSADO");
        window.UpdatePlaybackLabel(PlaybackState.Playing);
        if (playerLabel.Text != "REPRODUZINDO")
            throw new InvalidOperationException("O atraso para buffer breve não reiniciou ao retomar.");
        await Wait(() => miniLabel.Text == "CARREGANDO BUFFER");
        window.OnBufferingChanged(false);
        await Wait(() => miniLabel.Text == "REPRODUZINDO");
        window.UpdatePlaybackLabel(PlaybackState.Idle);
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
        Console.WriteLine("Mini-player WPF, rótulos de abertura/buffer/pausa, restauração, tela cheia, Esc e início aprovados sem reprodução.");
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
