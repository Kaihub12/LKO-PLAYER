using System.Text.RegularExpressions;
using System.Runtime.CompilerServices;
namespace Core.Domain;

public static partial class M3uParser
{
    public const int MaxItems = 2_000_000;
    [GeneratedRegex("""(?:^|\s)([\w-]+)\s*=\s*(?:"([^"]*)"|'([^']*)'|((?![\w-]+\s*=)[^"'\s,][^\s,]*))""")]
    private static partial Regex Attr();

    public static List<Channel> Parse(TextReader reader)
    {
        var parser = new Parser();
        List<Channel> items = [];
        while (reader.ReadLine() is { } raw)
            if (parser.Add(raw) is { } channel) items.Add(channel);
        parser.Finish();
        return items;
    }

    public static async Task<List<Channel>> ParseAsync(IAsyncEnumerable<string> lines, CancellationToken ct = default)
    {
        List<Channel> items = [];
        await foreach (var channel in ParseItemsAsync(lines, ct).ConfigureAwait(false)) items.Add(channel);
        return items;
    }

    public static async IAsyncEnumerable<Channel> ParseItemsAsync(IAsyncEnumerable<string> lines,
        [EnumeratorCancellation] CancellationToken ct = default, Uri? artworkBase = null)
    {
        var parser = new Parser(artworkBase);
        await foreach (var line in lines.WithCancellation(ct).ConfigureAwait(false))
        {
            ct.ThrowIfCancellationRequested();
            if (parser.Add(line) is { } channel) yield return channel;
        }
        ct.ThrowIfCancellationRequested();
        parser.Finish();
    }

    sealed class Parser(Uri? artworkBase = null)
    {
        int count;
        string? name; string group = "", id = "", type = "", artwork = "";
        ContentMetadata? metadata;
        Dictionary<string, string> attrs = new(StringComparer.OrdinalIgnoreCase);

        public Channel? Add(string raw)
        {
            var line = raw.Trim();
            if (line.StartsWith("#EXT-X-"))
                throw new FormatException("É um manifesto HLS (um fluxo), não uma lista de canais.");
            if (line.StartsWith("#EXTINF"))
            {
                var comma = TitleComma(line);
                int attrLength = comma < 0 ? line.Length : comma;
                if (line.AsSpan(0, attrLength).Contains('='))
                {
                    ReadAttributes(line.AsSpan(0, attrLength), attrs);
                }
                name = comma < 0 ? "" : line.AsSpan(comma + 1).Trim().ToString();
                if (name.Length == 0) name = attrs.GetValueOrDefault("tvg-name", "Sem nome");
                group = attrs.GetValueOrDefault("group-title", "");
                id = attrs.GetValueOrDefault("tvg-id", "");
                type = attrs.GetValueOrDefault("tvg-type", attrs.GetValueOrDefault("type", ""));
                artwork = attrs.Count == 0 ? "" : ArtworkAddress.FromAttributes(attrs, artworkBase) ?? "";
                var synopsis = attrs.GetValueOrDefault("tvg-description", attrs.GetValueOrDefault("description", ""));
                var year = attrs.GetValueOrDefault("tvg-year", attrs.GetValueOrDefault("year", ""));
                metadata = synopsis.Length == 0 && year.Length == 0 ? null : ContentMetadata.FromSource(synopsis, year);
                if (metadata is { Synopsis.Length: 0, Year: null }) metadata = null;
                // Um cabeçalho incomum não deve manter um dicionário grande pelo restante da importação.
                if (attrs.Count > 128) attrs = new(StringComparer.OrdinalIgnoreCase);
                else attrs.Clear();
            }
            else if (line.StartsWith("#EXTGRP:")) group = line[8..].Trim();
            else if (line.Length > 0 && line[0] != '#' && name != null)
            {
                Channel? item = null;
                if (IsAllowed(line))
                {
                    if (count >= MaxItems) throw new FormatException("A lista excede 2 milhões de itens.");
                    count++;
                    item = new($"{id}|{name}|{group}", name, group, line, id.Trim(), MediaClassifier.Classify(group, line, type), artwork, metadata);
                }
                name = null; group = id = type = artwork = ""; metadata = null;
                return item;
            }
            return null;
        }
        public void Finish()
        {
            if (count == 0) throw new FormatException("Nenhum canal válido encontrado.");
        }
    }

    static void ReadAttributes(ReadOnlySpan<char> header, Dictionary<string, string> attributes)
    {
        var lookup = attributes.GetAlternateLookup<ReadOnlySpan<char>>();
        // O mesmo padrão valida os atributos, sem alocar Match/Group em cada ocorrência.
        foreach (var field in Attr().EnumerateMatches(header))
        {
            var raw = header.Slice(field.Index, field.Length).TrimStart();
            var equals = raw.IndexOf('=');
            var key = raw[..equals].TrimEnd();
            var value = raw[(equals + 1)..].TrimStart();
            if (value[0] is '"' or '\'') value = value[1..^1];
            lookup[key] = value.ToString();
        }
    }

    public static bool IsAllowed(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme is "http" or "https";

    private static int TitleComma(string s)
    {
        char quote = '\0';
        bool afterEquals = false;
        for (var i = 0; i < s.Length; i++)
        {
            var c = s[i];
            if (quote != '\0')
            {
                if (c == quote) quote = '\0';
                continue;
            }
            if (c == ',') return i;
            if (char.IsWhiteSpace(c)) continue;
            if (afterEquals && c is '"' or '\'') quote = c;
            afterEquals = c == '=';
        }
        return -1;
    }
}
