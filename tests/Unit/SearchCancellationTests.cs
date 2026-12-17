using Infrastructure;
using Microsoft.Data.Sqlite;
using SQLitePCL;
using Xunit;

public sealed class SearchCancellationTests
{
    [Fact]
    public void Cancelar_entre_comandos_interrompe_antes_da_primeira_linha_sem_afetar_a_proxima_busca()
    {
        // Mesmo tamanho do catálogo sintético grande do benchmark. O agregado
        // não produz linha parcial onde o loop gerenciado pudesse notar o token.
        const int total = 277_420;
        using var db = new SqliteConnection("Data Source=:memory:;Pooling=False");
        db.Open();
        var visited = 0;
        db.CreateFunction<long, long>("visit", item => { ++visited; return item; });
        using var command = db.CreateCommand();
        command.CommandText = """
            WITH RECURSIVE catalog(id) AS (
                VALUES(1) UNION ALL SELECT id+1 FROM catalog WHERE id < $total
            )
            SELECT count(visit(id)) FROM catalog;
            """;
        command.Parameters.AddWithValue("$total", total);

        using (var previous = new CancellationTokenSource())
        using (SearchCancellation.Attach(db, previous.Token))
        {
            previous.Cancel(); // sqlite3_interrupt sozinho não afeta o próximo comando.
            var error = Assert.Throws<SqliteException>(() => command.ExecuteScalar());
            Assert.Equal(raw.SQLITE_INTERRUPT, error.SqliteErrorCode);
            Assert.InRange(visited, 0, 4096);

            // Uma troca de escopo abre outra conexão, sem herdar a interrupção.
            using var next = new SqliteConnection("Data Source=:memory:;Pooling=False");
            next.Open();
            using var fresh = next.CreateCommand();
            fresh.CommandText = "SELECT 42";
            Assert.Equal(42L, fresh.ExecuteScalar());
        }

        visited = 0;
        Assert.Equal((long)total, command.ExecuteScalar());
        Assert.Equal(total, visited);
    }
}
