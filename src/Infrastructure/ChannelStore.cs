using Core.Domain;
using Microsoft.Data.Sqlite;
namespace Infrastructure;

public record ChannelRow(long Id, string Key, string Name, string Group, bool Favorite, PlaybackProgress? Progress = null, string TvgId = "", MediaKind Kind = MediaKind.Unknown)
{
    public string Label => (Favorite ? "★ " : "") + Name;
    public bool CanShowEpg => Kind is not (MediaKind.Movie or MediaKind.Series);
}

public record LibrarySummary(long Channels, long Groups, long Favorites, long Recent, ChannelRow? LastPlayed);

public partial class ChannelStore
{
    // Dois canais podem ser abertos no mesmo milissegundo. O último registro vence.
    const string RecentOrder = " ORDER BY h.played_at DESC, h.rowid DESC, c.id";
    const string ChannelSelect = """
        SELECT c.id, c.key, c.name, c.grp, f.key IS NOT NULL, p.position_ms, p.duration_ms, c.tvg_id, c.media_kind
        FROM channels c
        LEFT JOIN favorites f ON f.key = c.key
        LEFT JOIN progress p ON p.key = c.key
        """;
    readonly string _cs;
    readonly ISecretProtector _secret;

    public ChannelStore(string path, ISecretProtector secret)
    {
        // Só a inicialização pode criar o banco. Uma consulta atrasada não recria uma lista excluída.
        var builder = new SqliteConnectionStringBuilder { DataSource = path, Pooling = false };
        using var db = new SqliteConnection(builder.ToString());
        db.Open();
        builder.Mode = SqliteOpenMode.ReadWrite;
        _cs = builder.ToString();
        _secret = secret;
        Exec(db, """
            PRAGMA journal_mode=WAL;
            CREATE TABLE IF NOT EXISTS channels(id INTEGER PRIMARY KEY, key TEXT, name TEXT, grp TEXT, url BLOB);
            CREATE INDEX IF NOT EXISTS channels_key ON channels(key);
            CREATE TABLE IF NOT EXISTS favorites(key TEXT PRIMARY KEY);
            CREATE TABLE IF NOT EXISTS history(key TEXT PRIMARY KEY, played_at INTEGER);
            -- A leitura em ordem inversa também preserva rowid DESC nos empates.
            CREATE INDEX IF NOT EXISTS history_played_at ON history(played_at);
            CREATE TABLE IF NOT EXISTS progress(
                key TEXT PRIMARY KEY NOT NULL,
                position_ms INTEGER NOT NULL CHECK(position_ms > 0),
                duration_ms INTEGER NOT NULL CHECK(duration_ms > position_ms)
            );
            CREATE VIRTUAL TABLE IF NOT EXISTS search USING fts5(name, grp, tokenize='unicode61 remove_diacritics 2');
            """);
        MigrateEpg(db);
        MigrateMediaKind(db);
        MigrateSeries(db);
        MigrateArtwork(db);
        MigrateMetadata(db);
        MigrateCatalogSource(db);
        MigrateDeferredSeries(db);
        MigrateSeriesArtworkIndex(db);
        Exec(db, "CREATE INDEX IF NOT EXISTS channels_group_kind ON channels(grp,media_kind,id); CREATE INDEX IF NOT EXISTS channels_group_id ON channels(grp,id)");
    }

    SqliteConnection Open()
    {
        var c = new SqliteConnection(_cs);
        try { c.Open(); return c; }
        catch { c.Dispose(); throw; }
    }

    static SqliteCommand Cmd(SqliteConnection db, string sql, params object[] args)
    {
        var c = db.CreateCommand(); c.CommandText = sql;
        for (var i = 0; i < args.Length; i++) c.Parameters.AddWithValue($"$p{i}", args[i]);
        return c;
    }

    static int Exec(SqliteConnection db, string sql, params object[] args)
    {
        using var command = Cmd(db, sql, args);
        return command.ExecuteNonQuery();
    }

