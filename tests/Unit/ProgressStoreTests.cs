using Core.Domain;
using Infrastructure;
using Microsoft.Data.Sqlite;
using Xunit;

public sealed class ProgressStoreTests : IDisposable
{
    sealed class Protector : ISecretProtector
    {
        public byte[] Protect(string text) => [1];
        public string Unprotect(byte[] data) => throw new InvalidOperationException();
    }

    readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory();
    CatalogLibrary Library => new(_folder.FullName, new Protector());
    static readonly Channel First = new("a", "Primeiro", "Filmes", "");
    static readonly Channel Second = new("b", "Segundo", "Filmes", "");
    static readonly PlaybackProgress Mark = new(32_000, 120_000);

    public void Dispose() => _folder.Delete(true);

    [Fact]
    public void Atualiza_posicao_mesmo_se_a_linha_da_busca_estiver_desatualizada()
    {
        var store = Library.Open(1);
        store.Replace([First, Second]);
        store.RecordPlayed("a");
        store.SaveProgress("a", Mark);
        var old = Assert.Single(store.Search("", "", false, 10, recents: true));
        var updated = new PlaybackProgress(70_000, 120_000);
        store.SaveProgress("a", updated);
        Assert.Equal(Mark, old.Progress);
        Assert.Equal(updated, store.LoadProgress(old.Key));

        var reopened = Library.Open(1);
        Assert.Equal(updated, reopened.Summary().LastPlayed?.Progress);
        Assert.Equal(updated, Assert.Single(reopened.Search("primeiro", "", false, 10)).Progress);
        reopened.SaveProgress("a", null);
        Assert.Null(reopened.LoadProgress("a"));
        Assert.Equal(old with { Progress = null }, reopened.Summary().LastPlayed);
    }

    [Fact]
    public void Limpa_posicoes_apenas_da_lista_ativa_e_conta_so_o_historico()
    {
        var first = Library.Open(1);
        var second = Library.Open(2);
        first.Replace([First, Second]);
        second.Replace([First]);
        first.RecordPlayed("a");
        first.ToggleFavorite("a");
        first.SaveProgress("a", Mark);
        first.SaveProgress("b", Mark);
        Assert.Null(second.LoadProgress("a"));
        second.SaveProgress("a", Mark);

        Assert.Equal(1, first.ClearHistory());
        Assert.Null(first.LoadProgress("a"));
        Assert.Null(first.LoadProgress("b"));
        Assert.Single(first.Search("", "", true, 10));
        Assert.Equal(Mark, second.LoadProgress("a"));
        Assert.Equal(0, second.ClearHistory());
        Assert.Null(second.LoadProgress("a"));
    }

    [Fact]
    public void Preserva_por_chave_ao_reordenar_e_descarta_itens_ausentes_ou_ambiguos()
    {
        var store = Library.Open(1);
        store.Replace([First, Second]);
        store.SaveProgress("a", Mark);
        store.Replace([Second, First]);
        Assert.Equal(Mark, store.Search("", "", false, 10)[1].Progress);
        store.Replace([First, First]);
        Assert.Null(store.LoadProgress("a"));
        store.SaveProgress("a", Mark);
        Assert.Null(store.LoadProgress("a"));
        Assert.All(store.Search("", "", false, 10), row => Assert.Null(row.Progress));

        store.Replace([First]);
        store.SaveProgress("a", Mark);
        store.Replace([Second]);
        store.SaveProgress("a", Mark);
        store.Replace([First]);
        Assert.Null(store.LoadProgress("a"));
    }

    [Fact]
    public void Falha_na_reimportacao_mantem_a_posicao_anterior()
    {
        var store = Library.Open(1);
        store.Replace([First]);
        store.SaveProgress("a", Mark);
        Assert.Throws<InvalidOperationException>(() => store.Replace(Broken()));
        Assert.Equal(Mark, Assert.Single(store.Search("", "", false, 10)).Progress);

        static IEnumerable<Channel> Broken()
        {
            yield return Second;
            throw new InvalidOperationException();
        }
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(-1, 10)]
    [InlineData(10, 10)]
    [InlineData(11, 10)]
    [InlineData(1, 0)]
    public void Rejeita_posicoes_invalidas_sem_alterar_a_anterior(long position, long duration)
    {
        var store = Library.Open(1);
        store.Replace([First]);
        store.SaveProgress("a", Mark);
        Assert.Throws<ArgumentOutOfRangeException>(() => store.SaveProgress("a", new(position, duration)));
        Assert.Equal(Mark, store.LoadProgress("a"));
    }

    [Fact]
    public void Atualiza_banco_da_versao_1_sem_perder_busca_favoritos_ou_historico()
    {
        var cs = new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(_folder.FullName, "catalogo.db"), Pooling = false
        };
        using (var db = new SqliteConnection(cs.ToString()))
        {
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = """
                CREATE TABLE channels(id INTEGER PRIMARY KEY, key TEXT, name TEXT, grp TEXT, url BLOB);
                CREATE TABLE favorites(key TEXT PRIMARY KEY);
                CREATE TABLE history(key TEXT PRIMARY KEY, played_at INTEGER);
                CREATE VIRTUAL TABLE search USING fts5(name, grp, tokenize='unicode61 remove_diacritics 2');
                INSERT INTO channels VALUES(1,'a','Primeiro','Filmes',X'01');
                INSERT INTO search(rowid,name,grp) VALUES(1,'Primeiro','Filmes');
                INSERT INTO favorites VALUES('a');
                INSERT INTO history VALUES('a',1);
                PRAGMA user_version=1;
                """;
            cmd.ExecuteNonQuery();
        }

        var store = Library.Open(1);
        var old = Assert.Single(store.Search("primeiro", "", true, 10, recents: true));
        Assert.Null(old.Progress);
        store.SaveProgress("a", Mark);
        Assert.Equal(old with { Progress = Mark }, Library.Open(1).Summary().LastPlayed);
    }
}
