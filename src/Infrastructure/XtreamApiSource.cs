using System.Globalization;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Core.Domain;

namespace Infrastructure;

// Cliente para fontes autorizadas. Nunca segue redirects da API com credenciais.
public static partial class XtreamApiSource
{
    const long ListLimit = 256L * 1024 * 1024;
    const long DetailLimit = 8L * 1024 * 1024;
    static readonly HttpClient Http = new(new HttpClientHandler
    {
        AllowAutoRedirect = false, UseCookies = false, UseDefaultCredentials = false,
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli
    }) { Timeout = Timeout.InfiniteTimeSpan };

    public static string CreateLocation(string server, string username, string password, bool allowHttp = false)
    {
        var playlist = new Uri(XtreamPlaylist.Create(server, username, password, allowHttp));
        var builder = new UriBuilder(playlist)
        {
            Path = playlist.AbsolutePath[..^"get.php".Length] + "player_api.php",
            Query = "username=" + Uri.EscapeDataString(username) + "&password=" + Uri.EscapeDataString(password)
        };
        // Validação também garante que a fonte possa ser lembrada no SQLite.
        var location = builder.Uri.AbsoluteUri;
        if (location.Length > 8192) throw new FormatException("Endereço da fonte longo demais.");
        return location;
    }

    public static bool IsLocation(string location) =>
        Uri.TryCreate(location, UriKind.Absolute, out var uri) &&
        uri.Scheme is "http" or "https" && uri.AbsolutePath.EndsWith("/player_api.php", StringComparison.OrdinalIgnoreCase);

    sealed class Access
    {
        public Uri Endpoint { get; }
        readonly string _username, _password;
        public Access(string location)
        {
            if (!IsLocation(location)) throw new FormatException("Fonte Xtream inválida.");
            Endpoint = new Uri(location);
            if (Endpoint.UserInfo.Length != 0 || Endpoint.Fragment.Length != 0)
                throw new FormatException("Fonte Xtream inválida.");
            var fields = new Dictionary<string,string>(StringComparer.Ordinal);
            foreach (var field in Endpoint.Query.TrimStart('?').Split('&'))
            {
                var pair = field.Split('=',2);
                if (pair.Length != 2 || !fields.TryAdd(pair[0],Uri.UnescapeDataString(pair[1])))
                    throw new FormatException("Fonte Xtream inválida.");
            }
            if (fields.Count != 2 || !fields.TryGetValue("username",out var user) ||
                !fields.TryGetValue("password",out var pass))
                throw new FormatException("Informe a fonte pelo formulário Xtream.");
            _username = user; _password = pass;
            if (new[]{user,pass}.Any(s => string.IsNullOrWhiteSpace(s) || s.Length > 1024 ||
                s.Any(char.IsControl) || s is "." or ".."))
                throw new FormatException("Credenciais Xtream inválidas.");
        }
        public Uri Api(string? action = null, string? id = null)
        {
            if (action is null) return Endpoint;
            return new Uri(Endpoint.AbsoluteUri + "&action=" + action +
                (id is null ? "" : "&series_id=" + id));
        }
        public string Media(string kind, string id, string ext)
        {
            var root = Endpoint.GetLeftPart(UriPartial.Authority) +
                Endpoint.AbsolutePath[..^"player_api.php".Length];
            return root + kind + "/" + Uri.EscapeDataString(_username) + "/" +
                Uri.EscapeDataString(_password) + "/" + id + "." + ext;
        }
    }