    static object? Scalar(SqliteConnection db, string sql, params object[] args)
    {
        using var command = Cmd(db, sql, args);
        return command.ExecuteScalar();
    }

    // Troca o catálogo numa única transação: se falhar, o anterior permanece.
    public void Replace(IEnumerable<Channel> channels, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        using var db = Open();
        using var tx = db.BeginTransaction();
        ClearCatalog(db);
        using var insert = PrepareChannelInsert(db);
        using var episode = PrepareEpisodeInsert(db);
        var metadataCache = new ImportMetadataCache(_secret);
        long id = 0;
        foreach (var ch in channels)
        {
            token.ThrowIfCancellationRequested();
            InsertChannel(insert, episode, ++id, ch, metadataCache);
        }
        CompleteCatalog(db, token);
        WriteCatalogSource(db, null);
        token.ThrowIfCancellationRequested();
        tx.Commit();
    }

    public Task<long> ReplaceAsync(IAsyncEnumerable<Channel> channels, CancellationToken token = default,
        IProgress<long>? progress = null, IProgress<long>? finalizing = null, string? rememberedSource = null,
        string? importSource = null) =>
        ImportAsync(channels, token, progress, finalizing, rememberedSource, importSource, null);

    // Somente o cliente da API nativa produz a seção, a partir da fonte já lembrada.
    public Task<long> RefreshXtreamSectionAsync(MediaKind section, string savedSource, CancellationToken token = default,
        IProgress<long>? progress = null, IProgress<long>? finalizing = null, IProgress<string>? phase = null,
        HttpClient? client = null) =>
        ImportAsync(XtreamApiSource.StreamAsync(savedSource, token, client, phase, deferredSeries: true, section: section),
            token, progress, finalizing, savedSource, savedSource, section);

    async Task<long> ImportAsync(IAsyncEnumerable<Channel> channels, CancellationToken token,
        IProgress<long>? progress, IProgress<long>? finalizing, string? rememberedSource,
        string? importSource, MediaKind? section)
    {
        token.ThrowIfCancellationRequested();
        using var db = Open();
        using var tx = db.BeginTransaction();
        if (rememberedSource is not null && importSource is not null && importSource != rememberedSource)
            throw new FormatException("A fonte difere da que seria salva.");
        ValidateSourceChange(db, importSource ?? rememberedSource);
        long retained = 0, lastRetainedId = 0;
        if (section is { } kind)
        {
            if (kind is not (MediaKind.Live or MediaKind.Movie or MediaKind.Series) ||
                rememberedSource is null || !XtreamApiSource.IsLocation(rememberedSource) ||
                Scalar(db,"SELECT secret FROM catalog_source WHERE id=1") is not byte[] secret ||
                _secret.Unprotect(secret) != rememberedSource)
                throw new FormatException("A fonte Xtream lembrada mudou. Abra a lista novamente.");
            ClearSection(db, kind, token);
            lastRetainedId = Convert.ToInt64(Scalar(db,"SELECT COALESCE(MAX(id),0) FROM channels"));
            retained = Convert.ToInt64(Scalar(db, """
                SELECT (SELECT COUNT(*) FROM channels) + (SELECT COUNT(*) FROM deferred_series WHERE done=0)
                """));
        }
        else ClearCatalog(db);
        using var insert = PrepareChannelInsert(db);
        using var episode = PrepareEpisodeInsert(db);
        var metadataCache = new ImportMetadataCache(_secret);
        var progressSampler = progress is null ? null : new ImportProgressSampler(TimeProvider.System);
        long id = lastRetainedId, count = 0;
        bool deferred = false;
        await foreach (var ch in channels.WithCancellation(token).ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            if (section.HasValue && section != ch.Kind) throw new FormatException("Tipo de conteúdo inesperado.");
            if (ch.Key.StartsWith("xtream|series-index|",StringComparison.Ordinal))
            {
                if (rememberedSource is null || !XtreamApiSource.IsLocation(rememberedSource))
                    throw new FormatException("O catálogo híbrido exige fonte lembrada.");
                if (!InsertDeferredSeries(db,ch)) continue;
                deferred = true;
            }
            else InsertChannel(insert, episode, ++id, ch, metadataCache);
            count++;
            if (retained + count > M3uParser.MaxItems) throw new FormatException("Limite do catálogo excedido.");
            if (progressSampler?.ShouldReport(count) == true)
            {
                token.ThrowIfCancellationRequested();
                progress!.Report(count);
            }
        }
        token.ThrowIfCancellationRequested();
        if (count == 0) throw new FormatException("Nenhum item válido recebido. A biblioteca anterior foi mantida.");
        finalizing?.Report(count);
        CompleteCatalog(db, token, preserveMissingProgress: deferred || section.HasValue, afterId: lastRetainedId);
        WriteCatalogSource(db, rememberedSource);
        token.ThrowIfCancellationRequested();
        tx.Commit();
        return count;
    }

