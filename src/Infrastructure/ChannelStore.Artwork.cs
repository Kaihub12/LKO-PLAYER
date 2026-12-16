using System.Security.Cryptography;
using System.Text;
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

    // Provedores podem reciclar o ID e a URL de uma capa para outra obra.
    // Posição na lista, histórico e favoritos não fazem parte da identidade.
    public static string ArtworkIdentity(ChannelRow row) =>
        ArtworkIdentity(((int)row.Kind).ToString(System.Globalization.CultureInfo.InvariantCulture),row.Key,row.Name,row.Group);

    public static string ArtworkIdentity(SeriesTitle title) =>
        ArtworkIdentity("series","",title.Title,title.Group);

    static string ArtworkIdentity(string kind,string key,string name,string group)
    {
        var identity = FormattableString.Invariant($"{kind}:{key.Length}:{key}{name.Length}:{name}{group}");
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
    }

    public string? ArtworkFor(ChannelRow row)
    {
        using var db = Open();
        using var cmd = Cmd(db, """
            SELECT artwork FROM channels WHERE id=$p0 AND key=$p1 AND name=$p2 AND grp=$p3 AND media_kind=$p4
            """,row.Id,row.Key,row.Name,row.Group,(int)row.Kind);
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
        // A capa fornecida no índice nativo é mais específica que a imagem de um episódio.
        if (DecodeArtwork(basic) is { } nativeCover) return nativeCover;
        if (ReadIndexedSeriesArtwork(db,title) is { } indexedCover) return indexedCover;
        using var cmd = Cmd(db, """
            SELECT DISTINCT c.artwork FROM series_episodes s JOIN channels c ON c.id=s.channel_id
            WHERE s.series_title=$p0 AND c.grp=$p1 AND c.artwork IS NOT NULL
            """, title.Title, title.Group);
        using var reader = cmd.ExecuteReader();
        if (!reader.Read()) return DecodeArtwork(basic);
        var address = DecodeArtwork(reader.GetValue(0));
        // O DPAPI pode cifrar duas vezes o mesmo endereço com resultados diferentes.
        // DISTINCT reduz decifrações repetidas, mas somente o endereço distingue capas.
        while (reader.Read())
            if (DecodeArtwork(reader.GetValue(0)) != address) return DecodeArtwork(basic);
        return address ?? DecodeArtwork(basic);
    }

    string? DecodeArtwork(object? value) => value is byte[] bytes
        ? ArtworkAddress.Accept(_secret.Unprotect(bytes), allowHttp: true) : null;
}
