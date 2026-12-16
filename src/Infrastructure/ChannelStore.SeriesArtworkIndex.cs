using Core.Domain;
using Microsoft.Data.Sqlite;

namespace Infrastructure;

public partial class ChannelStore
{
    readonly SemaphoreSlim _seriesArtworkGate = new(1,1);
    long _seriesArtworkRetryAt;

    // Cache derivado, não muda as chaves nem o formato de backup v10. Recriado
    // em bases antigas; vinculado ao blob da fonte para impedir dados obsoletos.
    static void MigrateSeriesArtworkIndex(SqliteConnection db)
    {
        Exec(db, """
            CREATE TABLE IF NOT EXISTS series_artwork_index(
                title TEXT NOT NULL, grp TEXT NOT NULL, series_id TEXT NOT NULL, artwork BLOB NOT NULL,
                PRIMARY KEY(title,grp)
            );
            CREATE TABLE IF NOT EXISTS series_artwork_state(
                id INTEGER PRIMARY KEY CHECK(id=1), source BLOB NOT NULL, updated_at INTEGER NOT NULL
            );
            """);
    }

    string? ReadIndexedSeriesArtwork(SqliteConnection db,SeriesTitle title) =>
        DecodeArtwork(Scalar(db,"""
            SELECT a.artwork FROM series_artwork_index a
            WHERE a.title=$p0 AND a.grp=$p1 AND EXISTS(
                SELECT 1 FROM series_artwork_state i JOIN catalog_source c ON c.id=1 AND c.secret=i.source WHERE i.id=1)
            """,title.Title,title.Group));

    // Só uma consulta de catálogo por vez; não faz get_series_info nem altera
    // os episódios. O índice só é substituído depois da resposta completa.
    public async Task<int> RefreshSeriesArtworkIndexAsync(bool allowHttp,bool force,CancellationToken token = default,HttpClient? client = null)
    {
        await _seriesArtworkGate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            byte[] snapshot;
            string api;
            using (var db=Open())
            {
                if (Scalar(db,"SELECT secret FROM catalog_source WHERE id=1") is not byte[] encrypted) return 0;
                snapshot=encrypted;
                var saved=_secret.Unprotect(encrypted);
                // Listas nativas já têm o índice oficial deferred_series.
                if (XtreamApiSource.TryPlaylistLocation(saved) is not { } recognized) return 0;
                api=recognized;
                if (new Uri(api).Scheme=="http" && !allowHttp) return 0;
                long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                if (!force && (now < _seriesArtworkRetryAt ||
                    Scalar(db,"SELECT updated_at FROM series_artwork_state WHERE id=1 AND source=$p0",snapshot) is long last &&
                    now-last < 86400))
                    return 0;
                _seriesArtworkRetryAt=now+60;
            }

            List<Channel> remote = [];
            await foreach(var item in XtreamApiSource.StreamAsync(api,token,client,deferredSeries:true,section:MediaKind.Series).ConfigureAwait(false))
            {
                remote.Add(item);
                if (remote.Count>200000) throw new FormatException("Índice de séries excede o limite.");
            }
            if (remote.Count==0) return 0;
            token.ThrowIfCancellationRequested();

            using var write=Open();
            using var tx=write.BeginTransaction();
            if (Scalar(write,"SELECT secret FROM catalog_source WHERE id=1") is not byte[] current ||
                !current.AsSpan().SequenceEqual(snapshot)) return 0;
            var local=new List<(string Title,string Group)>();
            using (var cmd=Cmd(write,"""
                SELECT DISTINCT s.series_title,c.grp FROM series_episodes s
                JOIN channels c ON c.id=s.channel_id
                """))
            using (var reader=cmd.ExecuteReader())
                while(reader.Read())
                {
                    token.ThrowIfCancellationRequested();
                    local.Add((reader.GetString(0),reader.GetString(1)));
                }
            // Identidade primeiro pelo título+categoria. Apenas quando ambos os
            // catálogos têm um único título equivalente, aceitar categoria diferente.
            // Nunca adivinhar entre remakes/homônimos ou nomes parecidos.
            static string NameKey(string name) => name.Trim().ToUpperInvariant();
            var remoteByName=remote.GroupBy(x=>NameKey(x.Name)).ToDictionary(g=>g.Key,g=>g.ToArray(),StringComparer.Ordinal);
            var localCounts=local.GroupBy(x=>NameKey(x.Title)).ToDictionary(g=>g.Key,g=>g.Count(),StringComparer.Ordinal);
            Exec(write,"DELETE FROM series_artwork_index; DELETE FROM series_artwork_state");
            int count=0;
            foreach(var item in local)
            {
                token.ThrowIfCancellationRequested();
                var key=NameKey(item.Title);
                if (!remoteByName.TryGetValue(key,out var choices)) continue;
                var exact=choices.Where(c=>string.Equals(c.Group.Trim(),item.Group.Trim(),StringComparison.OrdinalIgnoreCase)).ToArray();
                var candidate=exact.Length==1 ? exact[0] :
                    exact.Length==0 && choices.Length==1 && localCounts[key]==1 ? choices[0] : null;
                if (candidate is null || ArtworkAddress.Accept(candidate.Artwork,allowHttp:true) is not { } address) continue;
                var id=candidate.Key["xtream|series-index|".Length..];
                Exec(write,"INSERT INTO series_artwork_index(title,grp,series_id,artwork) VALUES($p0,$p1,$p2,$p3)",
                    item.Title,item.Group,id,_secret.Protect(address));
                count++;
            }
            Exec(write,"INSERT INTO series_artwork_state(id,source,updated_at) VALUES(1,$p0,$p1)",snapshot,DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            token.ThrowIfCancellationRequested();
            tx.Commit();
            return count;
        }
        finally { _seriesArtworkGate.Release(); }
    }
}