    static void ClearSection(SqliteConnection db, MediaKind kind, CancellationToken token)
    {
        // Os demais IDs não mudam. A mesma transação cobre remoção, inserção e FTS.
        using var registration = InterruptOnCancellation(db, token);
        try
        {
            if (kind == MediaKind.Series)
                Exec(db, "DELETE FROM series_episodes; DELETE FROM deferred_series");
            Exec(db, "DELETE FROM search WHERE rowid IN (SELECT id FROM channels WHERE media_kind=$p0)", (int)kind);
            token.ThrowIfCancellationRequested();
            Exec(db, "DELETE FROM channels WHERE media_kind=$p0", (int)kind);
        }
        catch (SqliteException ex) when (token.IsCancellationRequested && ex.SqliteErrorCode == 9)
        { throw new OperationCanceledException(null,ex,token); }
    }

    static void ClearCatalog(SqliteConnection db)
    {
        using var cmd = Cmd(db, "DELETE FROM deferred_series; DELETE FROM series_episodes; DELETE FROM channels; DELETE FROM search");
        cmd.ExecuteNonQuery();
    }

    static SqliteCommand PrepareChannelInsert(SqliteConnection db)
    {
        var cmd = Cmd(db, "INSERT INTO channels(id,key,name,grp,url,tvg_id,media_kind,artwork,synopsis,release_year) VALUES($p0,$p1,$p2,$p3,$p4,$p5,$p6,$p7,$p8,$p9)",
            0L, "", "", "", Array.Empty<byte>(), "", 0, DBNull.Value, DBNull.Value, DBNull.Value);
        cmd.Prepare();
        return cmd;
    }

    static SqliteCommand PrepareEpisodeInsert(SqliteConnection db)
    {
        var cmd = Cmd(db, "INSERT INTO series_episodes(channel_id,series_title,normalized_title,season,episode,visual_series_id,backdrop,thumbnail) VALUES($p0,$p1,$p2,$p3,$p4,$p5,$p6,$p7)", 0L, "", "", 0, 0, DBNull.Value, DBNull.Value, DBNull.Value);
        cmd.Prepare();
        return cmd;
    }

