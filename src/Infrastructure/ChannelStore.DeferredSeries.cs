using Core.Domain;
using Microsoft.Data.Sqlite;

namespace Infrastructure;

public partial class ChannelStore
{
    // Somente IDs e metadados; a credencial fica na fonte lembrada, protegida pelo DPAPI.
    static void MigrateDeferredSeries(SqliteConnection db)
    {
        using var tx = db.BeginTransaction();
        Exec(db, """
            CREATE TABLE IF NOT EXISTS deferred_series(
                series_id TEXT PRIMARY KEY, generation TEXT NOT NULL, title TEXT NOT NULL,
                grp TEXT NOT NULL, normalized TEXT NOT NULL, artwork BLOB, synopsis BLOB,
                release_year INTEGER, done INTEGER NOT NULL DEFAULT 0, retry_at INTEGER NOT NULL DEFAULT 0
            );
            CREATE INDEX IF NOT EXISTS deferred_series_pending ON deferred_series(done,retry_at,series_id);
            CREATE INDEX IF NOT EXISTS deferred_series_title ON deferred_series(title,grp);
            """);
        if (Convert.ToInt64(Scalar(db,"PRAGMA user_version")) < 10) Exec(db,"PRAGMA user_version=10");
        tx.Commit();
    }

    bool InsertDeferredSeries(SqliteConnection db,Channel ch)
    {
        var id = ch.Key["xtream|series-index|".Length..];
        if (id.Length is < 1 or > 19 || !id.All(char.IsAsciiDigit)) throw new FormatException("Série inválida.");
        var artwork = ArtworkAddress.Accept(ch.Artwork,allowHttp:true);
        var metadata = ch.Metadata ?? new ContentMetadata();
        var inserted = Exec(db, """
            INSERT INTO deferred_series(series_id,generation,title,grp,normalized,artwork,synopsis,release_year)
            VALUES($p0,$p1,$p2,$p3,$p4,$p5,$p6,$p7)
            ON CONFLICT(series_id) DO NOTHING
            """,id,Guid.NewGuid().ToString("N"),ch.Name,ch.Group,EpgGuide.NormalizeName(ch.Name),
            artwork is null ? DBNull.Value : (object)_secret.Protect(artwork),
            metadata.Synopsis.Length==0 ? DBNull.Value : (object)_secret.Protect(metadata.Synopsis),
            metadata.Year is int year ? (object)year : DBNull.Value);
        if (inserted != 0) return true;
        // Um mesmo item pode se repetir entre páginas. Nunca misturar homônimos ou categorias.
        if (Scalar(db, "SELECT 1 FROM deferred_series WHERE series_id=$p0 AND title=$p1 AND grp=$p2",
            id, ch.Name, ch.Group) is null)
            throw new FormatException("Identificador de série associado a títulos ou categorias diferentes.");
        return false;
    }

    sealed record SeriesJob(string Id, string Generation);
    enum Priority { Background, Artwork, Selected }

    sealed class SeriesRequest(SeriesJob job, HttpClient? client)
    {
        public SeriesJob Job { get; } = job;
        public HttpClient? Client { get; } = client;
        public CancellationTokenSource Cancellation { get; } = new();
        public TaskCompletionSource Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Priority Priority;
        public int Subscribers;
        public bool Started;
    }

    readonly object _seriesGate = new();
    readonly Dictionary<SeriesJob, SeriesRequest> _seriesInFlight = new();
    readonly HashSet<SeriesJob> _activeSeriesJobs = [];
    bool _selectionBusy, _prefetchBusy;

