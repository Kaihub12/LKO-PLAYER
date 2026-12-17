using Core.Domain;
using Microsoft.Data.Sqlite;

namespace Infrastructure;

public sealed record ContentDetails(ChannelRow Channel, ContentMetadata Metadata)
{
    public DetailVisuals? Visuals { get; init; }
}
public sealed record DetailVisuals(string BackdropIdentity, string? Backdrop, string ThumbnailIdentity, string? Thumbnail);

public partial class ChannelStore
{
    static void MigrateMetadata(SqliteConnection db)
    {
        using var tx = db.BeginTransaction();
        HashSet<string> columns = new(StringComparer.OrdinalIgnoreCase);
        using (var cmd = Cmd(db, "PRAGMA table_info(channels)"))
        using (var reader = cmd.ExecuteReader())
            while (reader.Read()) columns.Add(reader.GetString(1));
        if (!columns.Contains("synopsis")) Exec(db, "ALTER TABLE channels ADD COLUMN synopsis BLOB");
        if (!columns.Contains("release_year")) Exec(db, "ALTER TABLE channels ADD COLUMN release_year INTEGER");
        if (Convert.ToInt64(Scalar(db, "PRAGMA user_version")) < 8)
            Exec(db, "PRAGMA user_version=8");
        tx.Commit();
    }

    public ContentDetails? ReadDetails(ChannelRow row)
    {
        using var db = Open();
        bool episodic = row.Kind == MediaKind.Series;
        string columns = episodic ? "c.media_kind,c.synopsis,c.release_year,s.visual_series_id,s.backdrop,s.thumbnail,c.url" :
            "c.media_kind,c.synopsis,c.release_year";
        using var cmd = Cmd(db, ChannelSelect.Replace("c.media_kind", columns) +
            (episodic ? " LEFT JOIN series_episodes s ON s.channel_id=c.id" : "") +
            " WHERE c.id=$p0 AND c.key=$p1 AND c.name=$p2 AND c.grp=$p3 AND c.media_kind=$p4",
            row.Id,row.Key,row.Name,row.Group,(int)row.Kind);
        using var reader = cmd.ExecuteReader();
        if (!reader.Read()) return null;
        var current = ReadRow(reader);
        var synopsis = reader.IsDBNull(9) ? "" : _secret.Unprotect((byte[])reader.GetValue(9));
        var year = reader.IsDBNull(10) ? null : reader.GetInt32(10).ToString(System.Globalization.CultureInfo.InvariantCulture);
        DetailVisuals? visuals = null;
        if (episodic && !reader.IsDBNull(11) && (!reader.IsDBNull(12) || !reader.IsDBNull(13)))
        {
            // Mesmo título/ID em outra conta não deve reutilizar o bitmap da primeira.
            // O prefixo de mídia é convertido em chave opaca antes de chegar à UI/cache.
            var seriesId=reader.GetString(11);
            var media=_secret.Unprotect((byte[])reader.GetValue(14));
            var split=media.LastIndexOf('/');
            if (split>0 && seriesId.Length is >=1 and <=19 && seriesId.All(char.IsAsciiDigit))
            {
                var scope=ArtworkIdentity("biblioteca",_cs,media[..split],seriesId);
                visuals=new(ArtworkIdentity("fundo",scope,"",""),DecodeArtwork(reader.GetValue(12)),
                    ArtworkIdentity("episódio",scope,row.Key,row.Name),DecodeArtwork(reader.GetValue(13)));
            }
        }
        return new(current, ContentMetadata.FromSource(synopsis, year)) { Visuals=visuals };
    }
}
