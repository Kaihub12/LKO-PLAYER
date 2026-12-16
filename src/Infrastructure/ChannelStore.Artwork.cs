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
        using var tx = db.BeginTransaction(deferred:true);
        // A galeria agrupa por título e categoria. Não escolher um ID arbitrário entre homônimos.
        object? basic = null;
        using (var index = Cmd(db,"SELECT artwork FROM deferred_series WHERE title=$p0 AND grp=$p1 LIMIT 2",
            title.Title,title.Group))
        using (var rows = index.ExecuteReader())
        {
            if (rows.Read()) basic = rows.GetValue(0);
            if (rows.Read()) return null;
        }
        using var cmd = Cmd(db, """
            SELECT DISTINCT c.artwork FROM series_episodes s JOIN channels c ON c.id=s.channel_id
            WHERE s.series_title=$p0 AND c.grp=$p1 AND c.artwork IS NOT NULL
            LIMIT 2
            """, title.Title, title.Group);
        using var reader = cmd.ExecuteReader();
        if (!reader.Read()) return DecodeArtwork(basic);
        var address = DecodeArtwork(reader.GetValue(0));
        // Capas conflitantes de episódios não representam a série inteira.
        return reader.Read() ? DecodeArtwork(basic) : address;
    }

    string? DecodeArtwork(object? value) => value is byte[] bytes
        ? ArtworkAddress.Accept(_secret.Unprotect(bytes), allowHttp: true) : null;
}