    List<SeriesJob> FindSeriesJobs(SeriesTitle? title, Priority priority, CancellationToken ct, string search = "",bool matchingOnly=false)
    {
        using var db = Open();
        using var registration = InterruptOnCancellation(db, ct);
        const string pending = """
            SELECT series_id,generation FROM deferred_series d
            WHERE done=0 AND EXISTS(SELECT 1 FROM catalog_source WHERE id=1)
              AND NOT EXISTS(SELECT 1 FROM deferred_series other
                  WHERE other.title=d.title AND other.grp=d.grp AND other.series_id<>d.series_id)
            """;
        var sql = pending;
        var normalized = EpgGuide.NormalizeName(search);
        if (title is not null) sql += " AND title=$p0 AND grp=$p1";
        if (priority != Priority.Selected) sql += " AND retry_at<=$p2";
        if (title is null)
        {
            if (matchingOnly && normalized.Length>0) sql += " AND instr(normalized,$p3)>0";
            // Sem busca, o índice de pendências já está na ordem desejada.
            sql += normalized.Length == 0 ? " ORDER BY retry_at,series_id LIMIT 1" :
                " ORDER BY CASE WHEN normalized=$p3 THEN 0 WHEN instr(normalized,$p3)>0 THEN 1 ELSE 2 END,retry_at,series_id LIMIT 1";
        }
        using var cmd = Cmd(db,sql,title?.Title ?? "",title?.Group ?? "",DateTimeOffset.UtcNow.ToUnixTimeSeconds(),normalized);
        try
        {
            ct.ThrowIfCancellationRequested();
            using var reader = cmd.ExecuteReader();
            List<SeriesJob> jobs = [];
            while (reader.Read()) jobs.Add(new(reader.GetString(0),reader.GetString(1)));
            return jobs;
        }
        catch (SqliteException ex) when (ct.IsCancellationRequested && ex.SqliteErrorCode == 9)
        { throw new OperationCanceledException(null, ex, ct); }
    }

    public Task EnsureSeriesAsync(SeriesTitle title, CancellationToken ct, HttpClient? client = null) =>
        LoadSeriesAsync(title, Priority.Selected, ct, client);

    public Task EnsureSeriesArtworkAsync(SeriesTitle title, CancellationToken ct, HttpClient? client = null) =>
        LoadSeriesAsync(title, Priority.Artwork, ct, client);

    async Task LoadSeriesAsync(SeriesTitle title, Priority priority, CancellationToken ct, HttpClient? client)
    {
        var jobs = await Task.Run(() => FindSeriesJobs(title, priority, ct), ct).ConfigureAwait(false);
        foreach (var job in jobs)
            await QueueSeries(job, priority, ct, client).ConfigureAwait(false);
    }

    public async Task<bool> SyncNextSeriesAsync(string search, CancellationToken ct, HttpClient? client = null,bool matchingOnly=false)
    {
        var jobs = await Task.Run(() => FindSeriesJobs(null, Priority.Background, ct, search,matchingOnly), ct).ConfigureAwait(false);
        if (jobs.Count == 0) return false;
        await QueueSeries(jobs[0], Priority.Background, ct, client).ConfigureAwait(false);
        return true;
    }