    void InsertChannel(SqliteCommand insert, SqliteCommand episode, long id, Channel ch, ImportMetadataCache metadataCache)
    {
        var kind = ch.Kind == MediaKind.Unknown ? MediaClassifier.Classify(ch.Group, ch.Url) : ch.Kind;
        insert.Parameters[0].Value = id;
        insert.Parameters[1].Value = ch.Key;
        insert.Parameters[2].Value = ch.Name;
        insert.Parameters[3].Value = ch.Group;
        insert.Parameters[4].Value = _secret.Protect(ch.Url);
        insert.Parameters[5].Value = ch.TvgId;
        insert.Parameters[6].Value = (int)kind;
        var artwork = ArtworkAddress.Accept(ch.Artwork, allowHttp: true);
        insert.Parameters[7].Value = artwork is null ? DBNull.Value : (object)metadataCache.Protect(artwork);
        var metadata = kind is MediaKind.Movie or MediaKind.Series
            ? ContentMetadata.FromSource(ch.Metadata?.Synopsis, ch.Metadata?.Year?.ToString(System.Globalization.CultureInfo.InvariantCulture))
            : new ContentMetadata();
        insert.Parameters[8].Value = metadata.Synopsis.Length == 0 ? DBNull.Value : (object)metadataCache.Protect(metadata.Synopsis);
        insert.Parameters[9].Value = metadata.Year is int year ? (object)year : DBNull.Value;
        insert.ExecuteNonQuery();
        if (kind == MediaKind.Series && SeriesEpisode.Parse(ch.Name) is { } item)
        {
            episode.Parameters[0].Value = id;
            episode.Parameters[1].Value = item.Title;
            episode.Parameters[2].Value = EpgGuide.NormalizeName(item.Title);
            episode.Parameters[3].Value = item.Season;
            episode.Parameters[4].Value = item.Episode;
            var visuals = ch.Visuals;
            episode.Parameters[5].Value = visuals is null ? DBNull.Value : (object)visuals.SeriesId;
            episode.Parameters[6].Value = ArtworkAddress.Accept(visuals?.Backdrop,true) is { } bg ? metadataCache.Protect(bg) : DBNull.Value;
            episode.Parameters[7].Value = ArtworkAddress.Accept(visuals?.Thumbnail,true) is { } tn ? metadataCache.Protect(tn) : DBNull.Value;
            episode.ExecuteNonQuery();
        }
    }

    static void CompleteCatalog(SqliteConnection db, CancellationToken token, bool preserveMissingProgress = false, long afterId = 0)
    {
        token.ThrowIfCancellationRequested();
        // Indexar FTS em lotes nativos, na mesma transação, sem parâmetros por item.
        // O limite de lote mantém cancelamento responsivo mesmo em catálogos grandes.
        long maxId = Convert.ToInt64(Scalar(db,"SELECT COALESCE(MAX(id),0) FROM channels"));
        using (var index = Cmd(db,"""
            INSERT INTO search(rowid,name,grp)
            SELECT id,name,grp FROM channels WHERE id>$p0 AND id<=$p1 ORDER BY id
            """,0L,0L))
        {
            index.Prepare();
            for (long start=afterId;start<maxId;start+=10000)
            {
                token.ThrowIfCancellationRequested();
                index.Parameters[0].Value=start;
                index.Parameters[1].Value=start+10000;
                index.ExecuteNonQuery();
            }
        }
        token.ThrowIfCancellationRequested();
        // Os IDs mudam a cada importação. Só é seguro retomar uma chave ainda única.
        using var cmd = Cmd(db, preserveMissingProgress
            ? "DELETE FROM progress WHERE (SELECT COUNT(*) FROM channels WHERE key=progress.key) > 1"
            : "DELETE FROM progress WHERE (SELECT COUNT(*) FROM channels WHERE key=progress.key) <> 1");
        cmd.ExecuteNonQuery();
        token.ThrowIfCancellationRequested();
    }

    static PlaybackProgress? ReadProgress(SqliteDataReader r, int first) =>
        r.IsDBNull(first) ? null : new PlaybackProgress(r.GetInt64(first), r.GetInt64(first + 1));

    static ChannelRow ReadRow(SqliteDataReader r, int first = 0) =>
        new(r.GetInt64(first), r.GetString(first + 1), r.GetString(first + 2), r.GetString(first + 3),
            r.GetBoolean(first + 4), ReadProgress(r, first + 5), r.GetString(first + 7), (MediaKind)r.GetInt32(first + 8));

