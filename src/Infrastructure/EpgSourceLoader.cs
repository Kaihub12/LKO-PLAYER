using System.Net;
using System.Net.Http.Headers;
using Core.Domain;

namespace Infrastructure;

public static class EpgSourceLoader
{
    public const int MaxBytes = 50 * 1024 * 1024;
    // Redirecionamentos são tratados explicitamente para não degradar HTTPS.
    static readonly HttpClient Http = new(new HttpClientHandler
    {
        AllowAutoRedirect = false, UseCookies = false,
        AutomaticDecompression = DecompressionMethods.None
    }) { Timeout = Timeout.InfiniteTimeSpan };

    public static bool IsRemote(string source) =>
        Uri.TryCreate(source, UriKind.Absolute, out var uri)
        && uri.Scheme is "http" or "https" && uri.Host.Length > 0
        && uri.UserInfo.Length == 0 && uri.Fragment.Length == 0;

    public static Task<EpgGuide> LoadUrlAsync(string source, CancellationToken token = default) =>
        LoadUrlAsync(source, Http, token);

    // Sobrecarga com transporte injetável para testes sem provedores reais.
    public static async Task<EpgGuide> LoadUrlAsync(string source, HttpClient http,
        CancellationToken token = default, int maxBytes = MaxBytes) =>
        (await FetchAsync(source, null, http, token, maxBytes).ConfigureAwait(false)).Guide
        ?? throw EpgGuideProblems.Error(EpgGuideProblem.Protocol);

    public static Task<EpgFetch> FetchAsync(string source, EpgValidators? validators,
        CancellationToken token = default) => FetchAsync(source, validators, Http, token);