    async Task QueueSeries(SeriesJob job, Priority priority, CancellationToken ct, HttpClient? client)
    {
        ct.ThrowIfCancellationRequested();
        SeriesRequest request;
        lock (_seriesGate)
        {
            if (!_seriesInFlight.TryGetValue(job, out request!))
                _seriesInFlight.Add(job, request = new(job, client));
            request.Subscribers++;
            if (priority > request.Priority) request.Priority = priority;
            DispatchSeries();
        }
        try { await request.Completion.Task.WaitAsync(ct).ConfigureAwait(false); }
        finally
        {
            // Sair da galeria não cancela a mesma série já aberta nos detalhes.
            bool last;
            lock (_seriesGate)
            {
                last = --request.Subscribers == 0;
                if (last)
                {
                    _seriesInFlight.Remove(job);
                    if (!request.Started) request.Completion.TrySetCanceled();
                }
            }
            if (last)
            {
                using var lifetime = request.Cancellation;
                if (!request.Completion.Task.IsCompleted) await lifetime.CancelAsync().ConfigureAwait(false);
                await request.Completion.Task.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }

    // Chamado sob _seriesGate. Uma vaga exclusiva para detalhes, outra compartilhada
    // por capas visíveis e sincronização. Uma seleção promove a consulta pendente.
    void DispatchSeries()
    {
        // Sem assinantes, uma consulta cancelada sai da fila, mas ainda pode
        // estar fechando a conexão. Adiar apenas a retomada do mesmo trabalho.
        bool Ready(SeriesRequest r) => !r.Started && !_activeSeriesJobs.Contains(r.Job);
        if (!_selectionBusy && _seriesInFlight.Values.FirstOrDefault(r =>
            Ready(r) && r.Priority == Priority.Selected) is { } selected)
        {
            _selectionBusy = true;
            StartSeries(selected, true);
        }
        if (!_prefetchBusy && _seriesInFlight.Values.Where(r =>
            Ready(r) && r.Priority != Priority.Selected).MaxBy(r => r.Priority) is { } prefetch)
        {
            _prefetchBusy = true;
            StartSeries(prefetch, false);
        }
    }

    void StartSeries(SeriesRequest request, bool selection)
    {
        request.Started = true;
        _activeSeriesJobs.Add(request.Job);
        _ = Task.Run(async () =>
        {
            try
            {
                await FetchAndSaveSeries(request.Job, request.Cancellation.Token, request.Client).ConfigureAwait(false);
                request.Completion.TrySetResult();
            }
            catch (OperationCanceledException ex) { request.Completion.TrySetCanceled(ex.CancellationToken); }
            catch (Exception ex) { request.Completion.TrySetException(ex); }
            finally
            {
                lock (_seriesGate)
                {
                    _activeSeriesJobs.Remove(request.Job);
                    if (selection) _selectionBusy = false;
                    else _prefetchBusy = false;
                    DispatchSeries();
                }
            }
        });
    }

    async Task FetchAndSaveSeries(SeriesJob job,CancellationToken ct,HttpClient? client)
    {
        string source,title,group,artwork;
        ContentMetadata metadata;
        using(var db=Open())
        using(var cmd=Cmd(db, """
            SELECT d.title,d.grp,d.artwork,d.synopsis,d.release_year,s.secret
            FROM deferred_series d CROSS JOIN catalog_source s
            WHERE d.series_id=$p0 AND d.generation=$p1 AND d.done=0 AND s.id=1
            """,job.Id,job.Generation))
        using(var reader=cmd.ExecuteReader())
        {
            if(!reader.Read()) return;
            title=reader.GetString(0); group=reader.GetString(1);
            artwork=DecodeArtwork(reader.GetValue(2)) ?? "";
            metadata=new ContentMetadata(reader.IsDBNull(3) ? "" : _secret.Unprotect((byte[])reader.GetValue(3)),
                reader.IsDBNull(4) ? null : reader.GetInt32(4));
            source=_secret.Unprotect((byte[])reader.GetValue(5));
        }
        try
        {
            bool partial=false;
            var episodes=await XtreamApiSource.FetchSeriesEpisodesAsync(source,job.Id,title,group,artwork,metadata,ct,client,
                () => partial=true).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            using var db=Open();
            using var tx=db.BeginTransaction();
            // O token de geração impede respostas antigas após reimportar ou esquecer a fonte.
            if(Convert.ToInt64(Scalar(db, """
                SELECT COUNT(*) FROM deferred_series WHERE series_id=$p0 AND generation=$p1 AND done=0
                AND EXISTS(SELECT 1 FROM catalog_source WHERE id=1)
                """,job.Id,job.Generation))!=1) return;
            long id=Convert.ToInt64(Scalar(db,"SELECT COALESCE(MAX(id),0) FROM channels"));
            long before=id;
            // Uma atualização parcial pode deixar lacunas nos IDs.
            long existing = id + episodes.Count > M3uParser.MaxItems
                ? Convert.ToInt64(Scalar(db,"SELECT COUNT(*) FROM channels")) : id;
            using var insert=PrepareChannelInsert(db);
            using var episode=PrepareEpisodeInsert(db);
            var cache=new ImportMetadataCache(_secret);
            using var exists = Cmd(db, "SELECT 1 FROM channels WHERE key=$p0 LIMIT 1", "");
            exists.Prepare();
            foreach(var row in episodes)
            {
                ct.ThrowIfCancellationRequested();
                exists.Parameters[0].Value = row.Key;
                if (exists.ExecuteScalar() is not null) continue;
                if(existing + (id-before) >= M3uParser.MaxItems) throw new FormatException("Limite do catálogo excedido.");
                InsertChannel(insert,episode,++id,row,cache);
            }
            Exec(db,"INSERT INTO search(rowid,name,grp) SELECT id,name,grp FROM channels WHERE id>$p0",before);
            // 0: pendente; 1: completo; 2: resposta parcial já aplicada.
            // O índice/status preexistente comporta o terceiro valor sem migração;
            // não deixar um item permanentemente incompleto ocupar a fila automática.
            Exec(db,"UPDATE deferred_series SET done=$p2,retry_at=0 WHERE series_id=$p0 AND generation=$p1",job.Id,job.Generation,partial ? 2 : 1);
            ct.ThrowIfCancellationRequested();
            tx.Commit();
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested) { throw; }
        catch
        {
            // Falha não apaga catálogo nem cache; intervalo persistente evita repetir em loop.
            using var db=Open();
            Exec(db,"UPDATE deferred_series SET retry_at=$p2 WHERE series_id=$p0 AND generation=$p1 AND done=0",
                job.Id,job.Generation,DateTimeOffset.UtcNow.AddMinutes(1).ToUnixTimeSeconds());
            throw;
        }
    }
}
