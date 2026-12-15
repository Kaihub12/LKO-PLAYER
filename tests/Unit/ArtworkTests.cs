using System.Text;
using Core.Domain;
using Infrastructure;
using Microsoft.Data.Sqlite;
using Xunit;

public sealed class ArtworkTests
{
    sealed class Protector : ISecretProtector
    {
        public byte[] Protect(string text) => Encoding.UTF8.GetBytes(text).Select(x => (byte)(x ^ 91)).ToArray();
        public string Unprotect(byte[] bytes) => Encoding.UTF8.GetString(bytes.Select(x => (byte)(x ^ 91)).ToArray());
    }

    [Theory]
    [InlineData("https://example.test/poster.jpg", true)]
    [InlineData("http://example.test/poster.jpg", false)]
    [InlineData("file:///C:/image.jpg", false)]
    [InlineData("https://a:b@example.test/poster.jpg", false)]
    [InlineData("https://localhost/image.jpg", false)]
    [InlineData("https://example.test/image.jpg#fragment", false)]
    public void Aceita_apenas_endereco_adequado(string address, bool expected)
        => Assert.Equal(expected, ArtworkAddress.Accept(address) is not null);

    [Fact]
    public void Parser_e_banco_preservam_capa_protegida_e_nao_herdam_atributo()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var rows = M3uParser.Parse(new StringReader("""
                #EXTM3U
                #EXTINF:-1 group-title="Filmes" tvg-logo="https://example.test/cover.jpg?test=1",A
                https://example.test/movie/a
                #EXTINF:-1 group-title="Séries" tvg-logo="https://example.test/series.jpg",B S01E01
                https://example.test/series/b
                #EXTINF:-1 group-title="Filmes",C
                https://example.test/movie/c
                """));
            Assert.Empty(rows[2].Artwork);
            var library = new CatalogLibrary(folder.FullName, new Protector());
            var store = library.Open(1);
            store.Replace(rows);
            store = library.Open(1);
            var movies = store.Search("", "", false, 50, kind: MediaKind.Movie);
            Assert.Equal(rows[0].Artwork, store.ArtworkFor(movies[0]));
            Assert.Null(store.ArtworkFor(movies[1]));
            Assert.Equal(rows[1].Artwork, store.ArtworkFor(Assert.Single(store.ReadSeries("", "").Titles)));
            Assert.Equal(movies[1].Key, Assert.Single(store.Search("", "", false, 1, kind: MediaKind.Movie, offset:1)).Key);
            Assert.Empty(library.Open(2).Search("", "", false, 50));
            using var db = new SqliteConnection(new SqliteConnectionStringBuilder
                { DataSource = Path.Combine(folder.FullName,"catalogo.db"), Pooling=false }.ToString());
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = "SELECT artwork FROM channels WHERE id=1";
            Assert.NotEqual(rows[0].Artwork, Encoding.UTF8.GetString((byte[])cmd.ExecuteScalar()!));
        }
        finally { folder.Delete(true); }
    }
}
