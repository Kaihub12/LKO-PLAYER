using Core.Domain;
using Microsoft.Data.Sqlite;

namespace Infrastructure;

public sealed record SeriesTitle(string Title, string Group, int Episodes, int Seasons, bool Favorite = false)
{
    public string Label => $"{Title} — {Episodes} episódio(s), {Seasons} temporada(s)" +
        (Group.Length == 0 ? "" : $" · {Group}");
}
public sealed record SeriesPage(IReadOnlyList<SeriesTitle> Titles, bool HasMore, long Ungrouped);
public sealed record SeriesGalleryPage(SeriesPage Grouped, IReadOnlyList<ChannelRow> LooseEpisodes, bool HasMore);
public sealed record EpisodeRow(ChannelRow Channel, int Season, int Episode)
{
    public string Label => $"E{Episode:D2} · {Channel.Label}" +
        (Channel.Progress is { } progress ? $" · {progress.TimeLabel}" : "");
}
public sealed record EpisodePage(IReadOnlyList<EpisodeRow> Episodes, bool HasMore);

public partial class ChannelStore
{
    public const int SeriesPageSize = 50;
    public const int EpisodePageSize = 100;

    static void MigrateSeries(SqliteConnection db)
    {
        using var tx = db.BeginTransaction();
        Exec(db, """
            CREATE TABLE IF NOT EXISTS series_episodes(
                channel_id INTEGER PRIMARY KEY, series_title TEXT NOT NULL, normalized_title TEXT NOT NULL,
                season INTEGER NOT NULL, episode INTEGER NOT NULL
            );
            CREATE INDEX IF NOT EXISTS series_title_order ON series_episodes(series_title,season,episode,channel_id);
            CREATE TABLE IF NOT EXISTS series_favorites(
                series_title TEXT NOT NULL, grp TEXT NOT NULL,
                PRIMARY KEY(series_title,grp)
            );
            """);
        // Colunas opcionais: snapshots antigos seguem legíveis e migram na abertura local.
        HashSet<string> cols = new(StringComparer.OrdinalIgnoreCase);
        using (var cmd = Cmd(db, "PRAGMA table_info(series_episodes)"))
        using (var reader = cmd.ExecuteReader())
            while (reader.Read()) cols.Add(reader.GetString(1));
        if (!cols.Contains("visual_series_id")) Exec(db,"ALTER TABLE series_episodes ADD COLUMN visual_series_id TEXT");
        if (!cols.Contains("backdrop")) Exec(db,"ALTER TABLE series_episodes ADD COLUMN backdrop BLOB");
        if (!cols.Contains("thumbnail")) Exec(db,"ALTER TABLE series_episodes ADD COLUMN thumbnail BLOB");
        if (Convert.ToInt64(Scalar(db, "PRAGMA user_version")) < 6)
        {
            List<(long Id, string Name)> rows = [];
            using (var cmd = Cmd(db, "SELECT id,name FROM channels WHERE media_kind=$p0", (int)MediaKind.Series))
            using (var reader = cmd.ExecuteReader())
                while (reader.Read()) rows.Add((reader.GetInt64(0), reader.GetString(1)));
            foreach (var row in rows) SaveSeriesEpisode(db, row.Id, row.Name);
            Exec(db, "PRAGMA user_version=6");
        }
        tx.Commit();
    }

    static void SaveSeriesEpisode(SqliteConnection db, long id, string name)
    {
        if (SeriesEpisode.Parse(name) is not { } item) return;
        using var cmd = Cmd(db, """
            INSERT OR REPLACE INTO series_episodes(channel_id,series_title,normalized_title,season,episode)
            VALUES($p0,$p1,$p2,$p3,$p4)
            """, id, item.Title, EpgGuide.NormalizeName(item.Title), item.Season, item.Episode);
        cmd.ExecuteNonQuery();
    }

    public SeriesPage ReadSeries(string text, string group, int offset = 0, bool favorites = false, CancellationToken token = default)
    {
        if (offset < 0) throw new ArgumentOutOfRangeException(nameof(offset));
        token.ThrowIfCancellationRequested();
        using var db = Open();
        using var cancellation = SearchCancellation.Attach(db, token);
        try
        {
            using var tx = db.BeginTransaction(deferred: true);
            return ReadSeriesPage(db, text, group, offset, favorites, token);
        }
        catch (SqliteException ex) when (token.IsCancellationRequested && ex.SqliteErrorCode == 9)
        { throw new OperationCanceledException(null, ex, token); }
    }

