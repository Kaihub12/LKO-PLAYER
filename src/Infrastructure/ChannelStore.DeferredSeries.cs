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

    void InsertDeferredSeries(SqliteConnection db,Channel ch)
    {
        var id = ch.Key["xtream|series-index|".Length..];
        if (id.Length is < 1 or > 19 || !id.All(char.IsAsciiDigit)) throw new FormatException("Série inválida.");
        var artwork = ArtworkAddress.Accept(ch.Artwork,allowHttp:true);
        var metadata = ch.Metadata ?? new ContentMetadata();
        Exec(db, """
            INSERT INTO deferred_series(series_id,generation,title,grp,normalized,artwork,synopsis,release_year)
            VALUES($p0,$p1,$p2,$p3,$p4,$p5,$p6,$p7)
            """,id,Guid.NewGuid().ToString("N"),ch.Name,ch.Group,EpgGuide.NormalizeName(ch.Name),
            artwork is null ? DBNull.Value : (object)_secret.Protect(artwork),
            metadata.Synopsis.Length==0 ? DBNull.Value : (object)_secret.Protect(metadata.Synopsis),
            metadata.Year is int year ? (object)year : DBNull.Value);
    }

    sealed record SeriesJob(string Id,string Generation);
    readonly object _seriesGate = new();
    readonly Dictionary<SeriesJob,Task> _seriesInFlight = new();
    readonly SemaphoreSlim _seriesInteractive = new(1,1);
    readonly SemaphoreSlim _seriesBackground = new(1,1);

    List<SeriesJob> FindSeriesJobs(string title,string group,bool interactive,string search="")
    {
        using var db=Open();
        var sql = """
            SELECT series_id,generation FROM deferred_series
            WHERE done=0 AND EXISTS(SELECT 1 FROM catalog_source WHERE id=1)
            """ + (interactive ? " AND title=$p0 AND grp=$p1" :
            " AND retry_at<=$p2 ORDER BY CASE WHEN $p3<>'' AND instr(normalized,$p3)>0 THEN 0 ELSE 1 END,retry_at,series_id LIMIT 1");
        using var cmd=Cmd(db,sql,title,group,DateTimeOffset.UtcNow.ToUnixTimeSeconds(),EpgGuide.NormalizeName(search));
        using var reader=cmd.ExecuteReader();
        List<SeriesJob> jobs=[];
        while(reader.Read()) jobs.Add(new(reader.GetString(0),reader.GetString(1)));
        return jobs;
    }

    public async Task EnsureSeriesAsync(SeriesTitle title,CancellationToken ct,HttpClient? client=null)
    {
        var jobs=await Task.Run(()=>FindSeriesJobs(title.Title,title.Group,true),ct).ConfigureAwait(false);
        foreach(var job in jobs)
        {
            ct.ThrowIfCancellationRequested();
            await QueueSeries(job,true,ct,client).WaitAsync(ct).ConfigureAwait(false);
        }
    }

    // A pesquisa consulta títulos locais imediatamente. A próxima tarefa de fundo
    // favorece a busca atual; uma seleção possui faixa reservada.
    public async Task<bool> SyncNextSeriesAsync(string search,CancellationToken ct,HttpClient? client=null)
    {
        var jobs=await Task.Run(()=>FindSeriesJobs("","",false,search),ct).ConfigureAwait(false);
        if(jobs.Count==0) return false;
        await QueueSeries(jobs[0],false,ct,client).ConfigureAwait(false);
        return true;
    }

    Task QueueSeries(SeriesJob job,bool interactive,CancellationToken ct,HttpClient? client)
    {
        lock(_seriesGate)
        {
            if(_seriesInFlight.TryGetValue(job,out var existing)) return existing;
            var task=Task.Run(async ()=>
            {
                var lane=interactive ? _seriesInteractive : _seriesBackground;
                await lane.WaitAsync(ct).ConfigureAwait(false);
                try { await FetchAndSaveSeries(job,ct,client).ConfigureAwait(false); }
                finally { lane.Release(); }
            });
            _seriesInFlight[job]=task;
            _=task.ContinueWith(t=>
            {
                _=t.Exception;
                lock(_seriesGate) _seriesInFlight.Remove(job);
            },CancellationToken.None,TaskContinuationOptions.ExecuteSynchronously,TaskScheduler.Default);
            return task;
        }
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
            var episodes=await XtreamApiSource.FetchSeriesEpisodesAsync(source,job.Id,title,group,artwork,metadata,ct,client).ConfigureAwait(false);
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
            using var insert=PrepareChannelInsert(db);
            using var episode=PrepareEpisodeInsert(db);
            var cache=new ImportMetadataCache(_secret);
            foreach(var row in episodes)
            {
                ct.ThrowIfCancellationRequested();
                if(Convert.ToInt64(Scalar(db,"SELECT COUNT(*) FROM channels WHERE key=$p0",row.Key))!=0) continue;
                if(id>=M3uParser.MaxItems) throw new FormatException("Limite do catálogo excedido.");
                InsertChannel(insert,episode,++id,row,cache);
            }
            Exec(db,"INSERT INTO search(rowid,name,grp) SELECT id,name,grp FROM channels WHERE id>$p0",before);
            Exec(db,"UPDATE deferred_series SET done=1,retry_at=0 WHERE series_id=$p0 AND generation=$p1",job.Id,job.Generation);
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
