using Core.Domain;
using Microsoft.Data.Sqlite;

namespace Infrastructure;

public partial class ChannelStore
{
    static void MigrateArtwork(SqliteConnection db)
    {
        using var tx = db.BeginTransaction();
        bool present = false;
        using (var cmd = Cmd(db, "PRAGMA table_info(channels)"))
        using (var reader = cmd.ExecuteReader())
            while (reader.Read()) present |= reader.GetString(1) == "artwork";
        if (!present) Exec(db, "ALTER TABLE channels ADD COLUMN artwork BLOB");
        if (Convert.ToInt64(Scalar(db, "PRAGMA user_version")) < 7)
            Exec(db, "PRAGMA user_version=7");
        tx.Commit();
    }

    public string? ArtworkFor(ChannelRow row)
    {
        using var db = Open();
        using var cmd = Cmd(db, "SELECT artwork FROM channels WHERE id=$p0 AND key=$p1", row.Id, row.Key);
        return DecodeArtwork(cmd.ExecuteScalar());
    }

    public string? ArtworkFor(SeriesTitle title)
    {
        using var db = Open();
        using var cmd = Cmd(db, """
            SELECT c.artwork FROM series_episodes s JOIN channels c ON c.id=s.channel_id
            WHERE s.series_title=$p0 AND c.grp=$p1 AND c.artwork IS NOT NULL
            ORDER BY s.season,s.episode,c.id LIMIT 1
            """, title.Title, title.Group);
        var value = cmd.ExecuteScalar();
        if (value is byte[]) return DecodeArtwork(value);
        using var basic = Cmd(db,"SELECT artwork FROM deferred_series WHERE title=$p0 AND grp=$p1 AND artwork IS NOT NULL LIMIT 1",title.Title,title.Group);
        return DecodeArtwork(basic.ExecuteScalar());
    }

    string? DecodeArtwork(object? value) => value is byte[] bytes
        ? ArtworkAddress.Accept(_secret.Unprotect(bytes), allowHttp: true) : null;
}
