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
            Exec(db, "ALTER TABLE channels ADD COLUMN media_kind INTEGER NOT NULL DEFAULT 0");
            // Migração sem descriptografar URLs antigas: categorias conhecidas bastam.
            List<string> groups = [];
            using (var cmd = Cmd(db, "SELECT DISTINCT grp FROM channels WHERE grp IS NOT NULL"))
            using (var reader = cmd.ExecuteReader())
                while (reader.Read()) groups.Add(reader.GetString(0));
            foreach (var group in groups)
            {
                var kind = MediaClassifier.Classify(group);
                if (kind != MediaKind.Unknown)
                    Exec(db, "UPDATE channels SET media_kind=$p0 WHERE grp=$p1", (int)kind, group);
            }
        }
        Exec(db, "CREATE INDEX IF NOT EXISTS channels_media_kind ON channels(media_kind,id)");
        if (Convert.ToInt64(Scalar(db, "PRAGMA user_version")) < 5)
            Exec(db, "PRAGMA user_version=5");
        tx.Commit();
    }
}
