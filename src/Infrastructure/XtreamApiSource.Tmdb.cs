using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using Core.Domain;

namespace Infrastructure;

public static partial class XtreamApiSource
{
    sealed record TmdbPoster(string? Address,DateTimeOffset Expires);
    static readonly BoundedLruCache<TmdbPoster> TmdbPosters = new(256 * 1024);

    // Opt-in. Somente o ID de filme declarado pelo provedor sai do computador.
    // Não pesquisar por título, reutilizar a URL do provedor ou seguir redirecionamentos com o token.
    public static async Task<string?> TmdbMoviePosterAsync(ProviderMovieInfo info,string? readToken,
        CancellationToken token,HttpClient? client = null)
    {
        if (info.TmdbId is not int id || string.IsNullOrWhiteSpace(readToken) ||
            readToken.Length>4096 || readToken.Any(char.IsWhiteSpace) || readToken.Any(char.IsControl)) return null;
        var movie = id.ToString(CultureInfo.InvariantCulture);
        var key = movie + "/" + info.Metadata.Year;
        var gate = VodKeys[id % VodKeys.Length];
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(6));
        await gate.WaitAsync(timeout.Token).ConfigureAwait(false);
        try
        {
            if (client is null && TmdbPosters.TryGet(key,out var hit) && hit is not null &&
                hit.Expires>DateTimeOffset.UtcNow) return hit.Address;
            await VodSlots.WaitAsync(timeout.Token).ConfigureAwait(false);
            string? address = null;
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get,"https://api.themoviedb.org/3/movie/"+movie);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer",readToken);
                using var response = await (client ?? Http).SendAsync(request,HttpCompletionOption.ResponseHeadersRead,
                    timeout.Token).ConfigureAwait(false);
                const int limit = 256 * 1024;
                if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength>limit) return null;
                await using var raw = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
                using var input = new LimitedStream(raw,limit);
                using var doc = await JsonDocument.ParseAsync(input,cancellationToken:timeout.Token).ConfigureAwait(false);
                var root = doc.RootElement;
                if (Field(root,"id")!=movie) return null;
                if (info.Metadata.Year is int year && !Field(root,"release_date").StartsWith(
                    year.ToString(CultureInfo.InvariantCulture)+"-",StringComparison.Ordinal)) return null;
                var path = Field(root,"poster_path");
                if (path.Length is < 6 or > 100 || path[0]!='/' || !path.EndsWith(".jpg",StringComparison.Ordinal) ||
                    !path[1..^4].All(char.IsAsciiLetterOrDigit)) return null;
                address = "https://image.tmdb.org/t/p/w342"+path;
                return address;
            }
            finally
            {
                VodSlots.Release();
                if (client is null && !token.IsCancellationRequested)
                    TmdbPosters.Put(key,new(address,DateTimeOffset.UtcNow.AddMinutes(address is null ? 2 : 60)),512);
            }
        }
        finally { gate.Release(); }
    }
}
