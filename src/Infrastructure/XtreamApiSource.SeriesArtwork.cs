using System.Runtime.CompilerServices;
using Core.Domain;

namespace Infrastructure;

public static partial class XtreamApiSource
{
    // Usar somente o endpoint de catálogo que fornece a capa. A consulta de
    // categorias é auxiliar; uma entrada defeituosa não invalida as demais.
    internal static async IAsyncEnumerable<Channel> StreamSeriesArtworkAsync(string source,
        [EnumeratorCancellation] CancellationToken token, HttpClient? client=null)
    {
        var access=new Access(source);
        var http=client ?? Http;
        var categories=new Dictionary<string,string>(StringComparer.Ordinal);
        try
        {
            await foreach(var row in Array(http,access.Api("get_series_categories"),token).ConfigureAwait(false))
            {
                var id=Field(row,"category_id");
                if(id.Length>0) categories[id]=Text(row,"category_name");
                if(categories.Count>100000) break;
            }
        }
        catch(OperationCanceledException) when(token.IsCancellationRequested) { throw; }
        catch(Exception e) when(e is HttpRequestException or FormatException or System.Text.Json.JsonException or OperationCanceledException) { }
        await foreach(var row in Array(http,access.Api("get_series"),token).ConfigureAwait(false))
        {
            var id=Field(row,"series_id");
            var title=Text(row,"name");
            if(id.Length is <1 or >19 || !id.All(char.IsAsciiDigit) || title.Length==0) continue;
            var category=categories.GetValueOrDefault(Field(row,"category_id"),Text(row,"category_name"));
            yield return new Channel("xtream|series-index|"+id,title,category,"","",MediaKind.Series,
                Artwork(row,access.Endpoint,SeriesArtwork),Metadata(row));
        }
    }

    static readonly string[] EpisodeImageFields=["movie_image","thumbnail"];
    static EpisodeVisuals? ReadEpisodeVisuals(string seriesId,System.Text.Json.JsonElement episode,string episodeId,
        string backdrop,Uri endpoint)
    {
        string thumbnail="";
        if(episode.TryGetProperty("info",out var info) &&
            !IdConflicts(info,"series_id",seriesId) && !IdConflicts(info,"episode_id",episodeId))
            thumbnail=Artwork(info,endpoint,EpisodeImageFields);
        return thumbnail.Length==0 && backdrop.Length==0 ? null : new(seriesId,backdrop,thumbnail);
    }

    static readonly SemaphoreSlim SeriesDetailArtworkSlots=new(2,2);

    internal static async Task<string[]> FetchSeriesArtworkAlternativesAsync(string source,string seriesId,bool allowHttp,
        CancellationToken token,HttpClient? client=null)
    {
        var access=new Access(source);
        if(access.Endpoint.Scheme=="http" && !allowHttp) return [];
        if(seriesId.Length is <1 or >19 || !seriesId.All(char.IsAsciiDigit)) return [];
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(15));
        await SeriesDetailArtworkSlots.WaitAsync(deadline.Token).ConfigureAwait(false);
        try
        {
            var uri=access.Api("get_series_info",seriesId);
            using var doc=await Document(client ?? Http,uri,DetailLimit,deadline.Token).ConfigureAwait(false);
            var root=doc.RootElement;
            if(root.ValueKind!=System.Text.Json.JsonValueKind.Object) return [];
            root.TryGetProperty("info",out var info);
            if(IdConflicts(root,"series_id",seriesId) || IdConflicts(info,"series_id",seriesId)) return [];
            // Só imagens de nível de série, nunca imagens arbitrárias de episódios.
            return new[]{info,root}.SelectMany(item=>ArtworkCandidates(item,uri,SeriesArtwork))
                .Distinct(StringComparer.Ordinal).Take(8).ToArray();
        }
        finally { SeriesDetailArtworkSlots.Release(); }
    }

    // Somente rota explícita de episódio, com reconstrução exata do URL.
    // Não consultar outra origem ou uma credencial inferida de link genérico.
    internal static string? SeriesSourceFromMedia(string media,bool allowHttp)
    {
        try
        {
            if(!Uri.TryCreate(media,UriKind.Absolute,out var uri) || uri.Scheme is not ("http" or "https") ||
                (uri.Scheme=="http" && !allowHttp) || uri.UserInfo.Length!=0 || uri.Query.Length!=0 || uri.Fragment.Length!=0)
                return null;
            var parts=uri.AbsolutePath.Split('/');
            if(parts.Length<5 || parts[^4]!="series") return null;
            var file=parts[^1];
            int dot=file.LastIndexOf('.');
            if(dot<1) return null;
            var id=file[..dot]; var ext=file[(dot+1)..];
            if(id.Length>19 || !id.All(char.IsAsciiDigit) || ext.Length is <1 or >8 || !ext.All(char.IsAsciiLetterOrDigit)) return null;
            var root=uri.GetLeftPart(UriPartial.Authority)+string.Join("/",parts[..^4])+"/";
            var api=CreateLocation(root,Uri.UnescapeDataString(parts[^3]),Uri.UnescapeDataString(parts[^2]),allowHttp);
            return new Uri(new Access(api).Media("series",id,ext)).AbsoluteUri==uri.AbsoluteUri ? api : null;
        }
        catch(Exception e) when(e is FormatException or ArgumentException or InvalidOperationException) { return null; }
    }
}
