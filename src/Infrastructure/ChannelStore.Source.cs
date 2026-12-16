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
        if (Convert.ToInt64(Scalar(db, "PRAGMA user_version")) < 9)
            Exec(db, "PRAGMA user_version=9");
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

    // Executar dentro da transação de troca e antes de consumir o stream. Na API
    // nativa o mesmo ID pode representar conteúdos diferentes em duas contas.
    void ValidateSourceChange(SqliteConnection db, string? source)
    {
        if (source is null || !XtreamApiSource.IsLocation(source)) return;
        if (Scalar(db, "SELECT secret FROM catalog_source WHERE id=1") is not byte[] encrypted) return;
        var saved = _secret.Unprotect(encrypted);
        if (XtreamApiSource.IsLocation(saved) && !XtreamApiSource.SameAccount(saved, source))
            throw new FormatException("Servidor ou conta Xtream diferente. Para manter o histórico e os favoritos separados, cancele e escolha Nova lista.");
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
        Exec(db, "DELETE FROM series_artwork_index; DELETE FROM series_metadata_index; DELETE FROM series_artwork_match; DELETE FROM series_artwork_state");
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

public static partial class XtreamApiSource
{
    // O parser da própria API valida campos repetidos e credenciais antes da comparação.
    // Trocar a senha mantém a conta. Caminho e usuário podem distinguir maiúsculas.
    internal static bool SameAccount(string previous, string candidate)
    {
        static string User(Uri api)
        {
            var field = api.Query.TrimStart('?').Split('&')
                .Single(value => value.StartsWith("username=", StringComparison.Ordinal));
            return Uri.UnescapeDataString(field["username=".Length..]);
        }
        var before = new Access(previous).Endpoint;
        var after = new Access(candidate).Endpoint;
        return before.GetLeftPart(UriPartial.Path) == after.GetLeftPart(UriPartial.Path) &&
            User(before) == User(after);
    }
}
