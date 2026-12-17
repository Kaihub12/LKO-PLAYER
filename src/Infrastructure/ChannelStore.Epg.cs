using Core.Domain;
using Microsoft.Data.Sqlite;

namespace Infrastructure;

public sealed record EpgImportResult(int Channels, int Programmes, int Skipped, int OutsideWindow);
public sealed record EpgLookup(bool HasGuide, EpgMatch Match, EpgNowNext Schedule);
public sealed record EpgPage(bool HasGuide, EpgMatch Match, IReadOnlyList<EpgProgramme> Programmes, bool HasMore);

public partial class ChannelStore
{
    static void MigrateEpg(SqliteConnection db)
    {
        using var tx = db.BeginTransaction();
        bool hasId;
        using (var infoCommand = Cmd(db, "PRAGMA table_info(channels)"))
        using (var info = infoCommand.ExecuteReader())
        {
            hasId = false;
            while (info.Read())
                if (info.GetString(1) == "tvg_id") hasId = true;
        }
        if (!hasId) Exec(db, "ALTER TABLE channels ADD COLUMN tvg_id TEXT NOT NULL DEFAULT ''");
        Exec(db, """
            CREATE TABLE IF NOT EXISTS epg_channels(row_id INTEGER PRIMARY KEY, external_id TEXT NOT NULL);
            CREATE INDEX IF NOT EXISTS epg_channel_id ON epg_channels(external_id);
            CREATE TABLE IF NOT EXISTS epg_names(row_id INTEGER NOT NULL, normalized TEXT NOT NULL);
            CREATE INDEX IF NOT EXISTS epg_name ON epg_names(normalized);
            CREATE TABLE IF NOT EXISTS epg_programmes(
                channel_id TEXT NOT NULL, starts INTEGER NOT NULL, ends INTEGER NOT NULL,
                title TEXT NOT NULL, description TEXT NOT NULL, CHECK(ends > starts)
            );
            CREATE INDEX IF NOT EXISTS epg_schedule ON epg_programmes(channel_id, starts);
            CREATE TABLE IF NOT EXISTS epg_source(
                id INTEGER PRIMARY KEY CHECK(id=1), revision TEXT NOT NULL,
                payload BLOB NOT NULL, checked_at INTEGER NOT NULL
            );
            """);
        if (Convert.ToInt64(Scalar(db, "PRAGMA user_version")) < 4)
            Exec(db, "PRAGMA user_version=4");
        tx.Commit();
    }

    // Um guia por lista. Importações manuais não salvas removem a fonte automática anterior.
    public EpgImportResult ReplaceEpg(EpgGuide guide, DateTimeOffset now, CancellationToken token = default) =>
        ReplaceEpgCore(guide, now, null, null, token);

    EpgImportResult ReplaceEpgCore(EpgGuide guide, DateTimeOffset now, EpgSubscription? subscription,
        string? expectedRevision, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(guide);
        token.ThrowIfCancellationRequested();
        var first = now.AddDays(-1);
        var last = now.AddDays(7);
        var programmes = guide.Programmes.Where(p => p.EndsUtc > first && p.StartsUtc < last).ToArray();
        if (programmes.Length == 0)
            throw EpgGuideProblems.Error(guide.Programmes.Count == 0 ? EpgGuideProblem.NoUsableProgrammes : EpgGuideProblem.NoProgrammesInPeriod);
        using var db = Open();
        using var tx = db.BeginTransaction();
        EnsureEpgRevision(db, expectedRevision);
        Exec(db, "DELETE FROM epg_names; DELETE FROM epg_programmes; DELETE FROM epg_channels");
        long row = 0;
        foreach (var channel in guide.Channels)
        {
            token.ThrowIfCancellationRequested();
            row++;
            using var c = Cmd(db, "INSERT INTO epg_channels(row_id,external_id) VALUES($p0,$p1)", row, channel.Id);
            c.ExecuteNonQuery();
            foreach (var name in channel.Names.Select(EpgGuide.NormalizeName).Where(n => n.Length > 0).Distinct())
            {
                using var n = Cmd(db, "INSERT INTO epg_names(row_id,normalized) VALUES($p0,$p1)", row, name);
                n.ExecuteNonQuery();
            }
        }
        using var insert = Cmd(db, """
            INSERT INTO epg_programmes(channel_id,starts,ends,title,description) VALUES($p0,$p1,$p2,$p3,$p4)
            """, "", 0L, 0L, "", "");
        insert.Prepare();
        foreach (var p in programmes)
        {
            token.ThrowIfCancellationRequested();
            insert.Parameters[0].Value = p.ChannelId;
            insert.Parameters[1].Value = p.StartsUtc.ToUnixTimeSeconds();
            insert.Parameters[2].Value = p.EndsUtc.ToUnixTimeSeconds();
            insert.Parameters[3].Value = p.Title;
            insert.Parameters[4].Value = p.Description;
            insert.ExecuteNonQuery();
        }
        SaveEpgSource(db, subscription, now);
        token.ThrowIfCancellationRequested();
        tx.Commit();
        return new(guide.Channels.Count, programmes.Length, guide.Skipped, guide.Programmes.Count - programmes.Length);
    }

