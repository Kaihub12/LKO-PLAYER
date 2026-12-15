using Core.Domain;
using Microsoft.Data.Sqlite;

namespace Infrastructure;

public partial class ChannelStore
{
    static void MigrateMediaKind(SqliteConnection db)
    {
        using var tx = db.BeginTransaction();
        bool present = false;
        using (var cmd = Cmd(db, "PRAGMA table_info(channels)"))
        using (var reader = cmd.ExecuteReader())
            while (reader.Read()) present |= reader.GetString(1) == "media_kind";
        if (!present)
        {
            Cmd(db, "ALTER TABLE channels ADD COLUMN media_kind INTEGER NOT NULL DEFAULT 0").ExecuteNonQuery();
            // Migração sem descriptografar URLs antigas: categorias conhecidas bastam.
            List<string> groups = [];
            using (var cmd = Cmd(db, "SELECT DISTINCT grp FROM channels WHERE grp IS NOT NULL"))
            using (var reader = cmd.ExecuteReader())
                while (reader.Read()) groups.Add(reader.GetString(0));
            foreach (var group in groups)
            {
                var kind = MediaClassifier.Classify(group);
                if (kind != MediaKind.Unknown)
                    Cmd(db, "UPDATE channels SET media_kind=$p0 WHERE grp=$p1", (int)kind, group).ExecuteNonQuery();
            }
        }
        Cmd(db, "CREATE INDEX IF NOT EXISTS channels_media_kind ON channels(media_kind,id)").ExecuteNonQuery();
        if (Convert.ToInt64(Cmd(db, "PRAGMA user_version").ExecuteScalar()) < 5)
            Cmd(db, "PRAGMA user_version=5").ExecuteNonQuery();
        tx.Commit();
    }
}
