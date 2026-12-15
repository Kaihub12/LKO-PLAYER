using System.Text.RegularExpressions;
namespace Core.Domain;

public static partial class M3uParser
{
    public const int MaxItems = 250_000;
    [GeneratedRegex("([\\w-]+)=\"([^\"]*)\"")] private static partial Regex Attr();

    public static List<Channel> Parse(TextReader reader)
    {
        var parser = new Parser();
        while (reader.ReadLine() is { } raw) parser.Add(raw);
        return parser.Finish();
    }

    public static async Task<List<Channel>> ParseAsync(IAsyncEnumerable<string> lines, CancellationToken ct = default)
    {
        var parser = new Parser();
        await foreach (var line in lines.WithCancellation(ct).ConfigureAwait(false))
        {
            ct.ThrowIfCancellationRequested();
            parser.Add(line);
        }
        ct.ThrowIfCancellationRequested();
        return parser.Finish();
    }

    sealed class Parser
    {
        readonly List<Channel> list = [];
        string? name; string group = "", id = "", type = "";

        public void Add(string raw)
        {
            var line = raw.Trim();
            if (line.StartsWith("#EXT-X-"))
                throw new FormatException("É um manifesto HLS (um fluxo), não uma lista de canais.");
            if (line.StartsWith("#EXTINF"))
            {
                var comma = TitleComma(line);
                var attrs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (Match m in Attr().Matches(comma < 0 ? line : line[..comma]))
                    attrs[m.Groups[1].Value] = m.Groups[2].Value;
                name = comma < 0 ? "" : line[(comma + 1)..].Trim();
                if (name.Length == 0) name = attrs.GetValueOrDefault("tvg-name", "Sem nome");
                group = attrs.GetValueOrDefault("group-title", "");
                id = attrs.GetValueOrDefault("tvg-id", "");
                type = attrs.GetValueOrDefault("tvg-type", attrs.GetValueOrDefault("type", ""));
            }
            else if (line.StartsWith("#EXTGRP:")) group = line[8..].Trim();
            else if (line.Length > 0 && line[0] != '#' && name != null)
            {
                if (IsAllowed(line))
                {
                    if (list.Count >= MaxItems) throw new FormatException("A lista excede 250 mil itens.");
                    list.Add(new($"{id}|{name}|{group}", name, group, line, id.Trim(), MediaClassifier.Classify(group, line, type)));
                }
                name = null; group = id = type = "";
            }
        }
        public List<Channel> Finish() => list.Count > 0 ? list : throw new FormatException("Nenhum canal válido encontrado.");
    }

    public static bool IsAllowed(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme is "http" or "https";

    private static int TitleComma(string s)
    {
        var quoted = false;
        for (var i = 0; i < s.Length; i++)
            if (s[i] == '"') quoted = !quoted;
            else if (s[i] == ',' && !quoted) return i;
        return -1;
    }
}