    // Uma lista pode conter episódios utilizáveis sem números de temporada reconhecíveis.
    // Só mudar a apresentação se a seção inteira (ou categoria) não tiver série agrupável;
    // não preencher buscas sem resultado, favoritos ou páginas além do fim com itens estranhos.
    public SeriesGalleryPage ReadSeriesGallery(string text, string group, int offset = 0, bool favorites = false,
        bool alphabetical = false, CancellationToken token = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        token.ThrowIfCancellationRequested();
        using var db = Open();
        using var cancellation = SearchCancellation.Attach(db, token);
        try
        {
            using var tx = db.BeginTransaction(deferred: true);
            var grouped = ReadSeriesPage(db, text, group, offset, favorites, token);
            if (favorites || !string.IsNullOrWhiteSpace(text) || grouped.Titles.Count > 0 || grouped.Ungrouped == 0)
                return new(grouped, [], grouped.HasMore);

            if (offset > 0)
            {
                string category = group.Length == 0 ? "" : " AND c.grp=$p0";
                string basicCategory = group.Length == 0 ? "" : " WHERE d.grp=$p0";
                using var exists = Cmd(db, "SELECT EXISTS(SELECT 1 FROM deferred_series d" + basicCategory +
                    ") OR EXISTS(SELECT 1 FROM series_episodes s JOIN channels c ON c.id=s.channel_id WHERE 1=1" + category + ")", group);
                if (Convert.ToInt64(exists.ExecuteScalar()) != 0) return new(grouped, [], false);
            }
            var sql = ChannelSelect + "\nWHERE c.media_kind=$p0 AND NOT EXISTS(SELECT 1 FROM series_episodes s WHERE s.channel_id=c.id)" +
                (group.Length == 0 ? "" : " AND c.grp=$p1") +
                (alphabetical ? " ORDER BY c.name COLLATE NOCASE,c.id" : " ORDER BY c.id") + " LIMIT $p2 OFFSET $p3";
            using var cmd = Cmd(db, sql, (int)MediaKind.Series, group, SeriesPageSize + 1, offset);
            using var reader = cmd.ExecuteReader();
            List<ChannelRow> rows = [];
            while (reader.Read()) { token.ThrowIfCancellationRequested(); rows.Add(ReadRow(reader)); }
            bool more = rows.Count > SeriesPageSize;
            if (more) rows.RemoveAt(SeriesPageSize);
            return new(grouped, rows.AsReadOnly(), more);
        }
        catch (SqliteException ex) when (token.IsCancellationRequested && ex.SqliteErrorCode == 9)
        { throw new OperationCanceledException(null, ex, token); }
    }

