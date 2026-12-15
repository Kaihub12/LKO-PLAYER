using System.Windows.Media;
using Core.Domain;
using Infrastructure;

namespace Desktop.App;

public partial class MainWindow
{
    static async Task<ImageSource?> LoadCardArtwork(ChannelStore store,VodCard card,PerformanceMode mode,bool allowNetwork,CancellationToken token)
    {
        var address = card.Movie is { } row ? store.ArtworkFor(row) :
            card.Series is { } series ? store.ArtworkFor(series) : null;
        var image = await PosterLoader.LoadAsync(address,token,mode.ArtworkMaxDimension,allowNetwork).ConfigureAwait(false);
        if (image is not null || !allowNetwork) return image;
        if (card.Series is { } seriesTitle)
        {
            try
            {
                await store.EnsureSeriesAsync(seriesTitle,token).ConfigureAwait(false);
                var updated=store.ArtworkFor(seriesTitle);
                if (!string.IsNullOrEmpty(updated) && updated!=address)
                    return await PosterLoader.LoadAsync(updated,token,mode.ArtworkMaxDimension,true).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception) { }
            return null;
        }
        if (card.Movie is not { Kind:MediaKind.Movie } movie) return null;
        try
        {
            var info = await store.ProviderMovieInfoAsync(movie,mode.AllowHttpArtwork,token).ConfigureAwait(false);
            if (info is null || info.Artwork.Length == 0 || info.Artwork == address) return null;
            return await PosterLoader.LoadAsync(info.Artwork,token,mode.ArtworkMaxDimension,true).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception) { return null; } // Nunca exibir endereço de acesso nem exceção de transporte.
    }
}
