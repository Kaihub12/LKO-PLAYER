using Core.Domain;
using Microsoft.Data.Sqlite;
namespace Infrastructure;

public record ChannelRow(long Id, string Key, string Name, string Group, bool Favorite)
{
    public string Label => (Favorite ? "★ " : "") + Name;
}

public record LibrarySummary(long Channels, long Groups, long Favorites, long Recent, ChannelRow? LastPlayed);

public class ChannelStore
{
    // Dois canais podem ser abertos no mesmo milissegundo. O último registro vence.
    const string RecentOrder = " ORDER BY h.played_at DESC, h.rowid DESC, c.id";
    readonly string _cs;
    readonly ISecretProtector _secret;

    public ChannelStore(string path, ISecretProtector secret)
    {
        // Só a inicialização pode criar o banco. Uma consulta atrasada não recria uma lista excluída.
        var builder = new SqliteConnectionStringBuilder { DataSource = path, Pooling = false };
        using var db = new SqliteConnection(builder.ToString());
        db.Open();
        builder.Mode = SqliteOpenMode.ReadWrite;
        _cs = builder.ToString();
        _secret = secret;
        Cmd(db, """
            PRAGMA journal_mode=WAL;
            CREATE TABLE IF NOT EXISTS channels(id INTEGER PRIMARY KEY, key TEXT, name TEXT, grp TEXT, url BLOB);
            CREATE TABLE IF NOT EXISTS favorites(key TEXT PRIMARY KEY);
            CREATE TABLE IF NOT EXISTS history(key TEXT PRIMARY KEY, played_at INTEGER);
            CREATE VIRTUAL TABLE IF NOT EXISTS search USING fts5(name, grp, tokenize='unicode61 remove_diacritics 2');
            PRAGMA user_version=1;
            """).ExecuteNonQuery();
    }

    SqliteConnection Open() { var c = new SqliteConnection(_cs); c.Open(); return c; }

    static SqliteCommand Cmd(SqliteConnection db, string sql, params object[] args)
    {
        var c = db.CreateCommand(); c.CommandText = sql;
        for (var i = 0; i < args.Length; i++) c.Parameters.AddWithValue($"$p{i}", args[i]);
        return c;
    }

    // Troca o catálogo numa única transação: se falhar, o anterior permanece.
    public void Replace(IEnumerable<Channel> channels)
    {
        using var db = Open();
        using var tx = db.BeginTransaction();
        Cmd(db, "DELETE FROM channels; DELETE FROM search").ExecuteNonQuery();
        long id = 0;
        foreach (var ch in channels)
        {
            id++;
            Cmd(db, "INSERT INTO channels VALUES($p0,$p1,$p2,$p3,$p4); INSERT INTO search(rowid,name,grp) VALUES($p0,$p2,$p3)",
                id, ch.Key, ch.Name, ch.Group, _secret.Protect(ch.Url)).ExecuteNonQuery();
        }
        tx.Commit();
    }

    public List<ChannelRow> Search(string text, string group, bool favorites, int limit, bool recents = false, bool alphabetical = false)
    {
        var match = string.Join(" ", text.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(w => $"\"{w.Replace("\"", "\"\"")}\"*"));
        var sql = "SELECT c.id,c.key,c.name,c.grp,f.key IS NOT NULL FROM channels c LEFT JOIN favorites f ON f.key=c.key" + (recents ? " JOIN history h ON h.key=c.key" : "") + " WHERE 1=1";
        if (match.Length > 0) sql += " AND c.id IN (SELECT rowid FROM search WHERE search MATCH $p0)";
        if (group.Length > 0) sql += " AND c.grp=$p1";
        if (favorites) sql += " AND f.key IS NOT NULL";
        using var db = Open();
        db.CreateCollation("PTBR", (a, b) => string.Compare(a, b, true, System.Globalization.CultureInfo.GetCultureInfo("pt-BR")));
        var order = alphabetical ? " ORDER BY c.name COLLATE PTBR, c.id" :
            recents ? RecentOrder : " ORDER BY c.id";
        using var r = Cmd(db, sql + order + " LIMIT $p2", match, group, limit).ExecuteReader();
        var rows = new List<ChannelRow>();
        while (r.Read()) rows.Add(new(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetBoolean(4)));
        return rows;
    }

    // Uma única consulta mantém os totais e o último canal na mesma versão do catálogo.
    public LibrarySummary Summary()
    {
        using var db = Open();
        using var cmd = Cmd(db, $"""
            WITH totals AS (
                SELECT COUNT(*), COUNT(DISTINCT NULLIF(c.grp, '')), COUNT(f.key), COUNT(h.key)
                FROM channels c
                LEFT JOIN favorites f ON f.key = c.key
                LEFT JOIN history h ON h.key = c.key
            ), latest AS (
                SELECT c.id, c.key, c.name, c.grp, f.key IS NOT NULL
                FROM channels c
                JOIN history h ON h.key = c.key
                LEFT JOIN favorites f ON f.key = c.key
                {RecentOrder} LIMIT 1
            )
            SELECT * FROM totals LEFT JOIN latest ON 1
            """);
        using var r = cmd.ExecuteReader();
        r.Read();
        ChannelRow? latest = r.IsDBNull(4) ? null :
            new(r.GetInt64(4), r.GetString(5), r.GetString(6), r.GetString(7), r.GetBoolean(8));
        return new(r.GetInt64(0), r.GetInt64(1), r.GetInt64(2), r.GetInt64(3), latest);
    }

    public List<string> Groups()
    {
        using var db = Open();
        using var r = Cmd(db, "SELECT DISTINCT grp FROM channels WHERE grp<>'' ORDER BY grp").ExecuteReader();
        var list = new List<string>();
        while (r.Read()) list.Add(r.GetString(0));
        return list;
    }

    public string Url(long id)
    {
        using var db = Open();
        return _secret.Unprotect((byte[])Cmd(db, "SELECT url FROM channels WHERE id=$p0", id).ExecuteScalar()!);
    }

    public (long Channels, long Groups, bool Healthy) Diagnose()
    {
        using var db = Open();
        using var check = Cmd(db, "PRAGMA quick_check(1)");
        var healthy = check.ExecuteScalar() as string == "ok";
        using var counts = Cmd(db, "SELECT COUNT(*), COUNT(DISTINCT NULLIF(grp, '')) FROM channels");
        using var reader = counts.ExecuteReader();
        reader.Read();
        return (reader.GetInt64(0), reader.GetInt64(1), healthy);
    }

    public int ClearHistory()
    {
        using var db = Open();
        return Cmd(db, "DELETE FROM history").ExecuteNonQuery();
    }

    public void RecordPlayed(string key)
    {
        using var db = Open();
        Cmd(db, "INSERT OR REPLACE INTO history VALUES($p0,$p1)", key, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()).ExecuteNonQuery();
    }

    public void ToggleFavorite(string key)
    {
        using var db = Open();
        if (Cmd(db, "DELETE FROM favorites WHERE key=$p0", key).ExecuteNonQuery() == 0)
            Cmd(db, "INSERT INTO favorites VALUES($p0)", key).ExecuteNonQuery();
    }
}
