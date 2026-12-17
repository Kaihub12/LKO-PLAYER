using Core.Domain;
using System.Text.Json;

namespace Infrastructure;

public partial class ChannelStore
{
    public string[] ReadCachedSeriesArtworkAlternatives(SeriesTitle title, bool allowHttp)
    {
        using var db = Open();
        if (Scalar(db, "SELECT m.candidates FROM series_artwork_match m WHERE m.title=$p0 AND m.grp=$p1 AND " +
            ValidArtworkState,title.Title,title.Group) is not byte[] cached) return [];
        return (JsonSerializer.Deserialize<string[]>(_secret.Unprotect(cached)) ?? [])
            .Select(value => ArtworkAddress.Accept(value,allowHttp)).OfType<string>()
            .Distinct(StringComparer.Ordinal).Take(8).ToArray();
    }

    // O índice mapeia inclusive títulos sem cover. Nunca adivinhar series_id
    // a partir do ID de um episódio. As alternativas são protegidas e expiram.
    public async Task<string[]> SeriesArtworkAlternativesAsync(SeriesTitle title,bool allowHttp,
        CancellationToken token=default,HttpClient? client=null)
    {
        string generation,id,api;
        long reservation;
        using(var db=Open())
        using(var tx=db.BeginTransaction())
        {
            string? source;
            long? sample;
            byte[]? cached;
            long retry;
            using(var cmd=Cmd(db,"""
                SELECT m.series_id,m.generation,m.sample_id,m.candidates,m.retry_at,
                    (SELECT secret FROM catalog_source WHERE id=1)
                FROM series_artwork_match m WHERE m.title=$p0 AND m.grp=$p1 AND
                """+" "+ValidArtworkState,title.Title,title.Group))
            using(var r=cmd.ExecuteReader())
            {
                if(!r.Read()) return [];
                id=r.GetString(0); generation=r.GetString(1);
                sample=r.IsDBNull(2) ? null : r.GetInt64(2);
                cached=r.IsDBNull(3) ? null : (byte[])r.GetValue(3);
                retry=r.GetInt64(4);
                source=r.IsDBNull(5) ? null : _secret.Unprotect((byte[])r.GetValue(5));
            }
            var resolved=source is not null ? (XtreamApiSource.IsLocation(source) ? source :
                XtreamApiSource.TryPlaylistLocation(source)) :
                sample.HasValue && Scalar(db,"SELECT url FROM channels WHERE id=$p0",sample.Value) is byte[] media ?
                XtreamApiSource.SeriesSourceFromMedia(_secret.Unprotect(media),allowHttp) : null;
            if(resolved is null || (new Uri(resolved).Scheme=="http" && !allowHttp)) return [];
            api=resolved;
            long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if(retry>now)
                return cached is null ? [] : JsonSerializer.Deserialize<string[]>(_secret.Unprotect(cached)) ?? [];
            token.ThrowIfCancellationRequested();
            reservation=now+90;
            Exec(db,"UPDATE series_artwork_match SET retry_at=$p1 WHERE generation=$p0",generation,reservation);
            tx.Commit();
        }

        string[] candidates;
        try
        {
            candidates=await XtreamApiSource.FetchSeriesArtworkAlternativesAsync(api,id,allowHttp,token,client).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
        }
        catch(OperationCanceledException) when(token.IsCancellationRequested)
        {
            // Ao sair da tela, liberar apenas a reserva desta consulta.
            using var cleanup=Open();
            Exec(cleanup,"UPDATE series_artwork_match SET retry_at=0 WHERE generation=$p0 AND retry_at=$p1",
                generation,reservation);
            throw;
        }
        catch(Exception) when(client is null) { return []; }
        using var write=Open();
        // A geração muda ao recarregar/esquecer a fonte. Resposta antiga não
        // deve ser aplicada a um catálogo que já não contém a mesma série.
        if(Exec(write,"UPDATE series_artwork_match SET candidates=$p1,retry_at=$p2 WHERE generation=$p0 AND retry_at=$p3",
            generation,_secret.Protect(JsonSerializer.Serialize(candidates)),
            DateTimeOffset.UtcNow.AddMinutes(candidates.Length>0 ? 60 : 2).ToUnixTimeSeconds(),reservation)!=1) return [];
        return candidates;
    }
}
