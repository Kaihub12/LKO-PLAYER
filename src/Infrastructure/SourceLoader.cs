using System.Text;
using Core.Domain;
namespace Infrastructure;

public static class SourceLoader
{
    const int MaxBytes = 50 * 1024 * 1024;
    static readonly HttpClient Http = new();

    public static async Task<List<Channel>> LoadAsync(string location, CancellationToken ct = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        await using var input = M3uParser.IsAllowed(location)
            ? await Http.GetStreamAsync(location, timeout.Token)
            : File.OpenRead(location);
        var data = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await input.ReadAsync(buffer, timeout.Token)) > 0)
        {
            if (data.Length + read > MaxBytes) throw new FormatException("A lista excede 50 MB.");
            data.Write(buffer, 0, read);
        }
        string text;
        try { text = new UTF8Encoding(false, true).GetString(data.ToArray()); }
        catch (DecoderFallbackException) { text = Encoding.Latin1.GetString(data.ToArray()); }
        return await Task.Run(() => M3uParser.Parse(new StringReader(text.TrimStart('\uFEFF'))), ct);
    }
}
