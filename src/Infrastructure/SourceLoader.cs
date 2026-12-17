using System.Text;
using System.Runtime.CompilerServices;
using Core.Domain;
namespace Infrastructure;

public sealed record ImportReadProgress(long Bytes, long? TotalBytes)
{
    public double? Percent => TotalBytes is > 0 ? Math.Clamp(100d * Bytes / TotalBytes.Value, 0, 100) : null;
}

public static class SourceLoader
{
    public const long MaxBytes = 1024L * 1024 * 1024;
    public const int MaxLineBytes = 1024 * 1024;
    static readonly UTF8Encoding Utf8 = new(false, true);
    // O limite de 1 GiB continua aplicado aos bytes descomprimidos em ReadLines.
    // HttpClient remove Content-Length quando descomprime, logo a barra fica indeterminada.
    static readonly HttpClient Http = new(new HttpClientHandler
    {
        AutomaticDecompression = System.Net.DecompressionMethods.GZip |
            System.Net.DecompressionMethods.Deflate | System.Net.DecompressionMethods.Brotli
    }) { Timeout = Timeout.InfiniteTimeSpan };

    public static async Task<List<Channel>> LoadAsync(string location, CancellationToken ct = default)
    {
        List<Channel> items = [];
        await foreach (var item in StreamAsync(location, ct).ConfigureAwait(false)) items.Add(item);
        return items;
    }

    public static async IAsyncEnumerable<Channel> StreamAsync(string location,
        [EnumeratorCancellation] CancellationToken ct = default, IProgress<ImportReadProgress>? progress = null)
    {
        if (string.IsNullOrWhiteSpace(location)) throw new FormatException("Informe um arquivo ou endereço de lista.");
        if (location.Contains("://") && !M3uParser.IsAllowed(location))
            throw new FormatException("Use um endereço HTTP ou HTTPS ou selecione um arquivo local.");
        if (XtreamApiSource.IsLocation(location))
        {
            await foreach (var channel in XtreamApiSource.StreamAsync(location,ct).ConfigureAwait(false)) yield return channel;
            yield break;
        }
        if (M3uParser.IsAllowed(location))
        {
            // Tempo limite da resposta inicial e de cada leitura, não da gravação no banco.
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromMinutes(2));
            using var response = await Http.GetAsync(location, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength > MaxBytes) throw TooLarge();
            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            timeout.CancelAfter(Timeout.InfiniteTimeSpan);
            await foreach (var channel in M3uParser.ParseItemsAsync(ReadLines(stream, MaxBytes, ct, response.Content.Headers.ContentLength, progress), ct,
                response.RequestMessage?.RequestUri ?? new Uri(location)).ConfigureAwait(false))
                yield return channel;
            yield break;
        }
        await using var input = new FileStream(location, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        if (input.Length > MaxBytes) throw TooLarge();
        await foreach (var channel in M3uParser.ParseItemsAsync(ReadLines(input, MaxBytes, ct, input.Length, progress), ct).ConfigureAwait(false))
            yield return channel;
    }

    // A fonte é processada em blocos, sem cópia integral em RAM ou arquivo temporário com credenciais.
    public static Task<List<Channel>> LoadStreamAsync(Stream input, CancellationToken ct = default,
        long maxBytes = MaxBytes)
    {
        if (maxBytes <= 0 || maxBytes > MaxBytes) throw new ArgumentOutOfRangeException(nameof(maxBytes));
        return M3uParser.ParseAsync(ReadLines(input, maxBytes, ct), ct);
    }

    static FormatException TooLarge() => new("A lista excede o limite de 1 GiB (ou o limite configurado).");

    static async IAsyncEnumerable<string> ReadLines(Stream input, long limit,
        [EnumeratorCancellation] CancellationToken ct, long? length = null,
        IProgress<ImportReadProgress>? progress = null)
    {
        ct.ThrowIfCancellationRequested();
        var buffer = new byte[81920];
        using var line = new MemoryStream();
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(ct);
        long total = 0;
        bool first = true, skipLf = false;
        long lastReport = Environment.TickCount64;
        progress?.Report(new(0, length));
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            // Um byte extra basta para distinguir uma fonte no limite de uma fonte maior.
            int requestBytes = (int)Math.Min(buffer.Length, limit - total + 1);
            int read;
            idle.CancelAfter(TimeSpan.FromMinutes(2));
            try
            {
                read = await input.ReadAsync(buffer.AsMemory(0, requestBytes), idle.Token).ConfigureAwait(false);
            }
            finally
            {
                idle.CancelAfter(Timeout.InfiniteTimeSpan);
            }
            // O cronômetro cobre só a leitura; nunca o processamento ou a gravação pelo consumidor.
            idle.Token.ThrowIfCancellationRequested();
            if (read == 0) break;
            total += read;
            if (total > limit) throw TooLarge();
            int pos = skipLf && buffer[0] == (byte)'\n' ? 1 : 0;
            skipLf = false;
            while (pos < read)
            {
                ct.ThrowIfCancellationRequested();
                int delimiter = buffer.AsSpan(pos, read - pos).IndexOfAny((byte)'\r', (byte)'\n');
                int end = delimiter < 0 ? read : pos + delimiter;
                if (line.Length + end - pos > MaxLineBytes)
                    throw new FormatException("Uma linha da lista excede 1 MiB.");
                int start = pos, count = end - pos;
                pos = end;
                if (delimiter < 0)
                {
                    line.Write(buffer, start, count);
                    continue;
                }
                pos++;
                if (buffer[end] == (byte)'\r')
                {
                    if (pos == read) skipLf = true;
                    else if (buffer[pos] == (byte)'\n') pos++;
                }
                if (line.Length == 0)
                {
                    // Linha inteira no mesmo bloco: decodificar sem copiá-la para o acumulador.
                    yield return Decode(buffer, start, count, first);
                }
                else
                {
                    line.Write(buffer, start, count);
                    yield return Decode(line.GetBuffer(), 0, (int)line.Length, first);
                    line.SetLength(0);
                }
                first = false;
            }
            if (progress is not null && Environment.TickCount64 - lastReport >= 200)
            {
                lastReport = Environment.TickCount64;
                progress.Report(new(total, length));
            }
        }
        ct.ThrowIfCancellationRequested();
        if (line.Length > 0) yield return Decode(line.GetBuffer(), 0, (int)line.Length, first);
        ct.ThrowIfCancellationRequested();
        progress?.Report(new(total, length));
    }

    static string Decode(byte[] buffer, int offset, int count, bool first)
    {
        string value;
        try { value = Utf8.GetString(buffer, offset, count); }
        catch (DecoderFallbackException) { value = Encoding.Latin1.GetString(buffer, offset, count); }
        return first ? value.TrimStart('\uFEFF') : value;
    }
}
