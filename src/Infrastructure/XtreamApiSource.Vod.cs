using System.Security.Cryptography;
using System.Text;
using Core.Domain;

namespace Infrastructure;

public sealed class ProviderMovieInfo(string artwork,ContentMetadata metadata)
{
    public string Artwork { get; } = artwork;
    public ContentMetadata Metadata { get; } = metadata;
}

public static partial class XtreamApiSource
{
    sealed record CachedInfo(ProviderMovieInfo? Info,DateTimeOffset Expires);
    static readonly BoundedLruCache<CachedInfo> VodFailures = new(128 * 1024);
    public static void ClearMovieInfoFailures() => VodFailures.Clear();
    static readonly BoundedLruCache<CachedInfo> VodCache = new(2 * 1024 * 1024);
    static readonly SemaphoreSlim[] VodKeys = Enumerable.Range(0,32).Select(_=>new SemaphoreSlim(1,1)).ToArray();
    static readonly SemaphoreSlim VodSlots = new(2,2);

    // Apenas fontes lembradas reconhecíveis e URLs de filme exatamente vinculadas à mesma conta.
    // Não adivinhar a API de um endereço M3U genérico nem encaminhar credenciais entre servidores.
    // A rota Xtream explícita já contém as credenciais do próprio fluxo. Só consultar
    // a mesma origem e caminho base, nunca inferir a partir de URL genérica.
    public static string? MovieSourceFromMedia(string media,bool allowHttp)
    {
        try
        {
            if(!Uri.TryCreate(media,UriKind.Absolute,out var uri) || uri.Scheme is not ("http" or "https") ||
                (uri.Scheme=="http" && !allowHttp) || uri.UserInfo.Length!=0 || uri.Query.Length!=0 || uri.Fragment.Length!=0) return null;
            var segments=uri.AbsolutePath.Split('/');
            if(segments.Length<5 || segments[^4]!="movie") return null;
            var root=uri.GetLeftPart(UriPartial.Authority)+string.Join("/",segments[..^4])+"/";
            var source=CreateLocation(root,Uri.UnescapeDataString(segments[^3]),Uri.UnescapeDataString(segments[^2]),allowHttp);
            return MovieInfoEndpoint(source,media,allowHttp) is null ? null : source;
        }
        catch(Exception e) when(e is FormatException or ArgumentException or InvalidOperationException) { return null; }
    }

    public static string? MovieInfoEndpoint(string source,string media,bool allowHttp)
    {
        try
        {
            if (!Uri.TryCreate(source,UriKind.Absolute,out var endpoint) ||
                endpoint.Scheme is not ("http" or "https") || endpoint.UserInfo.Length != 0 ||
                endpoint.Fragment.Length != 0 || (endpoint.Scheme == "http" && !allowHttp)) return null;
            if (!IsLocation(source))
            {
                if (!endpoint.AbsolutePath.EndsWith("/get.php",StringComparison.OrdinalIgnoreCase)) return null;
                var fields = new Dictionary<string,string>(StringComparer.Ordinal);
                foreach (var part in endpoint.Query.TrimStart('?').Split('&'))
                {
                    var pair = part.Split('=',2);
                    if (pair.Length != 2 || !fields.TryAdd(pair[0],Uri.UnescapeDataString(pair[1]))) return null;
                }
                if (!fields.TryGetValue("username",out var user) || !fields.TryGetValue("password",out var pass)) return null;
                var server = endpoint.GetLeftPart(UriPartial.Authority)+endpoint.AbsolutePath[..^"get.php".Length];
                source = CreateLocation(server,user,pass,allowHttp);
            }
            var access = new Access(source);
            if (!Uri.TryCreate(media,UriKind.Absolute,out var movie) || movie.Query.Length != 0 ||
                movie.Fragment.Length != 0 || movie.UserInfo.Length != 0) return null;
            var file = movie.Segments.LastOrDefault() ?? "";
            var dot = file.LastIndexOf('.');
            if (dot < 1) return null;
            var id = file[..dot];
            var ext = file[(dot+1)..];
            if (id.Length > 19 || !id.All(char.IsAsciiDigit) || ext.Length is < 1 or > 8 ||
                !ext.All(char.IsAsciiLetterOrDigit)) return null;
            if (!string.Equals(new Uri(access.Media("movie",id,ext)).AbsoluteUri,movie.AbsoluteUri,StringComparison.Ordinal))
                return null;
            return access.Endpoint.AbsoluteUri+"&action=get_vod_info&vod_id="+id;
        }
        catch (Exception error) when (error is FormatException or ArgumentException or InvalidOperationException) { return null; }
    }

    public static async Task<ProviderMovieInfo?> FetchMovieInfoAsync(string source,string media,bool allowHttp,
        CancellationToken ct=default,HttpClient? client=null)
    {
        var location = MovieInfoEndpoint(source,media,allowHttp);
        if (location is null) return null;
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(location)));
        var gate = VodKeys[Convert.ToInt32(key[..2],16)%VodKeys.Length];
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        await gate.WaitAsync(timeout.Token).ConfigureAwait(false);
        bool acquired = false;
        try
        {
            if (client is null && VodCache.TryGet(key,out var cached) && cached is not null &&
                cached.Expires > DateTimeOffset.UtcNow) return cached.Info;
            if (client is null && VodFailures.TryGet(key,out var failure) && failure is not null && failure.Expires>DateTimeOffset.UtcNow) return null;
            await VodSlots.WaitAsync(timeout.Token).ConfigureAwait(false);
            acquired = true;
            var uri = new Uri(location);
            using var doc = await Document(client ?? Http,uri,DetailLimit,timeout.Token).ConfigureAwait(false);
            var root=doc.RootElement;
            if(root.ValueKind!=System.Text.Json.JsonValueKind.Object) return null;
            root.TryGetProperty("info",out var info);
            root.TryGetProperty("movie_data",out var movieData);
            string[] fields=["movie_image","cover_big","cover","stream_icon","poster","image","poster_url","cover_url","logo","icon"];
            var artwork = Artwork(info,uri,fields);
            if(artwork.Length==0) artwork=Artwork(movieData,uri,fields);
            if(artwork.Length==0) artwork=Artwork(root,uri,fields);
            string Pick(string field)
            {
                foreach(var item in new[]{info,movieData,root})
                    if(Field(item,field) is { Length: > 0 } value) return value;
                return "";
            }
            var metadata = ContentMetadata.FromSource(
                Pick("plot") is { Length: > 0 } plot ? plot : Pick("description"),
                Pick("year") is { Length: > 0 } year ? year : Pick("releasedate").Split('-')[0]);
            var result = new ProviderMovieInfo(artwork,metadata);
            if (client is null && (artwork.Length>0 || metadata.Synopsis.Length>0 || metadata.Year is not null))
                VodCache.Put(key,new(result,DateTimeOffset.UtcNow.AddMinutes(15)),256L+2L*(artwork.Length+metadata.Synopsis.Length));
            else if (client is null) VodFailures.Put(key,new(null,DateTimeOffset.UtcNow.AddMinutes(2)),128);
            return result;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception) when (client is null)
        {
            if (!ct.IsCancellationRequested) VodFailures.Put(key,new(null,DateTimeOffset.UtcNow.AddSeconds(45)),128);
            return null;
        }
        finally { if (acquired) VodSlots.Release(); gate.Release(); }
    }
}