    public static async Task<EpgFetch> FetchAsync(string source, EpgValidators? validators,
        HttpClient http, CancellationToken token = default, int maxBytes = MaxBytes)
    {
        ValidateLimit(maxBytes);
        if (!IsRemote(source)) throw EpgGuideProblems.Error(EpgGuideProblem.Address);
        var uri = new Uri(source);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        for (int redirects = 0; ; redirects++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            // Validadores só valem para o recurso exato que os forneceu.
            bool conditional = false;
            if (validators is not null && string.Equals(validators.Resource, uri.AbsoluteUri, StringComparison.Ordinal))
            {
                if (validators.ETag is { Length: <= 4096 } tag && EntityTagHeaderValue.TryParse(tag, out var parsed)
                    && parsed.Tag != "*")
                {
                    request.Headers.IfNoneMatch.Add(parsed);
                    conditional = true;
                }
                if (validators.LastModified is { } modified)
                {
                    request.Headers.IfModifiedSince = modified;
                    conditional = true;
                }
            }
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token)
                .ConfigureAwait(false);
            if ((int)response.StatusCode is 301 or 302 or 303 or 307 or 308)
            {
                if (redirects == 5 || response.Headers.Location is not Uri location
                    || !Uri.TryCreate(uri, location, out var next) || !IsRemote(next.AbsoluteUri)
                    || (uri.Scheme == "https" && next.Scheme != "https"))
                    throw EpgGuideProblems.Error(EpgGuideProblem.Redirect);
                uri = next;
                continue;
            }
            if (response.StatusCode == HttpStatusCode.NotModified)
            {
                if (!conditional) throw EpgGuideProblems.Error(EpgGuideProblem.Protocol);
                return new(null, validators!);
            }
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength > maxBytes)
                throw EpgGuideProblems.Error(EpgGuideProblem.InputLimit);
            if (response.Content.Headers.ContentEncoding.Any(e => !e.Equals("gzip", StringComparison.OrdinalIgnoreCase)
                    && !e.Equals("identity", StringComparison.OrdinalIgnoreCase)))
                throw EpgGuideProblems.Error(EpgGuideProblem.Encoding);
            await using var input = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            using var data = await ReadBoundedAsync(input, maxBytes, timeout.Token).ConfigureAwait(false);
            var guide = await Task.Run(() => Parse(data, token), token).ConfigureAwait(false);
            var etag = response.Headers.ETag?.ToString();
            if (etag?.Length > 4096) etag = null;
            return new(guide, new(uri.AbsoluteUri, etag, response.Content.Headers.LastModified));
        }
    }

    public static async Task<EpgGuide> LoadFileAsync(string path, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        await using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            bufferSize: 81920, useAsync: true);
        if (input.Length > MaxBytes) throw EpgGuideProblems.Error(EpgGuideProblem.InputLimit);
        using var data = await ReadBoundedAsync(input, MaxBytes, token).ConfigureAwait(false);
        return await Task.Run(() => Parse(data, token), token).ConfigureAwait(false);
    }

    static void ValidateLimit(int maxBytes)
    {
        if (maxBytes <= 0 || maxBytes > MaxBytes) throw new ArgumentOutOfRangeException(nameof(maxBytes));
    }

    static async Task<MemoryStream> ReadBoundedAsync(Stream input, int maxBytes, CancellationToken token)
    {
        var data = new MemoryStream();
        try
        {
            var buffer = new byte[81920];
            int count;
            while ((count = await input.ReadAsync(buffer.AsMemory(), token).ConfigureAwait(false)) > 0)
            {
                if (data.Length + count > maxBytes) throw EpgGuideProblems.Error(EpgGuideProblem.InputLimit);
                data.Write(buffer, 0, count);
            }
            token.ThrowIfCancellationRequested();
            data.Position = 0;
            return data;
        }
        catch
        {
            data.Dispose();
            throw;
        }
    }

    static EpgGuide Parse(MemoryStream data, CancellationToken token)
    {
        var first = data.ReadByte();
        var second = data.ReadByte();
        data.Position = 0;
        return XmlTvParser.Parse(data, gzip: first == 0x1f && second == 0x8b, cancellationToken: token);
    }

    public static string Describe(Exception error) => EpgGuideProblems.KnownMessage(error) ?? (error switch
    {
        HttpRequestException { StatusCode: HttpStatusCode.Unauthorized } => "Autenticação recusada pelo servidor do guia. Confira a autorização da fonte XMLTV.",
        HttpRequestException { StatusCode: HttpStatusCode.Forbidden } => "Acesso ao guia negado pelo servidor. Confira a autorização da fonte XMLTV.",
        HttpRequestException { StatusCode: HttpStatusCode.NotFound } => "Guia não encontrado. Confira o endereço.",
        HttpRequestException { StatusCode: HttpStatusCode.TooManyRequests } => "A fonte limitou as consultas ao guia. Aguarde antes de atualizar o EPG novamente.",
        HttpRequestException { StatusCode: { } code } when (int)code >= 500 => "O servidor do guia informou uma falha. Tente atualizar apenas o EPG mais tarde.",
        HttpRequestException => "Não foi possível obter o guia pela rede. Confira a conexão e o endereço XMLTV.",
        OperationCanceledException => "Tempo de download do guia esgotado.",
        FileNotFoundException or DirectoryNotFoundException => "Arquivo do guia não encontrado. Selecione novamente o XMLTV local.",
        UnauthorizedAccessException => "Sem permissão para ler o arquivo do guia. Selecione um XMLTV acessível.",
        IOException => "Falha de leitura do guia.",
        FormatException => "Não foi possível validar os dados do guia. Confira a fonte XMLTV.",
        Microsoft.Data.Sqlite.SqliteException => "Falha no armazenamento local do guia. Verifique o espaço disponível e tente novamente.",
        _ => "Não foi possível concluir a atualização do guia."
    });
}

// Não usar ToString de record para objetos que podem conter endereços de provedores.
public sealed class EpgValidators(string resource, string? etag, DateTimeOffset? lastModified)
{
    public string Resource { get; } = resource;
    public string? ETag { get; } = etag;
    public DateTimeOffset? LastModified { get; } = lastModified;
}
public sealed class EpgFetch(EpgGuide? guide, EpgValidators validators)
{
    public EpgGuide? Guide { get; } = guide;
    public EpgValidators Validators { get; } = validators;
}
