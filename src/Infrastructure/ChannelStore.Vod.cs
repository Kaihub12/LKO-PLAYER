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
                SELECT c.url,s.secret FROM channels c CROSS JOIN catalog_source s
                WHERE c.id=$p0 AND c.key=$p1 AND s.id=1
                """,row.Id,row.Key);
            using var reader = cmd.ExecuteReader();
            if (!reader.Read()) return null;
            media = _secret.Unprotect((byte[])reader.GetValue(0));
            source = _secret.Unprotect((byte[])reader.GetValue(1));
        }
        return await XtreamApiSource.FetchMovieInfoAsync(source,media,allowHttp,token).ConfigureAwait(false);
    }
}
