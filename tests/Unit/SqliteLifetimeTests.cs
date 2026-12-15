using Core.Domain;
using Infrastructure;
using System.Text;
using Xunit;

public sealed class SqliteLifetimeTests
{
    sealed class Protector : ISecretProtector
    {
        public byte[] Protect(string value) => Encoding.UTF8.GetBytes(value);
        public string Unprotect(byte[] value) => Encoding.UTF8.GetString(value);
    }

    [Fact]
    public void Abertura_consultas_e_fechamento_liberam_arquivos()
    {
        var folder=Directory.CreateTempSubdirectory();
        try
        {
            for (int i=1;i<=10;i++)
            {
                var path=Path.Combine(folder.FullName,$"catalogo-{i}.db");
                var store=new ChannelStore(path,new Protector());
                store.Replace([new("a","Filme A","Filmes","https://example.test/movie/a")]);
                store.ToggleFavorite("a");
                store.RecordPlayed("a");
                Assert.Single(store.Search("","",true,10,recents:true));
                Assert.Single(store.Groups());
                Assert.Equal(1,store.Summary().Channels);
                Assert.Equal("https://example.test/movie/a",store.Url(1));
                // No Windows, um handle SQLite ainda aberto impede esta operação.
                File.Delete(path);
                Assert.False(File.Exists(path));
            }
        }
        finally { folder.Delete(true); }
    }
}
