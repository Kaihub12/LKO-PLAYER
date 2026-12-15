using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Core.Domain;

public sealed record EpgChannel(string Id, IReadOnlyList<string> Names);
public sealed record EpgProgramme(string ChannelId, DateTimeOffset StartsUtc, DateTimeOffset EndsUtc,
    string Title, string Description);
public enum EpgMatchStatus { Matched, NotFound, Ambiguous }
public sealed record EpgMatch(EpgMatchStatus Status, string? ChannelId = null);
public sealed record EpgNowNext(IReadOnlyList<EpgProgramme> Current, IReadOnlyList<EpgProgramme> Next);

public sealed class EpgGuide
{
    public IReadOnlyList<EpgChannel> Channels { get; }
    public IReadOnlyList<EpgProgramme> Programmes { get; }
    public int Skipped { get; }
    readonly Dictionary<string, EpgChannel[]> _ids;
    readonly Dictionary<string, string[]> _names;
    readonly Dictionary<string, EpgProgramme[]> _schedule;

    internal EpgGuide(List<EpgChannel> channels, List<EpgProgramme> programmes, int skipped)
    {
        Channels = channels.AsReadOnly();
        Programmes = programmes.AsReadOnly();
        Skipped = skipped;
        _ids = channels.GroupBy(c => c.Id, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);
        _names = channels.SelectMany(c => c.Names.Select(n => (Name: NormalizeName(n), c.Id)))
            .Where(x => x.Name.Length != 0).GroupBy(x => x.Name, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Id).Distinct(StringComparer.Ordinal).ToArray(),
                StringComparer.Ordinal);
        _schedule = programmes.GroupBy(p => p.ChannelId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.OrderBy(p => p.StartsUtc).ThenBy(p => p.EndsUtc).ToArray(),
                StringComparer.Ordinal);
    }

    public EpgMatch Match(string? tvgId, string? name)
    {
        // Um ID explícito desconhecido não é substituído silenciosamente por um nome.
        if (!string.IsNullOrWhiteSpace(tvgId)) return MatchId(tvgId.Trim());
        var normalized = NormalizeName(name ?? "");
        if (!_names.TryGetValue(normalized, out var ids)) return new(EpgMatchStatus.NotFound);
        return ids.Length == 1 ? MatchId(ids[0]) : new(EpgMatchStatus.Ambiguous);
    }

    EpgMatch MatchId(string id) => !_ids.TryGetValue(id, out var entries)
        ? new(EpgMatchStatus.NotFound)
        : entries.Length == 1 ? new(EpgMatchStatus.Matched, id) : new(EpgMatchStatus.Ambiguous);

    public EpgNowNext NowNext(string channelId, DateTimeOffset instant)
    {
        if (MatchId(channelId).Status != EpgMatchStatus.Matched ||
            !_schedule.TryGetValue(channelId, out var schedule))
            return new([], []);
        var current = schedule.Where(p => p.StartsUtc <= instant && instant < p.EndsUtc).ToArray();
        var next = schedule.FirstOrDefault(p => p.StartsUtc > instant);
        return new(current, next is null ? [] : schedule.Where(p => p.StartsUtc == next.StartsUtc).ToArray());
    }

    public static string NormalizeName(string name)
    {
        var sb = new StringBuilder(name.Length);
        foreach (char c in name.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sb.Append(char.ToUpperInvariant(c));
        return string.Join(" ", sb.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }
}

public static class XmlTvParser
{
    public const long MaxXmlCharacters = 32 * 1024 * 1024;
    public const int MaxEntries = 200_000;
    const int MaxField = 4096;

    public static EpgGuide Parse(Stream source, bool gzip = false, long maxCharacters = MaxXmlCharacters,
        int maxEntries = MaxEntries, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (maxCharacters <= 0 || maxCharacters > MaxXmlCharacters)
            throw new ArgumentOutOfRangeException(nameof(maxCharacters));
        if (maxEntries <= 0 || maxEntries > MaxEntries)
            throw new ArgumentOutOfRangeException(nameof(maxEntries));
        cancellationToken.ThrowIfCancellationRequested();
        using var expanded = gzip ? new GZipStream(source, CompressionMode.Decompress, leaveOpen: true) : null;
        try
        {
            using var reader = XmlReader.Create(expanded ?? source, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = maxCharacters,
                MaxCharactersFromEntities = 1024,
                CloseInput = false,
                IgnoreComments = true,
                IgnoreProcessingInstructions = true
            });
            if (reader.MoveToContent() != XmlNodeType.Element || reader.Name != "tv" || reader.NamespaceURI != "")
                throw new FormatException("O arquivo não contém uma raiz XMLTV válida.");
            List<EpgChannel> channels = [];
            List<EpgProgramme> programmes = [];
            int skipped = 0, entries = 0;
            while (reader.Read())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (reader.NodeType != XmlNodeType.Element || reader.Depth != 1 || reader.NamespaceURI != "" ||
                    reader.Name is not ("channel" or "programme")) continue;
                if (++entries > maxEntries) throw new FormatException("O guia excede o limite de registros.");
                using var subtree = reader.ReadSubtree();
                var node = XElement.Load(subtree);
                if (node.Name.LocalName == "channel")
                {
                    var id = Field(node.Attribute("id")?.Value);
                    if (id.Length == 0) { skipped++; continue; }
                    var names = node.Elements("display-name").Select(n => Field(n.Value))
                        .Where(n => n.Length > 0).Distinct(StringComparer.Ordinal).ToArray();
                    channels.Add(new(id, Array.AsReadOnly(names)));
                }
                else
                {
                    var id = Field(node.Attribute("channel")?.Value);
                    var title = Field(node.Elements("title").FirstOrDefault()?.Value);
                    if (id.Length == 0 || title.Length == 0 ||
                        !TryTime(node.Attribute("start")?.Value, out var start) ||
                        !TryTime(node.Attribute("stop")?.Value, out var stop) || stop <= start)
                    { skipped++; continue; }
                    programmes.Add(new(id, start, stop, title, Field(node.Elements("desc").FirstOrDefault()?.Value)));
                }
            }
            // Programas sem declaração de canal não podem ser associados com segurança.
            var known = channels.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
            skipped += programmes.RemoveAll(p => !known.Contains(p.ChannelId));
            return new(channels, programmes, skipped);
        }
        catch (XmlException) { throw new FormatException("XMLTV inválido ou acima do limite de expansão."); }
        catch (InvalidDataException) { throw new FormatException("Arquivo XMLTV compactado inválido."); }
    }

    static string Field(string? value)
    {
        var trimmed = value?.Trim() ?? "";
        // Não truncar identificadores: isso poderia criar colisões.
        return trimmed.Length <= MaxField ? trimmed : "";
    }

    static bool TryTime(string? raw, out DateTimeOffset utc)
    {
        utc = default;
        var value = raw?.Trim() ?? "";
        // XMLTV sem deslocamento explícito representa UTC. Datas parciais e abreviações
        // de fuso não são suficientemente precisas para uma grade.
        if (value.Length == 14) value += " +0000";
        if (value.Length != 20 || value[14] != ' ' || value[15] is not ('+' or '-')) return false;
        if (!DateTimeOffset.TryParseExact(value.Insert(18, ":"), "yyyyMMddHHmmss zzz",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)) return false;
        utc = parsed.ToUniversalTime();
        return true;
    }
}