    static string Field(JsonElement item, string name)
    {
        if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty(name,out var value)) return "";
        return value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" :
            value.ValueKind == JsonValueKind.Number ? value.GetRawText() : "";
    }
    static string Text(JsonElement item,string name) =>
        new string(Field(item,name).Take(4096).Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim();
    static string Id(JsonElement item,string name)
    {
        var id = Field(item,name);
        if (!ValidId(id))
            throw new FormatException("Identificador inválido na resposta Xtream.");
        return id;
    }
    static bool ValidId(string id) => id.Length is >= 1 and <= 19 && id.All(char.IsAsciiDigit);
    static bool ValidExtension(string ext) => ext.Length is >= 1 and <= 8 && ext.All(char.IsAsciiLetterOrDigit);

    static string Extension(JsonElement item)
    {
        var ext = Field(item,"container_extension").ToLowerInvariant();
        if (!ValidExtension(ext))
            throw new FormatException("Formato de mídia ausente ou inválido na resposta Xtream.");
        return ext;
    }
    static string Name(JsonElement item)
    {
        var name = Text(item,"name");
        if (name.Length == 0) throw new FormatException("Título ausente na resposta Xtream.");
        return name;
    }
    static ContentMetadata Metadata(JsonElement item)
    {
        var year = Field(item,"year");
        if (year.Length == 0) year = Field(item,"release_date");
        if (year.Length == 0) year = Field(item,"releasedate");
        if (year.Length >= 5 && year[4] == '-') year = year[..4];
        return ContentMetadata.FromSource(Field(item,"plot") is { Length: > 0 } plot ? plot :
            Field(item,"description"), year);
    }

    static bool IdConflicts(JsonElement item,string field,string requested) =>
        Field(item,field) is { Length: > 0 } supplied && supplied != requested;

    static readonly string[] SeriesArtwork = ["cover","cover_big","stream_icon","poster","movie_image","image","poster_url","cover_url"];
    static readonly string[] StreamArtwork = ["stream_icon","movie_image","cover_big","cover","poster","icon","logo","image","poster_url","cover_url"];

    static IEnumerable<string> ArtworkCandidates(JsonElement item,Uri endpoint,string[] fields)
    {
        if (item.ValueKind != JsonValueKind.Object) yield break;
        foreach (var field in fields)
        {
            if (!item.TryGetProperty(field,out var value)) continue;
            if (value.ValueKind == JsonValueKind.Array)
            {
                int inspected=0;
                foreach (var entry in value.EnumerateArray())
                {
                    if (++inspected>16) break;
                    if (entry.ValueKind==JsonValueKind.String &&
                        ArtworkAddress.ResolveProvider(entry.GetString() ?? "",endpoint) is { } candidate)
                        yield return candidate;
                }
            }
            else if (value.ValueKind==JsonValueKind.String &&
                ArtworkAddress.ResolveProvider(value.GetString() ?? "",endpoint) is { } address)
                yield return address;
        }
    }

    static string Artwork(JsonElement item,Uri endpoint,params string[] fields) =>
        ArtworkCandidates(item,endpoint,fields).FirstOrDefault() ?? "";

    public static async IAsyncEnumerable<Channel> StreamAsync(string location,
        [EnumeratorCancellation] CancellationToken ct = default,
        HttpClient? client = null, IProgress<string>? phase = null, bool deferredSeries = false,
        MediaKind? section = null)
    {
        if (section is not (null or MediaKind.Live or MediaKind.Movie or MediaKind.Series))
            throw new ArgumentOutOfRangeException(nameof(section));
        var access = new Access(location);
        var http = client ?? Http;
        phase?.Report("Validando acesso Xtream…");
        using (var auth = await Document(http,access.Api(),DetailLimit,ct).ConfigureAwait(false))
        {
            if (auth.RootElement.ValueKind != JsonValueKind.Object || !auth.RootElement.TryGetProperty("user_info",out var user) || !AccountAuthorized(user))
                throw new HttpRequestException("Autenticação recusada.",null,HttpStatusCode.Unauthorized);
        }

        long count = 0;
        foreach (var kind in new[]{MediaKind.Live,MediaKind.Movie,MediaKind.Series})
        {
            if (section.HasValue && section != kind) continue;
            string prefix = kind == MediaKind.Live ? "live" : kind == MediaKind.Movie ? "vod" : "series";
            string label = kind == MediaKind.Live ? "TV ao vivo" : kind == MediaKind.Movie ? "Filmes" : "Séries";
            phase?.Report("Importando " + label + "…");
            var categories = new Dictionary<string,string>(StringComparer.Ordinal);
            await foreach (var category in Array(http,access.Api("get_" + prefix + "_categories"),ct).ConfigureAwait(false))
            {
                var id = Field(category,"category_id");
                if (id.Length is <1 or >19 || !id.All(char.IsAsciiDigit)) continue;
                var name = Text(category,"category_name");
                if (name.Length > 0) categories[id] = name;
                else categories.TryAdd(id,name);
                if (categories.Count > 100000) throw new FormatException("Categorias Xtream demais.");
            }
            var action = kind == MediaKind.Series ? "get_series" : "get_" + prefix + "_streams";
            List<(JsonElement Item,string Title,string Group)> pending = [];
            int seriesDone = 0;
            await foreach (var item in Array(http,access.Api(action),ct).ConfigureAwait(false))
            {
                ct.ThrowIfCancellationRequested();
                var title = Name(item);
                if (!categories.TryGetValue(Field(item,"category_id"),out var group) || group.Length == 0)
                    group = NameCategory(item,label);
                if (kind != MediaKind.Series)
                {
                    var id = Id(item,"stream_id");
                    string tvg = kind == MediaKind.Live ? Text(item,"epg_channel_id") : "";
                    string ext = kind == MediaKind.Live ? "ts" : Extension(item);
                    if (++count > M3uParser.MaxItems) throw TooMany();
                    yield return new Channel($"xtream|{prefix}|{id}",title,group,
                        access.Media(kind == MediaKind.Live ? "live" : "movie",id,ext),tvg,kind,
                        Artwork(item,access.Endpoint,StreamArtwork),Metadata(item));
                    continue;
                }
                if (deferredSeries)
                {
                    if (++count > M3uParser.MaxItems) throw TooMany();
                    yield return new Channel("xtream|series-index|" + Id(item,"series_id"),title,group,"","",
                        MediaKind.Series,Artwork(item,access.Endpoint,SeriesArtwork),Metadata(item));
                    continue;
                }
                pending.Add((item,title,group));
                if (pending.Count < SeriesConcurrency) continue;
                foreach (var row in await ReadSeriesBatch(http,access,pending,ct).ConfigureAwait(false))
                {
                    if (++count > M3uParser.MaxItems) throw TooMany();
                    yield return row;
                }
                seriesDone += pending.Count;
                pending.Clear();
                phase?.Report($"Importando séries… {seriesDone:N0} títulos consultados");
            }
            if (pending.Count > 0)
            {
                foreach (var row in await ReadSeriesBatch(http,access,pending,ct).ConfigureAwait(false))
                {
                    if (++count > M3uParser.MaxItems) throw TooMany();
                    yield return row;
                }
                seriesDone += pending.Count;
                phase?.Report($"Importando séries… {seriesDone:N0} títulos consultados");
            }
        }
    }

    // Lotes pequenos: sem milhares de tarefas simultâneas; mantém a ordem original
    // e observa todas as tarefas antes de propagar uma falha à transação SQLite.
    const int SeriesConcurrency = 3;
    static async Task<Channel[]> ReadSeriesBatch(HttpClient http, Access access,
        List<(JsonElement Item,string Title,string Group)> pending,CancellationToken ct)
    {
        using var batch = CancellationTokenSource.CreateLinkedTokenSource(ct);
        async Task<List<Channel>> Read((JsonElement Item,string Title,string Group) entry)
        {
            try { return await ReadSeriesEpisodes(http,access,entry.Item,entry.Title,entry.Group,batch.Token).ConfigureAwait(false); }
            catch { batch.Cancel(); throw; }
        }
        var tasks = pending.Select(Read).ToArray();
        try
        {
            var results = await Task.WhenAll(tasks).ConfigureAwait(false);
            return results.SelectMany(rows=>rows).ToArray();
        }
        catch
        {
            ct.ThrowIfCancellationRequested();
            // Preservar a causa real, não a consequência de cancelar os outros pedidos.
            var failure = tasks.SelectMany(t=>t.Exception?.Flatten().InnerExceptions.AsEnumerable() ?? Enumerable.Empty<Exception>())
                .FirstOrDefault(e=>e is not OperationCanceledException);
            if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
            throw;
        }
    }

    static async Task<List<Channel>> ReadSeriesEpisodes(HttpClient http,Access access,
        JsonElement item,string title,string group,CancellationToken ct)
    {
        return await ReadSeriesEpisodesCore(http,access,Id(item,"series_id"),title,group,
            Artwork(item,access.Endpoint,SeriesArtwork),Metadata(item),ct,
            // Sem fonte lembrada, a importação substitui a biblioteca inteira.
            // Uma resposta parcial não deve autorizar a remoção dos dados antigos.
            () => throw new FormatException("Lista de episódios incompleta. A importação integral não foi aplicada.")).ConfigureAwait(false);
    }

    internal static Task<List<Channel>> FetchSeriesEpisodesAsync(string location,string seriesId,string title,string group,
        string artwork,ContentMetadata metadata,CancellationToken ct,HttpClient? client = null,Action? onPartial = null)
    {
        if (seriesId.Length is < 1 or > 19 || !seriesId.All(char.IsAsciiDigit)) throw new FormatException("Identificador inválido.");
        return ReadSeriesEpisodesCore(client ?? Http,new Access(location),seriesId,title,group,artwork,metadata,ct,onPartial);
    }

    static async Task<List<Channel>> ReadSeriesEpisodesCore(HttpClient http,Access access,string seriesId,
        string title,string group,string artwork,ContentMetadata metadata,CancellationToken ct,Action? onPartial)
    {
        bool partial = false;
        List<Channel> rows = [];
        var episodeIds = new Dictionary<string,(int Season,int Number,string Extension)>(StringComparer.Ordinal);
        using var details = await Document(http,access.Api("get_series_info",seriesId),DetailLimit,ct).ConfigureAwait(false);
        var root = details.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("episodes",out var seasons) ||
            seasons.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array))
            throw new FormatException("Episódios ausentes na resposta Xtream.");
        if (IdConflicts(root,"series_id",seriesId))
            throw new FormatException("Identidade da série divergente.");
        string backdrop = "";
        if (root.TryGetProperty("info",out var info))
        {
            if (IdConflicts(info,"series_id",seriesId))
                throw new FormatException("Identidade da série divergente.");
            if (Artwork(info,access.Endpoint,SeriesArtwork) is { Length: > 0 } cover) artwork = cover;
            backdrop = Artwork(info,access.Endpoint,"backdrop_path");
            var more = Metadata(info);
            metadata = new(more.Synopsis.Length > 0 ? more.Synopsis : metadata.Synopsis,more.Year ?? metadata.Year);
        }
        foreach (var (seasonKey,episode) in EnumerateEpisodes(seasons))
        {
            ct.ThrowIfCancellationRequested();
            if (IdConflicts(episode,"series_id",seriesId))
                throw new FormatException("Identidade da série divergente.");
            if (episode.ValueKind == JsonValueKind.Object &&
                episode.TryGetProperty("info",out var episodeInfo) && IdConflicts(episodeInfo,"series_id",seriesId))
            {
                // Metadados do episódio também podem denunciar associação a outra série.
                // Não oferecer esse item para reprodução, mesmo que o ID e formato sejam válidos.
                partial = true;
                continue;
            }
            var id = Field(episode,"id");
            var extension = Field(episode,"container_extension").ToLowerInvariant();
            var seasonValue = Field(episode,"season");
            if (seasonValue.Length == 0) seasonValue = seasonKey;
            if (!ValidId(id) || !ValidExtension(extension) || !int.TryParse(seasonValue,NumberStyles.None,CultureInfo.InvariantCulture,out int season) ||
                season is < 0 or > 999 ||
                !int.TryParse(Field(episode,"episode_num"),NumberStyles.None,CultureInfo.InvariantCulture,out int number) ||
                number is < 1 or > 9999)
            {
                // Metadados ausentes não identificam uma mídia reproduzível.
                // Não inferir formato, temporada ou ID; continuar com os demais.
                partial = true;
                continue;
            }
            var identity = (season,number,extension);
            if (!episodeIds.TryAdd(id,identity))
            {
                if (episodeIds[id] != identity)
                    throw new FormatException("Identificador de episódio associado a numerações ou formatos diferentes.");
                // A mesma mídia pode ser repetida no catálogo. Preservar a
                // primeira entrada; episódios com IDs diferentes são variantes.
                continue;
            }
            var episodeTitle = Text(episode,"title");
            var name = $"{title} S{season:D2}E{number:D2}" + (episodeTitle.Length == 0 ? "" : " · " + episodeTitle);
            rows.Add(new Channel($"xtream|series|{id}",name,group,access.Media("series",id,extension),
                "",MediaKind.Series,artwork,metadata)
            {
                Visuals = ReadEpisodeVisuals(seriesId,episode,id,backdrop,access.Endpoint)
            });
        }
        if (partial)
        {
            if (rows.Count == 0) throw new FormatException("Nenhum episódio com metadados válidos na resposta Xtream.");
            onPartial?.Invoke();
        }
        return rows;
    }


    static string NameCategory(JsonElement item,string fallback) =>
        Text(item,"category_name") is { Length: > 0 } name ? name : fallback;
    static FormatException TooMany() => new("A lista excede 2 milhões de itens.");

    // Aceita mapa por temporada, listas agrupadas e episódios planos com temporada
    // explícita. Nunca deduz a numeração pela posição na resposta.
    static IEnumerable<(string SeasonKey, JsonElement Episode)> EnumerateEpisodes(JsonElement seasons)
    {
        if (seasons.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in seasons.EnumerateObject())
            {
                if (property.Value.ValueKind == JsonValueKind.Array)
                {
                    foreach (var episode in property.Value.EnumerateArray()) yield return (property.Name,episode);
                }
                else if (property.Value.ValueKind == JsonValueKind.Object)
                {
                    // Em exportações associativas, a chave interna é apenas de
                    // indexação. A identidade e o episódio vêm do próprio registro.
                    foreach (var episode in property.Value.EnumerateObject()) yield return (property.Name,episode.Value);
                }
                else yield return (property.Name,property.Value);
            }
            yield break;
        }
        foreach (var entry in seasons.EnumerateArray())
        {
            if (entry.ValueKind == JsonValueKind.Object) yield return ("",entry);
            else if (entry.ValueKind == JsonValueKind.Array)
            {
                foreach (var episode in entry.EnumerateArray()) yield return ("",episode);
            }
            else yield return ("",entry);
        }
    }

    static async Task<JsonDocument> Document(HttpClient http,Uri url,long limit,CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(2));
        using var response = await http.GetAsync(url,HttpCompletionOption.ResponseHeadersRead,timeout.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > limit) throw new FormatException("Resposta Xtream muito grande.");
        await using var raw = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
        using var input = new LimitedStream(raw,limit);
        return await JsonDocument.ParseAsync(input,cancellationToken:timeout.Token).ConfigureAwait(false);
    }

    static async IAsyncEnumerable<JsonElement> Array(HttpClient http,Uri url,[EnumeratorCancellation] CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));
        using var response = await http.GetAsync(url,HttpCompletionOption.ResponseHeadersRead,timeout.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > ListLimit) throw new FormatException("Resposta Xtream muito grande.");
        await using var raw = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
        // O tempo de consulta de cada série e a gravação no SQLite não contam como inatividade de rede.
        timeout.CancelAfter(Timeout.InfiniteTimeSpan);
        using var input = new LimitedStream(raw,ListLimit);
        await foreach (var element in JsonSerializer.DeserializeAsyncEnumerable<JsonElement>(input,cancellationToken:timeout.Token).ConfigureAwait(false))
            yield return element;
    }

    sealed class LimitedStream(Stream source,long limit) : Stream
    {
        long _read;
        int Count(int n)
        {
            if ((_read += n) > limit) throw new FormatException("Resposta Xtream muito grande.");
            return n;
        }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer,int offset,int count) => Count(source.Read(buffer,offset,count));
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken ct = default)
        {
            using var idle = CancellationTokenSource.CreateLinkedTokenSource(ct);
            idle.CancelAfter(TimeSpan.FromMinutes(2));
            return Count(await source.ReadAsync(buffer,idle.Token).ConfigureAwait(false));
        }
        public override Task<int> ReadAsync(byte[] buffer,int offset,int count,CancellationToken ct) =>
            ReadAsync(buffer.AsMemory(offset,count),ct).AsTask();
        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset,SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer,int offset,int count) => throw new NotSupportedException();
    }
}
