using Core.Domain;

namespace Infrastructure;

public partial class ChannelStore
{
    public async Task<ProviderMovieInfo?> ProviderMovieInfoAsync(ChannelRow row,bool allowHttp,
        CancellationToken token,HttpClient? client = null)
    {
        if (row.Kind != MediaKind.Movie) return null;
        string source;
        byte[] media;
        int? year;
        bool missingSynopsis;
        using (var db = Open())
        using (var cmd = Cmd(db,"""
            SELECT c.url,s.secret,c.release_year,c.synopsis IS NULL FROM channels c
            LEFT JOIN catalog_source s ON s.id=1 WHERE c.id=$p0 AND c.key=$p1
            """,row.Id,row.Key))
        using (var reader = cmd.ExecuteReader())
        {
            if (!reader.Read()) return null;
            media = (byte[])reader.GetValue(0);
            source = reader.IsDBNull(1) ? "" : _secret.Unprotect((byte[])reader.GetValue(1));
            year = reader.IsDBNull(2) ? null : reader.GetInt32(2);
            missingSynopsis = reader.GetBoolean(3);
        }
        var url = _secret.Unprotect(media);
        if (source.Length==0) source=XtreamApiSource.MovieSourceFromMedia(url,allowHttp) ?? "";
        var info = await XtreamApiSource.FetchMovieInfoAsync(source,url,allowHttp,token,client).ConfigureAwait(false);
        if (info is null || (year.HasValue && info.Metadata.Year.HasValue && year != info.Metadata.Year)) return null;
        token.ThrowIfCancellationRequested();
        var metadata = info.Metadata;
        if ((missingSynopsis && metadata.Synopsis.Length>0) || (year is null && metadata.Year.HasValue))
        {
            using var db = Open();
            // A URL cifrada também identifica a geração da mídia. Preservar os dados originais.
            if (Exec(db,"""
                UPDATE channels SET synopsis=COALESCE(synopsis,$p3),release_year=COALESCE(release_year,$p4)
                WHERE id=$p0 AND key=$p1 AND url=$p2
                """,row.Id,row.Key,media,metadata.Synopsis.Length==0 ? DBNull.Value : _secret.Protect(metadata.Synopsis),
                metadata.Year.HasValue ? metadata.Year.Value : DBNull.Value) != 1) return null;
        }
        return new ProviderMovieInfo(info.ArtworkCandidates,metadata with { Year = year ?? metadata.Year },info.TmdbId,media);
    }

    // A tela chama somente após validar e decodificar a imagem. Uma consulta de sinopse não substitui a capa.
    public bool SaveMovieArtwork(ChannelRow row,ProviderMovieInfo info,string address,CancellationToken token)
    {
        if (info.Media is null || !info.ArtworkCandidates.Contains(address,StringComparer.Ordinal) ||
            ArtworkAddress.Accept(address,allowHttp:true) is not { } artwork) return false;
        token.ThrowIfCancellationRequested();
        using var db = Open();
        return Exec(db,"UPDATE channels SET artwork=$p3 WHERE id=$p0 AND key=$p1 AND url=$p2",
            row.Id,row.Key,info.Media,_secret.Protect(artwork))==1;
    }
}