    static SeriesPage ReadSeriesPage(SqliteConnection db, string text, string group, int offset,
        bool favorites, CancellationToken token)
    {
        var normalized = EpgGuide.NormalizeName(text);
        long ungrouped = 0;
        if (!favorites)
        {
            using var count = Cmd(db, """
                SELECT COUNT(*) FROM channels c LEFT JOIN series_episodes s ON c.id=s.channel_id
                WHERE c.media_kind=$p0 AND s.channel_id IS NULL
                """ + (group.Length>0 ? " AND c.grp=$p1" : ""), (int)MediaKind.Series, group);
            ungrouped = Convert.ToInt64(count.ExecuteScalar());
        }
        token.ThrowIfCancellationRequested();
        // Em Minha lista, partir dos favoritos. Os índices de título e o ID
        // do canal limitam a leitura às séries salvas, inclusive antes do sync.
        var episodes = favorites
            ? """
              series_favorites f
              CROSS JOIN series_episodes s ON s.series_title=f.series_title
              CROSS JOIN channels c ON c.id=s.channel_id AND c.grp=f.grp
              """
            : "series_episodes s JOIN channels c ON c.id=s.channel_id";
        var basic = favorites
            ? "series_favorites f CROSS JOIN deferred_series d ON d.title=f.series_title AND d.grp=f.grp"
            : "deferred_series d";
        var episodeFilter = (normalized.Length>0 ? " AND instr(s.normalized_title,$p0)>0" : "") +
            (group.Length>0 ? " AND c.grp=$p1" : "");
        var basicFilter = (normalized.Length>0 ? " AND instr(d.normalized,$p0)>0" : "") +
            (group.Length>0 ? " AND d.grp=$p1" : "");
        using var cmd = Cmd(db, $"""
            WITH titles AS (
                SELECT s.series_title AS title,c.grp,s.normalized_title AS normalized,
                    COUNT(*) AS episodes,COUNT(DISTINCT s.season) AS seasons
                FROM {episodes}
                WHERE 1=1{episodeFilter}
                GROUP BY s.series_title,c.grp
                UNION ALL
                SELECT d.title,d.grp,d.normalized,0,0 FROM {basic} WHERE 1=1{basicFilter}
            )
            SELECT t.title,t.grp,MAX(t.episodes),MAX(t.seasons),sf.series_title IS NOT NULL
            FROM titles t LEFT JOIN series_favorites sf ON sf.series_title=t.title AND sf.grp=t.grp
            GROUP BY t.title,t.grp ORDER BY t.normalized,t.title,t.grp
            LIMIT $p2 OFFSET $p3
            """,normalized,group,SeriesPageSize+1,offset);
        token.ThrowIfCancellationRequested();
        using var reader = cmd.ExecuteReader();
        List<SeriesTitle> rows = [];
        while (reader.Read())
        {
            token.ThrowIfCancellationRequested();
            rows.Add(new(reader.GetString(0), reader.GetString(1), reader.GetInt32(2), reader.GetInt32(3), reader.GetBoolean(4)));
        }
        token.ThrowIfCancellationRequested();
        bool more = rows.Count > SeriesPageSize;
        if (more) rows.RemoveAt(SeriesPageSize);
        return new(rows.AsReadOnly(), more, ungrouped);
    }

