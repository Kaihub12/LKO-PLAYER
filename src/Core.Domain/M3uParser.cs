using System.Text.RegularExpressions;
namespace Core.Domain;

public static partial class M3uParser
{
    public const int MaxItems = 100_000;
    [GeneratedRegex("([\\w-]+)=\"([^\"]*)\"")] private static partial Regex Attr();

    public static List<Channel> Parse(TextReader reader)
    {
        var list = new List<Channel>();
        string? name = null; string group = "", id = "", type = "";
        while (reader.ReadLine() is { } raw)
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
                    if (list.Count >= MaxItems) throw new FormatException("A lista excede 100 mil itens.");
                    list.Add(new($"{id}|{name}|{group}", name, group, line, id.Trim(), MediaClassifier.Classify(group, line, type)));
                }
                name = null; group = id = type = "";
            }
        }
        return list.Count > 0 ? list : throw new FormatException("Nenhum canal válido encontrado.");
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
