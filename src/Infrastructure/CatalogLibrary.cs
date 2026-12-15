using Core.Domain;
using Microsoft.Data.Sqlite;

namespace Infrastructure;

public sealed partial class CatalogLibrary(string folder, ISecretProtector protector)
{
    // A primeira lista mantém o banco das instalações anteriores.
    string DatabasePath(int number)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(number);
        var file = number == 1 ? "catalogo.db" : $"catalogo-{number}.db";
        return Path.Combine(folder, file);
    }

    public ChannelStore Open(int number) => new(DatabasePath(number), protector);

    string LabelPath(int number) => Path.Combine(folder, $"lista-{number}.nome");

    public string Label(int number) => CustomName(number) is { } name ? $"{number} · {name}" : $"Lista {number}";

    public string? CustomName(int number)
    {
        var path = LabelPath(number);
        try
        {
            if (File.Exists(path)) return File.ReadAllText(path);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return null;
    }

    public void Rename(int number, string name)
    {
        name = name.Trim();
        if (name.Length is 0 or > 40 || name.Any(char.IsControl) || name.Contains("://"))
            throw new ArgumentException("Nome inválido.");
        File.WriteAllText(LabelPath(number), name);
    }

    public List<int> Numbers()
    {
        var result = new SortedSet<int>();
        if (File.Exists(DatabasePath(1))) result.Add(1);
        foreach (var path in Directory.EnumerateFiles(folder, "catalogo-*.db"))
        {
            var name = Path.GetFileNameWithoutExtension(path);
            if (int.TryParse(name.AsSpan("catalogo-".Length), out var n) && n > 1 && name == $"catalogo-{n}")
                result.Add(n);
        }
        return result.Count == 0 ? [1] : result.ToList();
    }

    static SqliteConnection ExistingDatabase(string path, SqliteOpenMode mode) =>
        new(new SqliteConnectionStringBuilder
        {
            DataSource = path, Mode = mode, Pooling = false, DefaultTimeout = 2
        }.ToString());

    // Retorna a próxima lista ativa sem renumerar as demais.
    public int Delete(int number)
    {
        var path = DatabasePath(number);
        if (!File.Exists(path)) throw new FileNotFoundException("Lista não encontrada.");
        int next = Numbers().FirstOrDefault(n => n != number);
        // Verificar a próxima lista sem criar tabelas ou modificar o catálogo.
        if (next != 0)
        {
            using var other = ExistingDatabase(DatabasePath(next), SqliteOpenMode.ReadOnly);
            other.Open();
            using var check = other.CreateCommand();
            check.CommandText = "SELECT grp FROM channels LIMIT 1";
            check.ExecuteScalar();
        }
        else next = 1;

        // O SQLite incorpora o WAL ao banco e remove os arquivos auxiliares.
        // Uma transação ativa impede a mudança de modo e preserva todos os dados.
        using (var db = ExistingDatabase(path, SqliteOpenMode.ReadWrite))
        {
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "PRAGMA journal_mode=DELETE";
            if (command.ExecuteScalar() as string != "delete")
                throw new IOException("Lista em uso.");
            // Também testa bloqueios quando o arquivo já estava no modo DELETE.
            command.CommandText = "BEGIN EXCLUSIVE; COMMIT;";
            command.ExecuteNonQuery();
        }

        var label = LabelPath(number);
        var name = File.Exists(label) ? File.ReadAllBytes(label) : null;
        if (name is not null) File.Delete(label);
        try { File.Delete(path); }
        catch
        {
            if (name is not null) File.WriteAllBytes(label, name);
            throw;
        }
        return next;
    }
}
