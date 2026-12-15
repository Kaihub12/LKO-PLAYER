using Core.Domain;
using Microsoft.Data.Sqlite;

namespace Infrastructure;

public sealed record ContentDetails(ChannelRow Channel, ContentMetadata Metadata);

public partial class ChannelStore
{
    static void MigrateMetadata(SqliteConnection db)
    {
        using var tx = db.BeginTransaction();
        HashSet<string> columns = new(StringComparer.OrdinalIgnoreCase);
        using (var cmd = Cmd(db, "PRAGMA table_info(channels)"))
        using (var reader = cmd.ExecuteReader())
            while (reader.Read()) columns.Add(reader.GetString(1));
        if (!columns.Contains("synopsis")) Cmd(db, "ALTER TABLE channels ADD COLUMN synopsis BLOB").ExecuteNonQuery();
        if (!columns.Contains("release_year")) Cmd(db, "ALTER TABLE channels ADD COLUMN release_year INTEGER").ExecuteNonQuery();
        if (Convert.ToInt64(Cmd(db, "PRAGMA user_version").ExecuteScalar()) < 8)
            Cmd(db, "PRAGMA user_version=8").ExecuteNonQuery();
        tx.Commit();
    }

    public ContentDetails? ReadDetails(ChannelRow row)
    {
        using var db = Open();
        using var cmd = Cmd(db, ChannelSelect.Replace("c.media_kind", "c.media_kind,c.synopsis,c.release_year") +
            " WHERE c.id=$p0 AND c.key=$p1", row.Id, row.Key);
        using var reader = cmd.ExecuteReader();
        if (!reader.Read()) return null;
        var current = ReadRow(reader);
        var synopsis = reader.IsDBNull(9) ? "" : _secret.Unprotect((byte[])reader.GetValue(9));
        var year = reader.IsDBNull(10) ? null : reader.GetInt32(10).ToString(System.Globalization.CultureInfo.InvariantCulture);
        return new(current, ContentMetadata.FromSource(synopsis, year));
    }
}