    public ContentMetadata? ReadSeriesMetadata(SeriesTitle title)
    {
        using var db = Open();
        using var cmd = Cmd(db, """
            SELECT synopsis,release_year FROM deferred_series WHERE title=$p0 AND grp=$p1
            UNION ALL
            SELECT m.synopsis,m.release_year FROM series_metadata_index m WHERE m.title=$p0 AND m.grp=$p1
            AND EXISTS(SELECT 1 FROM series_artwork_state i WHERE i.id=1 AND
                (EXISTS(SELECT 1 FROM catalog_source c WHERE c.id=1 AND c.secret=i.source)
                OR (length(i.source)=0 AND NOT EXISTS(SELECT 1 FROM catalog_source))))
            LIMIT 2
            """, title.Title, title.Group);
        using var reader = cmd.ExecuteReader();
        if (!reader.Read()) return null;
        var synopsis = reader.IsDBNull(0) ? null : (byte[])reader.GetValue(0);
        var year = reader.IsDBNull(1) ? null : reader.GetInt32(1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (reader.Read()) return null; // Não atribuir a sinopse de um dos homônimos.
        return ContentMetadata.FromSource(synopsis is null ? null : _secret.Unprotect(synopsis), year);
    }

    public bool SetSeriesFavorite(SeriesTitle title, bool favorite)
    {
        using var db = Open();
        using var tx = db.BeginTransaction();
        if (favorite)
        {
            using var cmd = Cmd(db, """
                INSERT OR IGNORE INTO series_favorites(series_title,grp)
                SELECT $p0,$p1 WHERE EXISTS (
                    SELECT 1 FROM series_episodes s JOIN channels c ON c.id=s.channel_id
                    WHERE s.series_title=$p0 AND c.grp=$p1
                ) OR EXISTS (SELECT 1 FROM deferred_series WHERE title=$p0 AND grp=$p1)
                """, title.Title, title.Group);
            cmd.ExecuteNonQuery();
        }
        else
        {
            using var cmd = Cmd(db, "DELETE FROM series_favorites WHERE series_title=$p0 AND grp=$p1", title.Title, title.Group);
            cmd.ExecuteNonQuery();
        }
        using var check = Cmd(db, "SELECT EXISTS(SELECT 1 FROM series_favorites WHERE series_title=$p0 AND grp=$p1)", title.Title, title.Group);
        bool saved = Convert.ToInt64(check.ExecuteScalar()) != 0;
        tx.Commit();
        return saved == favorite;
    }

    public IReadOnlyList<int> ReadSeasons(SeriesTitle title)
    {
        using var db = Open();
        using var cmd = Cmd(db, """
            SELECT DISTINCT s.season FROM series_episodes s JOIN channels c ON c.id=s.channel_id
            WHERE s.series_title=$p0 AND c.grp=$p1 ORDER BY s.season
            """, title.Title, title.Group);
        using var reader = cmd.ExecuteReader();
        List<int> seasons = [];
        while (reader.Read()) seasons.Add(reader.GetInt32(0));
        return seasons.AsReadOnly();
    }

    // Próximo episódio disponível da mesma série e categoria, em ordem numérica.
    // A identidade atual inclui ID e chave, pois IDs mudam após reimportação.
    // Não escolher arbitrariamente entre duas versões do mesmo próximo episódio.
    public ChannelRow? ReadNextEpisode(ChannelRow current)
    {
        if (current.Kind != MediaKind.Series) return null;
        using var db = Open();
        var sql = """
            WITH current_episode AS (
                SELECT s.series_title,c.grp,s.season,s.episode
                FROM series_episodes s JOIN channels c ON c.id=s.channel_id
                WHERE c.id=$p0 AND c.key=$p1 AND c.media_kind=$p2
            )
            """ + "\n" + ChannelSelect.Replace("c.media_kind", "c.media_kind,s.season,s.episode") + "\n" + """
            JOIN series_episodes s ON s.channel_id=c.id
            JOIN current_episode cur ON s.series_title=cur.series_title AND c.grp=cur.grp
            WHERE c.media_kind=$p2 AND (s.season>cur.season OR (s.season=cur.season AND s.episode>cur.episode))
            ORDER BY s.season,s.episode,c.id LIMIT 2
            """;
        using var cmd = Cmd(db, sql, current.Id, current.Key, (int)MediaKind.Series);
        using var reader = cmd.ExecuteReader();
        if (!reader.Read()) return null;
        var candidate = ReadRow(reader);
        int season = reader.GetInt32(9), episode = reader.GetInt32(10);
        if (reader.Read() && reader.GetInt32(9) == season && reader.GetInt32(10) == episode)
            return null;
        return candidate;
    }

    public EpisodePage ReadEpisodes(SeriesTitle title, int season, int offset = 0)
    {
        if (season < 0 || offset < 0) throw new ArgumentOutOfRangeException();
        using var db = Open();
        // O índice de temporada entrega IDs e números na ordem de exibição.
        // Só consultar favorito/progresso para os episódios da página, não para
        // os que o OFFSET descartou nem para os homônimos de outra categoria.
        const string page = """
            WITH page AS MATERIALIZED (
                SELECT c.id,c.key,c.name,c.grp,c.tvg_id,c.media_kind,s.season,s.episode
                FROM series_episodes s CROSS JOIN channels c ON c.id=s.channel_id
                WHERE s.series_title=$p0 AND c.grp=$p1 AND s.season=$p2
                ORDER BY s.episode,s.channel_id LIMIT $p3 OFFSET $p4
            )
            """;
        // Na primeira página não há linhas a descartar. Preservar a consulta
        // direta evita o custo fixo de materializar uma segunda tabela.
        var sql = offset == 0
            ? ChannelSelect.Replace("c.media_kind", "c.media_kind,s.season,s.episode") + """
                 JOIN series_episodes s ON s.channel_id=c.id
                 WHERE s.series_title=$p0 AND c.grp=$p1 AND s.season=$p2
                 ORDER BY s.episode,c.id LIMIT $p3
                """
            : page + "\n" + ChannelSelect
                .Replace("c.media_kind", "c.media_kind,c.season,c.episode")
                .Replace("FROM channels c", "FROM page c")
                + " ORDER BY c.episode,c.id";
        using var cmd = Cmd(db, sql, title.Title, title.Group, season, EpisodePageSize+1, offset);
        using var reader = cmd.ExecuteReader();
        List<EpisodeRow> rows = [];
        while (reader.Read()) rows.Add(new(ReadRow(reader), reader.GetInt32(9), reader.GetInt32(10)));
        bool more = rows.Count > EpisodePageSize;
        if (more) rows.RemoveAt(EpisodePageSize);
        return new(rows.AsReadOnly(), more);
    }
}
