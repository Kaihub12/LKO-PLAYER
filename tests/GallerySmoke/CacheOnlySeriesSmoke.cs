using System.Diagnostics.Tracing;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Core.Domain;
using Desktop.App;
using Infrastructure;

static partial class Program
{
    const string FixtureHost = "gallery-cache.invalid";
    const string FixtureRoot = "https://" + FixtureHost;
    const string AlternativeTitle = "Alternativa no disco", OrdinaryTitle = "Primária no disco", MissingTitle = "Sem miniatura";
    const string FixtureGroup = "Galeria sem rede";
    const string Primary = FixtureRoot + "/primary.png", Alternate = FixtureRoot + "/alternate.png";

    // Contar inclusive solicitações malsucedidas. Não registrar URLs, queries ou credenciais.
    sealed class FixtureRequests : EventListener
    {
        int _count;
        public int Count => Volatile.Read(ref _count);
        protected override void OnEventSourceCreated(EventSource source)
        {
            if (source.Name == "System.Net.Http") EnableEvents(source, EventLevel.Informational);
        }
        protected override void OnEventWritten(EventWrittenEventArgs e)
        {
            if (e.EventName != "RequestStart" || e.PayloadNames is null || e.Payload is null) return;
            int index = e.PayloadNames.IndexOf("host");
            if (index >= 0 && Equals(e.Payload[index], FixtureHost)) Interlocked.Increment(ref _count);
        }
    }

    sealed class FixtureSeriesApi : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (request.RequestUri is not { Host: FixtureHost } uri) throw new InvalidOperationException("Origem inesperada no teste.");
            var json = uri.Query switch
            {
                var q when q.Contains("action=get_series_categories") => """[{"category_id":"1","category_name":"Galeria sem rede"}]""",
                var q when q.Contains("action=get_series_info") && q.Contains("series_id=71") =>
                    JsonSerializer.Serialize(new { info = new { series_id = "71", cover_big = Alternate } }),
                var q when q.Contains("action=get_series&") || q.EndsWith("action=get_series", StringComparison.Ordinal) =>
                    JsonSerializer.Serialize(new[]{new { series_id = "71", name = AlternativeTitle, category_id = "1", cover = Primary }}),
                _ => throw new InvalidOperationException("Consulta não prevista no preparo da galeria.")
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json,Encoding.UTF8,"application/json") });
        }
    }

    static async Task SeedCacheOnlySeries(string folder, ChannelStore store)
    {
        async IAsyncEnumerable<Channel> Episodes()
        {
            await Task.Yield();
            foreach (var (name,id) in new[]{(AlternativeTitle,1),(OrdinaryTitle,2),(MissingTitle,3)})
                yield return new Channel("offline-"+id,name+" S01E01",FixtureGroup,FixtureRoot+"/series/u/p/"+id+".mp4",
                    Kind:MediaKind.Series,Artwork:FixtureRoot+"/episode-"+id+".png");
        }
        const string source = FixtureRoot+"/get.php?username=u&password=p&type=m3u_plus&output=ts";
        await store.ReplaceAsync(Episodes(),rememberedSource:source,importSource:source);
        // Exercitar o produtor real do índice e dos candidatos protegidos, não escrever SQL de teste.
        using var client = new HttpClient(new FixtureSeriesApi());
        if (await store.RefreshSeriesArtworkIndexAsync(false,true,client:client) != 1)
            throw new InvalidOperationException("A série sintética não foi associada.");
        var titles = store.ReadSeries("","").Titles.ToDictionary(s => s.Title);
        var alternateSeries = titles[AlternativeTitle];
        if (store.ArtworkFor(alternateSeries) != Primary ||
            !(await store.SeriesArtworkAlternativesAsync(alternateSeries,false,client:client)).Contains(Alternate))
            throw new InvalidOperationException("Os endereços primário e alternativo não foram preparados.");
        var cache = new ArtworkDiskCache(Path.Combine(folder,"artwork-cache"),300_000_000);
        void Seed(string address,SeriesTitle series,int width)
        {
            var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(address+"\n340\n"+ChannelStore.ArtworkIdentity(series))));
            var pixels = Enumerable.Repeat((byte)255,width*2*4).ToArray();
            var bmp = BitmapSource.Create(width,2,96,96,PixelFormats.Bgra32,null,pixels,width*4);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bmp));
            using var buffer = new MemoryStream();
            png.Save(buffer);
            cache.Put(key,buffer.ToArray());
        }
        // Tamanhos distintos identificam o bitmap correto. Nenhuma miniatura da primária
        // da primeira série nem da terceira série existe no disco.
        Seed(Alternate,alternateSeries,7);
        Seed(store.ArtworkFor(titles[OrdinaryTitle]) ?? throw new InvalidOperationException("Série sem primária."),titles[OrdinaryTitle],4);
        await CheckCachedSeriesWithNetworkAllowed(folder,store,alternateSeries);
    }

    static async Task CheckCacheOnlySeries(MainWindow window, FixtureRequests traffic)
    {
        if (traffic.Count == 0) throw new InvalidOperationException("Controle positivo HTTP da fixture ausente.");
        CheckDetailCoverOrder();
        var before = traffic.Count;
        var catalogs = (ComboBox)window.FindName("Catalogs");
        catalogs.SelectedItem = catalogs.Items.Cast<ComboBoxItem>().Single(c => Equals(c.Tag,3));
        var groups = (ComboBox)window.FindName("Groups");
        await Wait(() => groups.IsEnabled && groups.Items.Contains(FixtureGroup));
        Click(window,"SeriesNav");
        var gallery = (ListBox)window.FindName("SeriesCards");
        await Wait(() => gallery.IsVisible && FindPoster(gallery,MissingTitle) is not null);
        foreach (var (title,width) in new[]{(AlternativeTitle,7),(OrdinaryTitle,4),(MissingTitle,0)})
        {
            var image = FindPoster(gallery,title) ?? throw new InvalidOperationException("Cartão não encontrado: "+title);
            var parent = (FrameworkElement)VisualTreeHelper.GetParent(image);
            parent.BringIntoView();
            await WaitArtwork(() =>
            {
                if (!MainWindow.InViewport(image) || image.DataContext is not VodCard card || card.Title != title) return false;
                if (width == 0)
                    return image.Source is null && card.Artwork is null && Find<StackPanel>(parent) is { IsVisible:true };
                return image.Source is BitmapSource { PixelHeight:2 } bitmap && bitmap.PixelWidth == width &&
                    ReferenceEquals(card.Artwork,image.Source);
            },title);
        }
        if (traffic.Count != before) throw new InvalidOperationException("Exibir a galeria em modo cache iniciou HTTP para a fonte sintética.");
        Console.WriteLine("Galeria WPF sem rede: alternativa visível, primária distinta, placeholder e nenhuma solicitação à fonte.");
    }
}
