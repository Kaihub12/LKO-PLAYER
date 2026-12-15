using Core.Domain;
using Microsoft.Data.Sqlite;

namespace Infrastructure;

public sealed record EpgGridChannel(ChannelRow Channel, EpgMatch Match,
    IReadOnlyList<EpgProgramme> Programmes, bool Truncated);
public sealed record EpgGridPage(bool HasGuide, IReadOnlyList<EpgGridChannel> Channels, bool HasMore);

public partial class ChannelStore
{
    public const int EpgGridPageSize = 20;
    public const int EpgGridProgrammeLimit = 50;

    public List<string> EpgGroups()
    {
        using var db=Open();
        using var cmd=Cmd(db,"SELECT DISTINCT grp FROM channels WHERE grp<>'' AND media_kind NOT IN ($p0,$p1) ORDER BY grp",
            (int)MediaKind.Movie,(int)MediaKind.Series);
        using var reader=cmd.ExecuteReader();
        List<string> result=[];
        while(reader.Read()) result.Add(reader.GetString(0));
        return result;
    }

    // Uma transação de leitura mantém catálogo, vínculos e programação no mesmo snapshot.
    public EpgGridPage ReadEpgGrid(string text, string group, bool favorites, DateTimeOffset start,
        DateTimeOffset end, int offset = 0, CancellationToken token = default)
    {
        if (end <= start || end - start > TimeSpan.FromHours(6))
            throw new ArgumentOutOfRangeException(nameof(end));
        if (offset < 0) throw new ArgumentOutOfRangeException(nameof(offset));
        token.ThrowIfCancellationRequested();
        var match = string.Join(" ", text.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(w => $"\"{w.Replace("\"", "\"\"")}\"*"));
        using var db = Open();
        using var tx = db.BeginTransaction(deferred: true);
        var hasGuide = HasEpg(db);
        var sql = ChannelSelect + " WHERE c.media_kind NOT IN ($p4,$p5)";
        if (match.Length > 0) sql += " AND c.id IN (SELECT rowid FROM search WHERE search MATCH $p0)";
        if (group.Length > 0) sql += " AND c.grp=$p1";
        if (favorites) sql += " AND f.key IS NOT NULL";
        List<ChannelRow> channels = [];
        using (var cmd = Cmd(db, sql + " ORDER BY c.id LIMIT $p2 OFFSET $p3",
            match, group, EpgGridPageSize + 1, offset, (int)MediaKind.Movie,(int)MediaKind.Series))
        using (var reader = cmd.ExecuteReader())
            while (reader.Read()) channels.Add(ReadRow(reader));
        bool more = channels.Count > EpgGridPageSize;
        if (more) channels.RemoveAt(EpgGridPageSize);
        List<EpgGridChannel> rows = [];
        // Vários itens de catálogo podem compartilhar um mesmo tvg-id: reutilizar a consulta.
        Dictionary<string, (IReadOnlyList<EpgProgramme> Programmes, bool Truncated)> cache = new(StringComparer.Ordinal);
        foreach (var channel in channels)
        {
            token.ThrowIfCancellationRequested();
            var link = MatchEpg(db, channel.TvgId, channel.Name);
            if (link.ChannelId is not string id)
            {
                rows.Add(new(channel, link, [], false));
                continue;
            }
            if (!cache.TryGetValue(id, out var result))
            {
                List<EpgProgramme> programmes = [];
                using var cmd = Cmd(db, """
                    SELECT starts,ends,title,description FROM epg_programmes
                    WHERE channel_id=$p0 AND starts<$p1 AND ends>$p2
                    ORDER BY starts,ends,title,rowid LIMIT $p3
                    """, id, end.ToUnixTimeSeconds(), start.ToUnixTimeSeconds(), EpgGridProgrammeLimit + 1);
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                    programmes.Add(new(id, DateTimeOffset.FromUnixTimeSeconds(reader.GetInt64(0)),
                        DateTimeOffset.FromUnixTimeSeconds(reader.GetInt64(1)), reader.GetString(2), reader.GetString(3)));
                bool truncated = programmes.Count > EpgGridProgrammeLimit;
                if (truncated) programmes.RemoveAt(EpgGridProgrammeLimit);
                result = (programmes.AsReadOnly(), truncated);
                cache.Add(id, result);
            }
            rows.Add(new(channel, link, result.Programmes, result.Truncated));
        }
        token.ThrowIfCancellationRequested();
        return new(hasGuide, rows.AsReadOnly(), more);
    }
}
