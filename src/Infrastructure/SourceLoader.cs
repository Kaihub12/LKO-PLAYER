using System.Text;
using System.Runtime.CompilerServices;
using Core.Domain;
namespace Infrastructure;

public static class SourceLoader
{
    public const long MaxBytes = 256L * 1024 * 1024;
    public const int MaxLineBytes = 1024 * 1024;
    static readonly UTF8Encoding Utf8 = new(false, true);
    static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };

    public static async Task<List<Channel>> LoadAsync(string location, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(location)) throw new FormatException("Informe um arquivo ou endereço de lista.");
        if (location.Contains("://") && !M3uParser.IsAllowed(location))
            throw new FormatException("Use um endereço HTTP ou HTTPS ou selecione um arquivo local.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));
        if (M3uParser.IsAllowed(location))
        {
            using var response = await Http.GetAsync(location, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength > MaxBytes) throw TooLarge();
            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            return await LoadStreamAsync(stream, timeout.Token).ConfigureAwait(false);
        }
        await using var input = new FileStream(location, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        if (input.Length > MaxBytes) throw TooLarge();
        return await LoadStreamAsync(input, timeout.Token).ConfigureAwait(false);
    }

    // A fonte é processada em blocos, sem cópia integral em RAM ou arquivo temporário com credenciais.
    public static Task<List<Channel>> LoadStreamAsync(Stream input, CancellationToken ct = default,
        long maxBytes = MaxBytes)
    {
        if (maxBytes <= 0 || maxBytes > MaxBytes) throw new ArgumentOutOfRangeException(nameof(maxBytes));
        return M3uParser.ParseAsync(ReadLines(input, maxBytes, ct), ct);
    }

    static FormatException TooLarge() => new("A lista excede o limite de 256 MiB (ou o limite configurado).");

    static async IAsyncEnumerable<string> ReadLines(Stream input, long limit,
        [EnumeratorCancellation] CancellationToken ct)
    {
        var buffer = new byte[81920];
        using var line = new MemoryStream();
        long total = 0;
        bool first = true;
        int read;
        while ((read = await input.ReadAsync(buffer.AsMemory(), ct).ConfigureAwait(false)) > 0)
        {
            total += read;
            if (total > limit) throw TooLarge();
            for (int pos = 0; pos < read;)
            {
                ct.ThrowIfCancellationRequested();
                int newline = Array.IndexOf(buffer, (byte)10, pos, read - pos);
                int end = newline < 0 ? read : newline;
                if (line.Length + end - pos > MaxLineBytes)
                    throw new FormatException("Uma linha da lista excede 1 MiB.");
                line.Write(buffer, pos, end - pos);
                pos = newline < 0 ? read : end + 1;
                if (newline < 0) continue;
                yield return Decode(line, first);
                first = false;
                line.SetLength(0);
            }
        }
        ct.ThrowIfCancellationRequested();
        if (line.Length > 0) yield return Decode(line, first);
    }

    static string Decode(MemoryStream line, bool first)
    {
        string value;
        try { value = Utf8.GetString(line.GetBuffer(), 0, (int)line.Length); }
        catch (DecoderFallbackException) { value = Encoding.Latin1.GetString(line.GetBuffer(), 0, (int)line.Length); }
        return first ? value.TrimStart('\uFEFF') : value;
    }
}
