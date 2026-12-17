using Core.Domain;
using Microsoft.Data.Sqlite;

namespace Infrastructure;

public partial class ChannelStore
{
    public sealed record SeriesVisualRepair(bool Identified, int Episodes, string? Poster);

    // Ação manual no detalhe. Somente uma série nativa, de identidade inequívoca.
    // Não reimporta a lista nem grava episódios, favoritos, posições ou histórico.
    public async Task<SeriesVisualRepair> RepairSeriesVisualsAsync(SeriesTitle title,bool allowHttp,
        CancellationToken token = default,HttpClient? client = null)
    {
        string id,generation,api;
        byte[] source;
        using(var db=Open())
        using(var cmd=Cmd(db,"""
            SELECT d.series_id,d.generation,s.secret FROM deferred_series d CROSS JOIN catalog_source s
            WHERE d.title=$p0 AND d.grp=$p1 AND s.id=1 LIMIT 2
            """,title.Title,title.Group))
        using(var r=cmd.ExecuteReader())
        {
            if (!r.Read()) return new(false,0,null);
            id=r.GetString(0); generation=r.GetString(1); source=(byte[])r.GetValue(2);
            if (r.Read()) return new(false,0,null);
            api=_secret.Unprotect(source);
            if (!XtreamApiSource.IsLocation(api) || (!allowHttp && new Uri(api).Scheme=="http"))
                return new(false,0,null);
        }
        var rows=await XtreamApiSource.FetchSeriesEpisodesAsync(api,id,title.Title,title.Group,"",
            new ContentMetadata(),token,client).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        using var write=Open();
        using var tx=write.BeginTransaction();
        if (Scalar(write,"""
            SELECT 1 FROM deferred_series d CROSS JOIN catalog_source c
            WHERE d.series_id=$p0 AND d.generation=$p1 AND d.title=$p2 AND d.grp=$p3
            AND c.id=1 AND c.secret=$p4 AND (SELECT COUNT(*) FROM deferred_series WHERE title=$p2 AND grp=$p3)=1
            """,id,generation,title.Title,title.Group,source) is null) return new(false,0,null);
        var poster=ArtworkAddress.Accept(rows.FirstOrDefault()?.Artwork,allowHttp);
        var cache=new ImportMetadataCache(_secret);
        var meta=rows.FirstOrDefault()?.Metadata;
        Exec(write,"""
            UPDATE deferred_series SET artwork=COALESCE($p1,artwork),synopsis=COALESCE($p2,synopsis),
                release_year=COALESCE($p3,release_year) WHERE series_id=$p0
            """,id,poster is null ? DBNull.Value : cache.Protect(poster),
            meta?.Synopsis is {Length:>0} synopsis ? cache.Protect(synopsis) : DBNull.Value,
            meta?.Year is int year ? year : DBNull.Value);
        using var find=Cmd(write,"""
            SELECT c.id,c.url FROM channels c JOIN series_episodes s ON s.channel_id=c.id
            WHERE c.key=$p0 AND c.grp=$p1 AND s.series_title=$p2 LIMIT 2
            ""","",title.Group,title.Title);
        using var save=Cmd(write,"UPDATE series_episodes SET visual_series_id=$p1,backdrop=COALESCE($p2,backdrop),thumbnail=COALESCE($p3,thumbnail) WHERE channel_id=$p0 AND (visual_series_id IS NULL OR visual_series_id=$p1)",
            0L,id,DBNull.Value,DBNull.Value);
        int matched=0;
        foreach (var row in rows)
        {
            token.ThrowIfCancellationRequested();
            if (row.Visuals is not {} visuals) continue;
            find.Parameters[0].Value=row.Key;
            long channelId;
            using (var r=find.ExecuteReader())
            {
                if (!r.Read() || _secret.Unprotect((byte[])r.GetValue(1))!=row.Url) continue;
                channelId=r.GetInt64(0);
                if (r.Read()) continue;
            }
            save.Parameters[0].Value=channelId;
            save.Parameters[2].Value=ArtworkAddress.Accept(visuals.Backdrop,allowHttp) is {} bg ? cache.Protect(bg) : DBNull.Value;
            save.Parameters[3].Value=ArtworkAddress.Accept(visuals.Thumbnail,allowHttp) is {} thumb ? cache.Protect(thumb) : DBNull.Value;
            if(save.Parameters[2].Value is DBNull && save.Parameters[3].Value is DBNull) continue;
            matched+=save.ExecuteNonQuery();
        }
        token.ThrowIfCancellationRequested();
        tx.Commit();
        return new(true,matched,poster);
    }
}