    // Uma conexão exclusiva por consulta. A inscrição é descartada antes de fechar
    // o handle nativo e nunca pode interromper uma importação ou a próxima busca.
    static CancellationTokenRegistration InterruptOnCancellation(SqliteConnection db, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return token.CanBeCanceled
            ? token.Register(static handle => SQLitePCL.raw.sqlite3_interrupt((SQLitePCL.sqlite3)handle!), db.Handle)
            : default;
    }

    public List<ChannelRow> Search(string text, string group, bool favorites, int limit, bool recents = false,
        bool alphabetical = false, MediaKind? kind = null, int offset = 0, CancellationToken token = default) =>
        SearchPage(text, group, favorites, limit, recents, alphabetical, kind, offset, token, null);

    List<ChannelRow> SearchPage(string text, string group, bool favorites, int limit, bool recents,
        bool alphabetical, MediaKind? kind, int offset, CancellationToken token, List<SeriesTitle>? pending)
    {
        if (offset < 0) throw new ArgumentOutOfRangeException(nameof(offset));
        token.ThrowIfCancellationRequested();
        if (text.Length > 2048 || text.Contains('\0')) return [];
        var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length > 64) return [];
        var expressions = words.Select(word => $"\"{word.Replace("\"", "\"\"")}\"*").ToArray();
        using var db = Open();
        using var cancellation = SearchCancellation.Attach(db, token);
        if (alphabetical)
            db.CreateCollation("PTBR", (a, b) => string.Compare(a, b, true, System.Globalization.CultureInfo.GetCultureInfo("pt-BR")));

        // Limitar os IDs antes de consultar favoritos/progresso. O cursor FTS5 já
        // entrega rowids em ordem e pode parar na primeira página, sem um IN
        // com todas as correspondências de um prefixo comum.
        string sql;
        if (!favorites && !recents)
        {
            var ids = words.Length == 0 ? "SELECT c.id FROM channels c WHERE 1=1" :
                !alphabetical && group.Length == 0 && kind is null ? "SELECT rowid AS id FROM search WHERE search MATCH $p0" :
                "SELECT search.rowid AS id FROM search CROSS JOIN channels c ON c.id=search.rowid WHERE search MATCH $p0";
            if (group.Length > 0) ids += " AND c.grp=$p1";
            if (kind is not null) ids += " AND c.media_kind=$p3";
            var finalOrder = alphabetical ? "c.name COLLATE PTBR, c.id" : "c.id";
            var orderBy = alphabetical || words.Length == 0 ? finalOrder : "search.rowid";
            sql = $"WITH page AS MATERIALIZED ({ids} ORDER BY {orderBy} LIMIT $p2 OFFSET $p4)\n" +
                ChannelSelect.Replace("FROM channels c", "FROM page CROSS JOIN channels c ON c.id=page.id") +
                $" ORDER BY {finalOrder}";
        }
        else
        {
            // Favoritos e histórico costumam ter muito menos linhas que o catálogo.
            // Forçar a tabela pequena no laço externo e consultar seu índice por
            // chave. Um filtro de grupo/tipo pode levar o SQLite a escolher o
            // índice da categoria e percorrê-la de novo para cada chave.
            var select = favorites
                ? ChannelSelect.Replace("FROM channels c", "FROM favorites f CROSS JOIN channels c INDEXED BY channels_key ON c.key=f.key")
                    .Replace("LEFT JOIN favorites f ON f.key = c.key", "")
                : ChannelSelect.Replace("FROM channels c", "FROM history h CROSS JOIN channels c INDEXED BY channels_key ON c.key=h.key");
            sql = select + (recents && favorites ? " JOIN history h ON h.key=c.key" : "") + " WHERE 1=1";
            // Consultar channels_key pela chave da prateleira e só depois testar a
            // pertinência no conjunto FTS. O + unário impede que o SQLite tente
            // uma busca (key,rowid) para cada par chave × ocorrência. c.id e o
            // rowid do FTS são inteiros: a pertinência e a ordenação não mudam.
            if (words.Length > 0) sql += " AND +c.id IN (SELECT rowid FROM search WHERE search MATCH $p0)";
            if (group.Length > 0) sql += " AND c.grp=$p1";
            if (favorites) sql += " AND f.key IS NOT NULL";
            if (kind is not null) sql += " AND c.media_kind=$p3";
            sql += alphabetical ? " ORDER BY c.name COLLATE PTBR, c.id" : recents ? RecentOrder : " ORDER BY c.id";
            sql += " LIMIT $p2 OFFSET $p4";
        }

        List<ChannelRow> ReadPage()
        {
            token.ThrowIfCancellationRequested();
            using var cmd = Cmd(db, sql, string.Join(" AND ", expressions), group, limit, (int)(kind ?? MediaKind.Unknown), offset);
            using var reader = cmd.ExecuteReader();
            List<ChannelRow> rows = [];
            while (reader.Read())
            {
                token.ThrowIfCancellationRequested();
                rows.Add(ReadRow(reader));
            }
            return rows;
        }

        try
        {
            using var snapshot = db.BeginTransaction(deferred: true);
            var rows = ReadPage();
            if (pending is not null && words.Length != 0)
                ReadPendingMatches(db, text, group, favorites, alphabetical, pending, token);
            if (rows.Count == 0 && pending is not { Count: > 0 } && CatalogSpelling.TryCorrect(db, words, expressions, token))
                rows = ReadPage();
            token.ThrowIfCancellationRequested();
            return rows;
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == SQLitePCL.raw.SQLITE_INTERRUPT && token.IsCancellationRequested)
        {
            throw new OperationCanceledException(null, ex, token);
        }
    }

    // Prateleira limitada de posições reais, sem descriptografar fontes.
    public IReadOnlyList<ChannelRow> ReadContinueWatching(int limit = 12)
    {
        if (limit is < 1 or > 50) throw new ArgumentOutOfRangeException(nameof(limit));
        using var db = Open();
        var select = ChannelSelect.Replace("FROM channels c",
            "FROM progress p CROSS JOIN channels c ON c.key=p.key")
            .Replace("LEFT JOIN progress p ON p.key = c.key", "");
        using var cmd = Cmd(db, select + "\n" + """
             JOIN history h ON h.key=c.key
             WHERE c.media_kind<>$p0
             AND (SELECT COUNT(*) FROM channels other WHERE other.key=c.key)=1
            """ + RecentOrder + " LIMIT $p1", (int)MediaKind.Live, limit);
        using var reader = cmd.ExecuteReader();
        List<ChannelRow> rows = [];
        while (reader.Read()) rows.Add(ReadRow(reader));
        return rows.AsReadOnly();
    }

    // Uma única consulta mantém os totais e o último canal na mesma versão do catálogo.
    public LibrarySummary Summary()
    {
        using var db = Open();
        // CROSS JOIN deixa favoritos e histórico no laço externo. Assim cada chave
        // consulta channels_key, preservando duplicatas e ignorando itens removidos.
        using var cmd = Cmd(db, $"""
            WITH totals AS (
                SELECT (SELECT COUNT(*) FROM channels) + (SELECT COUNT(*) FROM deferred_series d WHERE NOT EXISTS(SELECT 1 FROM series_episodes s JOIN channels c ON c.id=s.channel_id WHERE s.series_title=d.title AND c.grp=d.grp)),
                    (SELECT COUNT(*) FROM (SELECT grp FROM channels WHERE grp<>'' GROUP BY grp UNION SELECT grp FROM deferred_series WHERE grp<>'')),
                    (SELECT COUNT(*) FROM favorites f CROSS JOIN channels c WHERE c.key = f.key),
                    (SELECT COUNT(*) FROM history h CROSS JOIN channels c WHERE c.key = h.key)
            ), latest AS (
                {ChannelSelect}
                WHERE c.id = (
                    SELECT c.id FROM history h CROSS JOIN channels c WHERE c.key = h.key
                    {RecentOrder} LIMIT 1
                )
            )
            SELECT * FROM totals LEFT JOIN latest ON 1
            """);
        using var r = cmd.ExecuteReader();
        r.Read();
        ChannelRow? latest = r.IsDBNull(4) ? null : ReadRow(r, 4);
        return new(r.GetInt64(0), r.GetInt64(1), r.GetInt64(2), r.GetInt64(3), latest);
    }

    public List<string> Groups()
    {
        using var db = Open();
        using var rCommand = Cmd(db, "SELECT grp FROM channels WHERE grp<>'' UNION SELECT grp FROM deferred_series WHERE grp<>'' ORDER BY grp");
        using var r = rCommand.ExecuteReader();
        var list = new List<string>();
        while (r.Read()) list.Add(r.GetString(0));
        return list;
    }

    // IDs podem ser reutilizados por uma importação em outra janela.
    public string Url(ChannelRow row)
    {
        using var db = Open();
        if (Scalar(db, """
            SELECT url FROM channels
            WHERE id=$p0 AND key=$p1 AND name=$p2 AND grp=$p3 AND media_kind=$p4 AND tvg_id=$p5
            """,row.Id,row.Key,row.Name,row.Group,(int)row.Kind,row.TvgId) is not byte[] data)
            throw new InvalidOperationException("Seleção desatualizada.");
        return _secret.Unprotect(data);
    }

    public string Url(long id)
    {
        using var db = Open();
        return _secret.Unprotect((byte[])Scalar(db, "SELECT url FROM channels WHERE id=$p0", id)!);
    }

    public (long Channels, long Groups, bool Healthy) Diagnose()
    {
        using var db = Open();
        using var check = Cmd(db, "PRAGMA quick_check(1)");
        var healthy = check.ExecuteScalar() as string == "ok";
        using var counts = Cmd(db, "SELECT COUNT(*), COUNT(DISTINCT NULLIF(grp, '')) FROM channels");
        using var reader = counts.ExecuteReader();
        reader.Read();
        return (reader.GetInt64(0), reader.GetInt64(1), healthy);
    }

    public int ClearHistory()
    {
        using var db = Open();
        using var tx = db.BeginTransaction();
        Exec(db, "DELETE FROM progress");
        int count = Exec(db, "DELETE FROM history");
        tx.Commit();
        return count;
    }

    public PlaybackProgress? LoadProgress(string key)
    {
        using var db = Open();
        using var cmd = Cmd(db, "SELECT position_ms, duration_ms FROM progress WHERE key=$p0", key);
        using var r = cmd.ExecuteReader();
        return r.Read() ? ReadProgress(r, 0) : null;
    }

    public void SaveProgress(string key, PlaybackProgress? progress)
    {
        if (progress is not null && (progress.PositionMs <= 0 || progress.PositionMs >= progress.DurationMs))
            throw new ArgumentOutOfRangeException(nameof(progress));
        using var db = Open();
        if (progress is null)
        {
            Exec(db, "DELETE FROM progress WHERE key=$p0", key);
            return;
        }

        // Verifica a chave na mesma operação para ignorar itens removidos ou duplicados.
        Exec(db, """
            INSERT INTO progress(key, position_ms, duration_ms)
            SELECT $p0, $p1, $p2 WHERE (SELECT COUNT(*) FROM channels WHERE key=$p0) = 1
            ON CONFLICT(key) DO UPDATE SET position_ms=excluded.position_ms, duration_ms=excluded.duration_ms
            """, key, progress.PositionMs, progress.DurationMs);
    }

    public void RecordPlayed(string key)
    {
        using var db = Open();
        Exec(db, "INSERT OR REPLACE INTO history VALUES($p0,$p1)", key, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
    }

    public void ToggleFavorite(string key)
    {
        using var db = Open();
        if (Exec(db, "DELETE FROM favorites WHERE key=$p0", key) == 0)
            Exec(db, "INSERT INTO favorites VALUES($p0)", key);
    }
}
