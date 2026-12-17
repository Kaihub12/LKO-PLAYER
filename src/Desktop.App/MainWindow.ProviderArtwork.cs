using System.Windows.Media;
using Core.Domain;
using Infrastructure;

namespace Desktop.App;

public partial class MainWindow
{
    static Task<ImageSource?> LoadCardArtwork(ChannelStore store,VodCard card,PerformanceMode mode,bool allowNetwork,CancellationToken token,int? requestedDimension = null, ArtworkPriority priority = ArtworkPriority.Visible)
        => CatalogArtworkService.LoadAsync(store,card,mode,allowNetwork,token,requestedDimension,priority);
}

internal static class CatalogArtworkService
{
    internal static async Task<ImageSource?> LoadAsync(ChannelStore store,VodCard card,PerformanceMode mode,bool allowNetwork,CancellationToken token,int? requestedDimension = null, ArtworkPriority priority = ArtworkPriority.Visible)
    {
        int dimension = requestedDimension ?? mode.ArtworkMaxDimension;
        var identity = card.Movie is { } item ? ChannelStore.ArtworkIdentity(item) :
            ChannelStore.ArtworkIdentity(card.Series!);
        var address = card.Movie is { } row ? store.ArtworkFor(row) :
            card.Series is { } series ? store.ArtworkFor(series) : null;
        // Para séries, usar a melhor miniatura local disponível antes de abrir
        // conexão para a primária. Um servidor lento não deve ocultar a alternativa.
        bool seriesCard = card.Series is not null;
        var image = await PosterLoader.LoadAsync(address,token,identity,dimension,allowNetwork && !seriesCard,priority:priority).ConfigureAwait(false);
        if (image is not null) return image;
        if (card.Series is { } seriesTitle)
        {
            try
            {
                foreach (var candidate in store.ReadCachedSeriesArtworkAlternatives(seriesTitle,mode.AllowHttpArtwork))
                {
                    if (candidate == address) continue;
                    if (await PosterLoader.LoadAsync(candidate,token,identity,dimension,false,priority:priority).ConfigureAwait(false) is { } cached)
                        return cached;
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception) { PosterLoader.RecordPipelineFailure(); }
            if (!allowNetwork) return null;
            try
            {
                if (address is not null &&
                    await PosterLoader.LoadAsync(address,token,identity,dimension,true,priority:priority).ConfigureAwait(false) is { } primary)
                    return primary;
                // M3U legado: obter o índice de capas pelo ID da série, sem baixar episódios.
                await store.RefreshSeriesArtworkIndexAsync(mode.AllowHttpArtwork,false,token).ConfigureAwait(false);
                var indexed = store.ArtworkFor(seriesTitle);
                if (!string.IsNullOrEmpty(indexed) && indexed != address &&
                    await PosterLoader.LoadAsync(indexed,token,identity,dimension,true,priority:priority).ConfigureAwait(false) is { } recovered)
                    return recovered;
                // Se o primeiro endereço falhar, consultar somente os campos de
                // imagem de get_series_info para a identidade já conciliada.
                foreach(var alternative in await store.SeriesArtworkAlternativesAsync(seriesTitle,mode.AllowHttpArtwork,token).ConfigureAwait(false))
                {
                    if(alternative==address || alternative==indexed) continue;
                    if(await PosterLoader.LoadAsync(alternative,token,identity,dimension,true,priority:priority).ConfigureAwait(false) is { } fallback)
                        return fallback;
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception) { PosterLoader.RecordPipelineFailure(); }
            return null;
        }
        if (!allowNetwork || card.Movie is not { Kind:MediaKind.Movie } movie) return null;
        try
        {
            var info = await store.ProviderMovieInfoAsync(movie,mode.AllowHttpArtwork,token).ConfigureAwait(false);
            if (info is null) return null;
            async Task<ImageSource?> TryCandidate(string candidate)
            {
                if (candidate == address) return null;
                var loaded = await PosterLoader.LoadAsync(candidate,token,identity,dimension,true,priority:priority).ConfigureAwait(false);
                return loaded is not null && store.SaveMovieArtwork(movie,info,candidate,token) ? loaded : null;
            }
            foreach (var candidate in info.ArtworkCandidates)
                if (await TryCandidate(candidate).ConfigureAwait(false) is { } poster) return poster;
            if (!mode.AutomaticArtwork) return null;
            var extra = await XtreamApiSource.TmdbMoviePosterAsync(info,
                Environment.GetEnvironmentVariable("LKO_TMDB_READ_TOKEN"),token).ConfigureAwait(false);
            // O cache guarda somente a miniatura. Sem token na próxima sessão não reutilizar
            // o endereço externo como se tivesse sido fornecido pela própria lista.
            if (extra is null || extra == address || info.ArtworkCandidates.Contains(extra)) return null;
            return await PosterLoader.LoadAsync(extra,token,identity,dimension,true,priority:priority).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception) { return null; } // Nunca exibir endereço de acesso nem exceção de transporte.
    }
}
