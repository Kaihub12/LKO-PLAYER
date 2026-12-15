using System.Net;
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
        CancellationToken token = default, int maxBytes = MaxBytes)
    {
        ValidateLimit(maxBytes);
        if (!IsRemote(source)) throw new FormatException("Use um endereço HTTP ou HTTPS válido, sem usuário/senha embutidos ou fragmento.");
        var uri = new Uri(source);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        for (int redirects = 0; ; redirects++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token)
                .ConfigureAwait(false);
            if ((int)response.StatusCode is 301 or 302 or 303 or 307 or 308)
            {
                if (redirects == 5 || response.Headers.Location is not Uri location
                    || !Uri.TryCreate(uri, location, out var next) || !IsRemote(next.AbsoluteUri)
                    || (uri.Scheme == "https" && next.Scheme != "https"))
                    throw new FormatException("Redirecionamento do guia inválido ou inseguro.");
                uri = next;
                continue;
            }
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength > maxBytes)
                throw new FormatException("O guia excede o limite de download.");
            if (response.Content.Headers.ContentEncoding.Any(e => !e.Equals("gzip", StringComparison.OrdinalIgnoreCase)
                    && !e.Equals("identity", StringComparison.OrdinalIgnoreCase)))
                throw new FormatException("Codificação de conteúdo do guia não suportada.");
            await using var input = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            using var data = await ReadBoundedAsync(input, maxBytes, timeout.Token).ConfigureAwait(false);
            return await Task.Run(() => Parse(data, token), token).ConfigureAwait(false);
        }
    }

    public static async Task<EpgGuide> LoadFileAsync(string path, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        await using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            bufferSize: 81920, useAsync: true);
        if (input.Length > MaxBytes) throw new FormatException("Arquivo acima do limite de 50 MB.");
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
                if (data.Length + count > maxBytes) throw new FormatException("O guia excede o limite de leitura.");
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

    public static string Describe(Exception error) => error switch
    {
        HttpRequestException { StatusCode: HttpStatusCode.Unauthorized } => "Autenticação recusada pelo servidor do guia.",
        HttpRequestException { StatusCode: HttpStatusCode.Forbidden } => "Acesso ao guia negado pelo servidor.",
        HttpRequestException { StatusCode: HttpStatusCode.NotFound } => "Guia não encontrado. Confira o endereço.",
        HttpRequestException => "Falha na conexão ou resposta do servidor do guia.",
        OperationCanceledException => "Tempo de download do guia esgotado.",
        UnauthorizedAccessException => "Sem permissão para ler o arquivo.",
        IOException => "Falha de leitura do guia.",
        FormatException => "Guia inválido, redirecionamento não permitido, limite excedido ou datas fora do período.",
        _ => "Não foi possível salvar o guia."
    };
}
