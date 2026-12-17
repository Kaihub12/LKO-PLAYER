using Core.Domain;
using Microsoft.Data.Sqlite;

namespace Infrastructure;

public partial class ChannelStore
{
    readonly SemaphoreSlim _seriesArtworkGate = new(1,1);
    long _seriesArtworkRetryAt;
    public sealed record SeriesArtworkReport(string Status,int Remote,int Local,int Matched,int Covers);
    public SeriesArtworkReport LastSeriesArtworkReport { get; private set; } = new("Ainda não consultado",0,0,0,0);
    const string ValidArtworkState = """
        EXISTS(SELECT 1 FROM series_artwork_state i WHERE i.id=1 AND
            (EXISTS(SELECT 1 FROM catalog_source c WHERE c.id=1 AND c.secret=i.source)
            OR (length(i.source)=0 AND NOT EXISTS(SELECT 1 FROM catalog_source))))
        """;

    static string ArtworkNameKey(string name)
    {
        // Marcadores de atualização do provedor (+/- seguidos de espaço) e
        // diferenças de espaços. Não retirar anos, números ou palavras.
        var value=name.Trim().Normalize(System.Text.NormalizationForm.FormC);
        while(value.Length>1 && (value[0]=='+' || value[0]=='-') && char.IsWhiteSpace(value[1]))
            value=value[1..].TrimStart();
        return string.Join(" ",value.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();
    }

    // Cache derivado, não muda as chaves nem o formato de backup v10. Recriado
    // em bases antigas; vinculado ao blob da fonte para impedir dados obsoletos.
    static void MigrateSeriesArtworkIndex(SqliteConnection db)
    {
        bool newMatchTable=Scalar(db,"SELECT 1 FROM sqlite_master WHERE type='table' AND name='series_artwork_match'") is null;
        Exec(db, """
            CREATE TABLE IF NOT EXISTS series_artwork_match(
                title TEXT NOT NULL, grp TEXT NOT NULL, series_id TEXT NOT NULL, generation TEXT NOT NULL,
                sample_id INTEGER, candidates BLOB, retry_at INTEGER NOT NULL DEFAULT 0,
                PRIMARY KEY(title,grp)
            );
            CREATE TABLE IF NOT EXISTS series_artwork_index(
                title TEXT NOT NULL, grp TEXT NOT NULL, series_id TEXT NOT NULL, artwork BLOB NOT NULL,
                PRIMARY KEY(title,grp)
            );
            CREATE TABLE IF NOT EXISTS series_metadata_index(
                title TEXT NOT NULL, grp TEXT NOT NULL, synopsis BLOB, release_year INTEGER,
                PRIMARY KEY(title,grp)
            );
            CREATE TABLE IF NOT EXISTS series_artwork_state(
                id INTEGER PRIMARY KEY CHECK(id=1), source BLOB NOT NULL, updated_at INTEGER NOT NULL
            );
            """);
        if(newMatchTable) Exec(db,"UPDATE series_artwork_state SET updated_at=0");
    }

    string? ReadIndexedSeriesArtwork(SqliteConnection db,SeriesTitle title) =>
        DecodeArtwork(Scalar(db,"SELECT a.artwork FROM series_artwork_index a WHERE a.title=$p0 AND a.grp=$p1 AND "+ValidArtworkState,title.Title,title.Group));

    // A chave primária já compara título e grupo. O ID e a amostra também
    // precisam ser iguais para que a miniatura alternativa continue utilizável.
    const string UpdateArtworkMatch = """
        ON CONFLICT(title,grp) DO UPDATE SET
            candidates=CASE WHEN series_artwork_match.series_id=excluded.series_id
                AND series_artwork_match.sample_id IS excluded.sample_id
                THEN series_artwork_match.candidates ELSE NULL END,
            series_id=excluded.series_id, generation=excluded.generation, sample_id=excluded.sample_id, retry_at=0
        """;

    static void FinishArtworkMatchRefresh(SqliteConnection db,string prefix,byte[] source)
    {
        Exec(db,"DELETE FROM series_artwork_match WHERE generation NOT GLOB $p0",prefix+"*");
        Exec(db,"INSERT OR REPLACE INTO series_artwork_state(id,source,updated_at) VALUES(1,$p0,$p1)",
            source,DateTimeOffset.UtcNow.ToUnixTimeSeconds());
    }

    // Só uma consulta de catálogo por vez; não faz get_series_info nem altera
    // os episódios. O índice só é substituído depois da resposta completa.
    public async Task<int> RefreshSeriesArtworkIndexAsync(bool allowHttp,bool force,CancellationToken token = default,HttpClient? client = null,bool recoverFromEpisodes=false)
    {
        await _seriesArtworkGate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            byte[] snapshot;
            string api;
            bool native=false, inferred=false;
            long seedId=0;
            byte[]? seedMedia=null;
            using (var db=Open())
            {
                snapshot=Scalar(db,"SELECT secret FROM catalog_source WHERE id=1") as byte[] ?? [];
                string? recognized=null;
                if(snapshot.Length>0)
                {
                    var saved=_secret.Unprotect(snapshot);
                    native=XtreamApiSource.IsLocation(saved);
                    recognized=native ? saved : XtreamApiSource.TryPlaylistLocation(saved);
                }
                else if(force && recoverFromEpisodes)
                {
                    // Somente por ação explícita. Não salvar credenciais novas nem
                    // modificar a fonte da lista; verificar cada associação abaixo.
                    using var cmd=Cmd(db,"SELECT c.id,c.url FROM series_episodes s JOIN channels c ON c.id=s.channel_id ORDER BY c.id LIMIT 32");
                    using var rows=cmd.ExecuteReader();
                    while(rows.Read())
                    {
                        var media=(byte[])rows.GetValue(1);
                        recognized=XtreamApiSource.SeriesSourceFromMedia(_secret.Unprotect(media),allowHttp);
                        if(recognized is not null) { seedId=rows.GetInt64(0); seedMedia=media; inferred=true; break; }
                    }
                }
                if(recognized is null)
                {
                    LastSeriesArtworkReport=new("Fonte Xtream não reconhecida ou HTTP não autorizado",0,0,0,0);
                    return 0;
                }
                api=recognized;
                if(new Uri(api).Scheme=="http" && !allowHttp)
                {
                    LastSeriesArtworkReport=new("HTTP não autorizado em Desempenho",0,0,0,0);
                    return 0;
                }
                long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                if (!force && (now < _seriesArtworkRetryAt ||
                    Scalar(db,"SELECT updated_at FROM series_artwork_state WHERE id=1 AND source=$p0",snapshot) is long last &&
                    now-last < 86400))
                    return 0;
                _seriesArtworkRetryAt=now+60;
            }

            List<Channel> remote = [];
            await foreach(var item in XtreamApiSource.StreamSeriesArtworkAsync(api,token,client).ConfigureAwait(false))
            {
                remote.Add(item);
                if (remote.Count>200000) throw new FormatException("Índice de séries excede o limite.");
            }
            if (remote.Count==0) { LastSeriesArtworkReport=new("API sem séries válidas",0,0,0,0); return 0; }
            token.ThrowIfCancellationRequested();

            using var write=Open();
            using var tx=write.BeginTransaction();
            var current=Scalar(write,"SELECT secret FROM catalog_source WHERE id=1") as byte[] ?? [];
            if (!current.AsSpan().SequenceEqual(snapshot)) return 0;
            if(inferred && (Scalar(write,"SELECT url FROM channels WHERE id=$p0",seedId) is not byte[] check ||
                !check.AsSpan().SequenceEqual(seedMedia!))) return 0;
            // Sem a mesma fonte persistida (ou a mesma amostra validada
            // abaixo, no modo inferido), não transferir candidatos anteriores.
            if (Scalar(write,"SELECT 1 FROM series_artwork_state WHERE id=1 AND source=$p0",snapshot) is null)
                Exec(write,"DELETE FROM series_artwork_match");

            // Tags distintas por associação e por reparo. Respostas em voo
            // da consulta anterior não podem atualizar o novo índice.
            var prefix=Guid.NewGuid().ToString("N")+":";
            int matchNumber=0;
            string NewGeneration() => prefix+(++matchNumber).ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (native)
            {
                int updated=0, covers=0;
                foreach(var item in remote)
                {
                    token.ThrowIfCancellationRequested();
                    var id=item.Key["xtream|series-index|".Length..];
                    var meta=item.Metadata ?? new ContentMetadata();
                    var cover=ArtworkAddress.Accept(item.Artwork,allowHttp:true);
                    int affected=Exec(write,"""
                        UPDATE deferred_series SET artwork=COALESCE($p3,artwork),
                        synopsis=COALESCE($p4,synopsis),release_year=COALESCE($p5,release_year)
                        WHERE series_id=$p0 AND title=$p1 AND (grp=$p2 OR $p2='')
                        """,id,item.Name,item.Group,cover is null ? DBNull.Value : _secret.Protect(cover),
                        meta.Synopsis.Length==0 ? DBNull.Value : _secret.Protect(meta.Synopsis),
                        meta.Year is int year ? year : DBNull.Value);
                    updated+=affected;
                    if(cover is not null) covers+=affected;
                    if(affected==1)
                        Exec(write,"""
                            INSERT INTO series_artwork_match(title,grp,series_id,generation)
                            SELECT d.title,d.grp,d.series_id,$p1 FROM deferred_series d WHERE d.series_id=$p0
                            AND (SELECT COUNT(*) FROM deferred_series x WHERE x.title=d.title AND x.grp=d.grp)=1
                            """+" "+UpdateArtworkMatch,id,NewGeneration());
                }
                FinishArtworkMatchRefresh(write,prefix,snapshot);
                token.ThrowIfCancellationRequested();
                tx.Commit();
                LastSeriesArtworkReport=new("Consulta concluída",remote.Count,updated,updated,covers);
                return updated;
            }
            var local=new List<(string Title,string Group,long Sample)>();
            using (var cmd=Cmd(write,"""
                SELECT s.series_title,c.grp,MIN(c.id) FROM series_episodes s
                JOIN channels c ON c.id=s.channel_id GROUP BY s.series_title,c.grp
                """))
            using (var reader=cmd.ExecuteReader())
                while(reader.Read())
                {
                    token.ThrowIfCancellationRequested();
                    local.Add((reader.GetString(0),reader.GetString(1),reader.GetInt64(2)));
                }
            // Identidade primeiro pelo título+categoria. Apenas quando ambos os
            // catálogos têm um único título equivalente, aceitar categoria diferente.
            // Nunca adivinhar entre remakes/homônimos ou nomes parecidos.
            var remoteByName=remote.GroupBy(x=>ArtworkNameKey(x.Name)).ToDictionary(g=>g.Key,g=>g.ToArray(),StringComparer.Ordinal);
            var localCounts=local.GroupBy(x=>ArtworkNameKey(x.Title)).ToDictionary(g=>g.Key,g=>g.Count(),StringComparer.Ordinal);
            Exec(write,"DELETE FROM series_artwork_index; DELETE FROM series_metadata_index;");
            int count=0, matched=0, coverCount=0;
            foreach(var item in local)
            {
                token.ThrowIfCancellationRequested();
                if(inferred && (Scalar(write,"SELECT url FROM channels WHERE id=$p0",item.Sample) is not byte[] sample ||
                    XtreamApiSource.SeriesSourceFromMedia(_secret.Unprotect(sample),allowHttp)!=api)) continue;
                var key=ArtworkNameKey(item.Title);
                if (!remoteByName.TryGetValue(key,out var choices)) continue;
                // Repetições idênticas de um mesmo ID não são homônimos.
                choices=choices.GroupBy(c=>(c.Key,c.Name,c.Group)).Select(g=>g.First()).ToArray();
                var exact=choices.Where(c=>string.Equals(c.Group.Trim(),item.Group.Trim(),StringComparison.OrdinalIgnoreCase)).ToArray();
                var candidate=exact.Length==1 && localCounts[key]==1 ? exact[0] :
                    exact.Length==0 && choices.Length==1 && localCounts[key]==1 ? choices[0] :
                    exact.Length==1 && string.Equals(exact[0].Name.Trim(),item.Title.Trim(),StringComparison.OrdinalIgnoreCase) ? exact[0] : null;
                if (candidate is null) continue;
                matched++;
                var id=candidate.Key["xtream|series-index|".Length..];
                Exec(write,"INSERT INTO series_artwork_match(title,grp,series_id,generation,sample_id) VALUES($p0,$p1,$p2,$p3,$p4) "+UpdateArtworkMatch,
                    item.Title,item.Group,id,NewGeneration(),inferred ? (object)item.Sample : DBNull.Value);
                var address=ArtworkAddress.Accept(candidate.Artwork,allowHttp:true);
                if (address is not null)
                {
                    Exec(write,"INSERT INTO series_artwork_index(title,grp,series_id,artwork) VALUES($p0,$p1,$p2,$p3)",
                        item.Title,item.Group,id,_secret.Protect(address));
                    coverCount++;
                }
                var meta=candidate.Metadata ?? new ContentMetadata();
                if (meta.Synopsis.Length>0 || meta.Year.HasValue)
                    Exec(write,"INSERT INTO series_metadata_index(title,grp,synopsis,release_year) VALUES($p0,$p1,$p2,$p3)",
                        item.Title,item.Group,meta.Synopsis.Length==0 ? DBNull.Value : _secret.Protect(meta.Synopsis),
                        meta.Year is int year ? year : DBNull.Value);
                if (address is not null || meta.Synopsis.Length>0 || meta.Year.HasValue) count++;
            }
            FinishArtworkMatchRefresh(write,prefix,snapshot);
            token.ThrowIfCancellationRequested();
            tx.Commit();
            LastSeriesArtworkReport=new("Consulta concluída",remote.Count,local.Count,matched,coverCount);
            return count;
        }
        finally { _seriesArtworkGate.Release(); }
    }
}
