using Core.Domain;
using Microsoft.Data.Sqlite;

namespace Infrastructure;

// Não incluir o endereço na representação textual de um objeto de fonte.
public sealed class SavedCatalogSource
{
    public string Location { get; }
    public DateTimeOffset UpdatedAt { get; }
    internal SavedCatalogSource(string location, DateTimeOffset updatedAt)
    { Location = location; UpdatedAt = updatedAt; }
}

public partial class ChannelStore
{
    static void MigrateCatalogSource(SqliteConnection db)
    {
        using var tx = db.BeginTransaction();
        using var cmd = Cmd(db, """
            CREATE TABLE IF NOT EXISTS catalog_source(
                id INTEGER PRIMARY KEY CHECK(id=1),
                secret BLOB NOT NULL,
                updated_at INTEGER NOT NULL
            );
            """);
        cmd.ExecuteNonQuery();
        if (Convert.ToInt64(Cmd(db, "PRAGMA user_version").ExecuteScalar()) < 9)
            Cmd(db, "PRAGMA user_version=9").ExecuteNonQuery();
        tx.Commit();
    }

    public DateTimeOffset? SavedSourceUpdatedAt()
    {
        using var db = Open();
        using var cmd = Cmd(db, "SELECT updated_at FROM catalog_source WHERE id=1");
        return cmd.ExecuteScalar() is long unix ? DateTimeOffset.FromUnixTimeSeconds(unix) : null;
    }

    public SavedCatalogSource? ReadSavedCatalogSource()
    {
        using var db = Open();
        using var cmd = Cmd(db, "SELECT secret,updated_at FROM catalog_source WHERE id=1");
        using var reader = cmd.ExecuteReader();
        if (!reader.Read()) return null;
        return new SavedCatalogSource(_secret.Unprotect((byte[])reader.GetValue(0)),
            DateTimeOffset.FromUnixTimeSeconds(reader.GetInt64(1)));
    }

    public void ForgetCatalogSource()
    {
        using var db = Open();
        using var tx = db.BeginTransaction();
        WriteCatalogSource(db, null);
        tx.Commit();
    }

    void WriteCatalogSource(SqliteConnection db, string? location)
    {
        using var clear = Cmd(db, "DELETE FROM catalog_source");
        clear.ExecuteNonQuery();
        if (location is null) return;
        if (location.Length > 8192 || string.IsNullOrWhiteSpace(location) ||
            !(M3uParser.IsAllowed(location) || (!location.Contains("://") && Path.IsPathFullyQualified(location))))
            throw new FormatException("A fonte não pode ser armazenada. Use um endereço HTTP(S) ou arquivo local completo.");
        using var insert = Cmd(db, "INSERT INTO catalog_source(id,secret,updated_at) VALUES(1,$p0,$p1)",
            _secret.Protect(location), DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        insert.ExecuteNonQuery();
    }
}
