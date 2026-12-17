using System.Windows.Media.Imaging;
using Core.Domain;
using Desktop.App;
using Infrastructure;

static partial class Program
{
    static async Task CheckCachedSeriesWithNetworkAllowed(string folder,ChannelStore store,SeriesTitle series)
    {
        using var traffic = new FixtureRequests();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var mode = new PerformanceMode(false,AutomaticArtwork:true);
        PosterLoader.Configure(folder,mode);
        var image = await Task.Run(() => CatalogArtworkService.LoadAsync(store,new VodCard(series),mode,true,timeout.Token),timeout.Token);
        if (image is not BitmapSource { PixelWidth:7, PixelHeight:2 } || traffic.Count != 0)
            throw new InvalidOperationException("A alternativa em disco não teve precedência sobre a rede.");
        // O smoke de viewport deve exercitar uma nova leitura, não o bitmap já em RAM.
        PosterLoader.ClearCache(false);
        Console.WriteLine("Capas automáticas: alternativa local antes de trafegar a primária.");
    }
}
