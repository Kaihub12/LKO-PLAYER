using Core.Domain;

namespace Infrastructure;

public partial class ChannelStore
{
    public async Task<ProviderMovieInfo?> ProviderMovieInfoAsync(ChannelRow row,bool allowHttp,CancellationToken token)
    {
        if (row.Kind != MediaKind.Movie) return null;
        string source,media;
        using (var db = Open())
        using (var tx = db.BeginTransaction(deferred:true))
        {
            using var cmd = Cmd(db,"""
                SELECT c.url,s.secret FROM channels c LEFT JOIN catalog_source s ON s.id=1
                WHERE c.id=$p0 AND c.key=$p1
                """,row.Id,row.Key);
            using var reader = cmd.ExecuteReader();
            if (!reader.Read()) return null;
            media = _secret.Unprotect((byte[])reader.GetValue(0));
            source = reader.IsDBNull(1) ? "" : _secret.Unprotect((byte[])reader.GetValue(1));
        }
        if (source.Length==0) source=XtreamApiSource.MovieSourceFromMedia(media,allowHttp) ?? "";
        var info=await XtreamApiSource.FetchMovieInfoAsync(source,media,allowHttp,token).ConfigureAwait(false);
        if(info is not null && ArtworkAddress.Accept(info.Artwork,allowHttp:true) is { } artwork)
        {
            using var db=Open();
            // Só persistir se a linha ainda corresponde à mídia consultada.
            using var tx=db.BeginTransaction();
            if(Scalar(db,"SELECT url FROM channels WHERE id=$p0 AND key=$p1",row.Id,row.Key) is byte[] current &&
                _secret.Unprotect(current)==media)
                Exec(db,"UPDATE channels SET artwork=$p2 WHERE id=$p0 AND key=$p1",row.Id,row.Key,_secret.Protect(artwork));
            tx.Commit();
        }
        return info;
    }
}
