using System.Text;
using Core.Domain;
using Infrastructure;
using Xunit;

public class CoreTests
{
    sealed class Plain : ISecretProtector
    {
        public byte[] Protect(string t) => Encoding.UTF8.GetBytes(t);
        public string Unprotect(byte[] d) => Encoding.UTF8.GetString(d);
    }

    static List<Channel> Parse(string s) => M3uParser.Parse(new StringReader(s));

    [Fact]
    public void Le_atributos_e_ignora_esquemas_perigosos()
    {
        var list = Parse("#EXTM3U\n#EXTINF:-1 tvg-id=\"a\" group-title=\"Notícias, BR\",Canal A\nhttps://example.test/a\n#EXTINF:-1,B\nfile:///c:/x");
        var c = Assert.Single(list);
        Assert.Equal(("Canal A", "Notícias, BR"), (c.Name, c.Group));
    }

    [Theory]
    [InlineData("#EXTM3U\n#EXT-X-TARGETDURATION:6")]
    [InlineData("texto qualquer")]
    public void Rejeita_entrada_invalida(string s) => Assert.Throws<FormatException>(() => Parse(s));

    [Fact]
    public void Historico_ordena_do_mais_recente()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".db");
        var store = new ChannelStore(path, new Plain());
        store.Replace([new("a", "A", "", "https://example.test/a"), new("b", "B", "", "https://example.test/b")]);
        store.RecordPlayed("a"); Thread.Sleep(5); store.RecordPlayed("b");
        Assert.Equal(["B", "A"], store.Search("", "", false, 10, recents: true).Select(r => r.Name));
        File.Delete(path);
    }

    [Fact]
    public void Busca_sem_acento_preserva_favorito_e_catalogo()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".db");
        var store = new ChannelStore(path, new Plain());
        Channel[] data = [new("k", "Ação TV", "Filmes", "https://example.test/1")];
        store.Replace(data);
        store.ToggleFavorite("k");
        store.Replace(data);
        Assert.True(Assert.Single(store.Search("acao", "", true, 10)).Favorite);
        Assert.Throws<InvalidOperationException>(() => store.Replace(Broken()));
        Assert.Single(store.Search("", "", false, 10));
        File.Delete(path);

        static IEnumerable<Channel> Broken() { yield return new("x", "X", "", "https://example.test/x"); throw new InvalidOperationException(); }
    }
}