    public EpgLookup LookupEpg(string? tvgId, string? name, DateTimeOffset now)
    {
        using var db = Open();
        using var tx = db.BeginTransaction(deferred: true);
        bool hasGuide = HasEpg(db);
        var match = MatchEpg(db, tvgId, name);
        if (match.ChannelId is not string id) return new(hasGuide, match, new([], []));
        var instant = now.ToUnixTimeSeconds();
        List<EpgProgramme> Read(string sql)
        {
            using var readerCommand = Cmd(db, sql, id, instant);
        using var reader = readerCommand.ExecuteReader();
            List<EpgProgramme> result = [];
            while (reader.Read())
                result.Add(new(id, DateTimeOffset.FromUnixTimeSeconds(reader.GetInt64(0)),
                    DateTimeOffset.FromUnixTimeSeconds(reader.GetInt64(1)), reader.GetString(2), reader.GetString(3)));
            return result;
        }
        var current = Read("""
            SELECT starts,ends,title,description FROM epg_programmes
            WHERE channel_id=$p0 AND starts<=$p1 AND ends>$p1 ORDER BY starts,ends,title
            """);
        var next = Read("""
            SELECT starts,ends,title,description FROM epg_programmes
            WHERE channel_id=$p0 AND starts=(
                SELECT MIN(starts) FROM epg_programmes WHERE channel_id=$p0 AND starts>$p1
            ) ORDER BY ends,title
            """);
        return new(hasGuide, match, new(current, next));
    }

    static bool HasEpg(SqliteConnection db) =>
        Convert.ToInt64(Scalar(db, "SELECT EXISTS(SELECT 1 FROM epg_channels)")) != 0;

    static EpgMatch MatchEpg(SqliteConnection db, string? tvgId, string? name)
    {
        var id = tvgId?.Trim();
        if (string.IsNullOrEmpty(id))
        {
            using var names = Cmd(db, """
                SELECT DISTINCT c.external_id FROM epg_names n JOIN epg_channels c ON c.row_id=n.row_id
                WHERE n.normalized=$p0 LIMIT 2
                """, EpgGuide.NormalizeName(name ?? "")).ExecuteReader();
            if (!names.Read()) return new(EpgMatchStatus.NotFound);
            id = names.GetString(0);
            if (names.Read()) return new(EpgMatchStatus.Ambiguous);
        }
        var count = Convert.ToInt64(Scalar(db, "SELECT COUNT(*) FROM epg_channels WHERE external_id=$p0", id));
        return count == 1 ? new(EpgMatchStatus.Matched, id)
            : new(count == 0 ? EpgMatchStatus.NotFound : EpgMatchStatus.Ambiguous);
    }

    // Intervalo semiaberto: inclui programas já iniciados que ainda não terminaram.
    // Limites e ordenação determinística evitam carregar um guia inteiro na interface.
    public EpgPage ReadEpgPage(string? tvgId, string? name, DateTimeOffset start, DateTimeOffset end,
        int offset = 0, int limit = 100)
    {
        if (end <= start || end - start > TimeSpan.FromDays(1))
            throw new ArgumentOutOfRangeException(nameof(end));
        if (offset < 0 || offset > XmlTvParser.MaxEntries)
            throw new ArgumentOutOfRangeException(nameof(offset));
        if (limit < 1 || limit > 100)
            throw new ArgumentOutOfRangeException(nameof(limit));

        using var db = Open();
        using var tx = db.BeginTransaction(deferred: true);
        var hasGuide = HasEpg(db);
        var match = MatchEpg(db, tvgId, name);
        if (match.ChannelId is not string id) return new(hasGuide, match, [], false);
        using var reader = Cmd(db, """
            SELECT starts,ends,title,description FROM epg_programmes
            WHERE channel_id=$p0 AND starts<$p1 AND ends>$p2
            ORDER BY starts,ends,title,rowid LIMIT $p3 OFFSET $p4
            """, id, end.ToUnixTimeSeconds(), start.ToUnixTimeSeconds(), limit + 1, offset).ExecuteReader();
        List<EpgProgramme> rows = [];
        while (reader.Read())
            rows.Add(new(id, DateTimeOffset.FromUnixTimeSeconds(reader.GetInt64(0)),
                DateTimeOffset.FromUnixTimeSeconds(reader.GetInt64(1)), reader.GetString(2), reader.GetString(3)));
        bool more = rows.Count > limit;
        if (more) rows.RemoveAt(limit);
        return new(hasGuide, match, rows, more);
    }
}
