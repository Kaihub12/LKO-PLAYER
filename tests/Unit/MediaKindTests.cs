using Core.Domain;
using Infrastructure;
using Xunit;
using Microsoft.Data.Sqlite;

public sealed class MediaKindTests : IDisposable
{
    sealed class Protector : ISecretProtector
    {
        public byte[] Protect(string text) => [1];
        public string Unprotect(byte[] data) => throw new InvalidOperationException("Não descriptografar para classificar.");
    }
    readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory();
    CatalogLibrary Library => new(_folder.FullName, new Protector());
    public void Dispose() => _folder.Delete(true);

    [Theory]
    [InlineData("Séries | Drama", "https://example.test/a", MediaKind.Series)]
    [InlineData("Filmes - Ação", "https://example.test/a", MediaKind.Movie)]
    [InlineData("TV HD", "https://example.test/a", MediaKind.Live)]
    [InlineData("Filmes e séries", "https://example.test/a", MediaKind.Unknown)]
    [InlineData("TV", "https://example.test/series/a", MediaKind.Series)]
    [InlineData("", "https://example.test/a?kind=movie", MediaKind.Unknown)]
    [InlineData("", "https://example.test/a.mp4", MediaKind.Unknown)]
    public void Classifica_somente_indicios_explicitos(string group, string url, MediaKind kind)
        => Assert.Equal(kind, MediaClassifier.Classify(group, url));

    [Fact]
    public void Parser_preserva_chave_e_prioriza_tipo_declarado()
    {
        var rows = M3uParser.Parse(new StringReader("""
            #EXTM3U
            #EXTINF:-1 tvg-id="a" tvg-type="movie" group-title="TV",Nome
            https://example.test/live/a
            #EXTINF:-1 group-title="Séries",Outro
            https://example.test/a
            """));
        Assert.Equal("a|Nome|TV", rows[0].Key);
        Assert.Equal(MediaKind.Movie, rows[0].Kind);
        Assert.Equal(MediaKind.Series, rows[1].Kind);
    }

    [Fact]
    public void Filtros_combinam_tipo_busca_categoria_favoritos_e_recentes()
    {
        var store = Library.Open(1);
        store.Replace([new("a","Item A","TV",""), new("b","Item B","Filmes",""),
            new("c","Item C","Séries",""), new("d","Item D","Outros","")]);
        store.ToggleFavorite("b");
        store.RecordPlayed("b");
        var reopened = Library.Open(1);
        Assert.Equal("b", Assert.Single(reopened.Search("Item", "Filmes", true, 10, recents:true, kind:MediaKind.Movie)).Key);
        Assert.Empty(reopened.Search("", "", true, 10, kind:MediaKind.Series));
        Assert.Equal("d", Assert.Single(reopened.Search("", "", false, 10, kind:MediaKind.Unknown)).Key);
        Assert.Equal(4, reopened.Search("", "", false, 10).Count);
        Assert.Equal(MediaKind.Movie, reopened.Summary().LastPlayed?.Kind);
    }

    [Fact]
    public void Migra_catalogo_antigo_sem_descriptografar_nem_perder_historico()
    {
        using (var db = new SqliteConnection(new SqliteConnectionStringBuilder
            { DataSource = Path.Combine(_folder.FullName,"catalogo.db"), Pooling=false }.ToString()))
        {
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = """
                CREATE TABLE channels(id INTEGER PRIMARY KEY,key TEXT,name TEXT,grp TEXT,url BLOB,tvg_id TEXT NOT NULL DEFAULT '');
                CREATE TABLE favorites(key TEXT PRIMARY KEY);
                CREATE TABLE history(key TEXT PRIMARY KEY,played_at INTEGER);
                CREATE VIRTUAL TABLE search USING fts5(name,grp);
                INSERT INTO channels VALUES(1,'a','Nome','Filmes',X'01','');
                INSERT INTO favorites VALUES('a');
                INSERT INTO history VALUES('a',1);
                INSERT INTO search(rowid,name,grp) VALUES(1,'Nome','Filmes');
                PRAGMA user_version=4;
                """;
            command.ExecuteNonQuery();
        }
        var store = Library.Open(1);
        Assert.Equal(MediaKind.Movie, Assert.Single(store.Search("Nome","",true,10,recents:true)).Kind);
        Assert.Equal("a",store.Summary().LastPlayed?.Key);
    }
}
