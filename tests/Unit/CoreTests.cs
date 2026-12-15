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

    [Fact]
    public void Listas_isolam_canais_favoritos_e_historico_e_preservam_banco_original()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var original = new ChannelStore(Path.Combine(folder.FullName, "catalogo.db"), new Plain());
            original.Replace([new("a", "A", "", "https://example.test/a")]);
            original.ToggleFavorite("a");
            original.RecordPlayed("a");
            var library = new CatalogLibrary(folder.FullName, new Plain());
            var second = library.Open(2);
            second.Replace([new("a", "B", "", "https://example.test/b")]);
            Assert.False(Assert.Single(second.Search("", "", false, 10)).Favorite);
            Assert.Empty(second.Search("", "", false, 10, recents: true));
            var reopened = new CatalogLibrary(folder.FullName, new Plain());
            Assert.Equal(new[] { 1, 2 }, reopened.Numbers());
            Assert.Equal("A", Assert.Single(reopened.Open(1).Search("", "", true, 10, recents: true)).Name);
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void Limpa_apenas_historico_da_lista_ativa()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var library = new CatalogLibrary(folder.FullName, new Plain());
            var first = library.Open(1);
            var second = library.Open(2);
            first.Replace([new("a", "A", "", "https://example.test/a")]);
            first.ToggleFavorite("a");
            first.RecordPlayed("a");
            second.RecordPlayed("a");
            Assert.Equal(1, first.ClearHistory());
            Assert.Empty(first.Search("", "", false, 10, recents: true));
            Assert.Single(first.Search("", "", true, 10));
            Assert.Equal(0, first.ClearHistory());
            Assert.Equal(1, second.ClearHistory());
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void Resumo_do_inicio_vazio_e_acompanha_favoritos_e_historico()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var store = new CatalogLibrary(folder.FullName, new Plain()).Open(1);
            Assert.Equal(new LibrarySummary(0, 0, 0, 0, null), store.Summary());
            store.Replace([new("a", "A", "TV", "https://example.test/a"),
                           new("b", "B", "TV", "https://example.test/b"),
                           new("c", "C", "", "https://example.test/c")]);
            store.ToggleFavorite("b");
            store.RecordPlayed("a");
            store.RecordPlayed("b");
            Assert.Equal(new LibrarySummary(3, 1, 1, 2, new(2, "b", "B", "TV", true)), store.Summary());
            store.ClearHistory();
            Assert.Equal(new LibrarySummary(3, 1, 1, 0, null), store.Summary());
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void Resumo_ignora_canais_removidos_e_usa_os_dados_da_nova_importacao()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var store = new CatalogLibrary(folder.FullName, new Plain()).Open(1);
            store.Replace([new("a", "A", "TV", "https://example.test/a"),
                           new("b", "B", "TV", "https://example.test/b")]);
            store.RecordPlayed("b");
            store.RecordPlayed("a");
            store.ToggleFavorite("a");
            store.Replace([new("b", "B", "TV", "https://example.test/b")]);

            var last = Assert.Single(store.Search("", "", false, 1, recents: true));
            Assert.Equal(new LibrarySummary(1, 1, 0, 1, last), store.Summary());
            Assert.Equal(new ChannelRow(1, "b", "B", "TV", false), last);
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void Diagnostico_conta_categorias_distintas_nao_vazias()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var store = new CatalogLibrary(folder.FullName, new Plain()).Open(1);
            Assert.Equal((0L, 0L, true), store.Diagnose());
            store.Replace([new("a", "A", "TV", "https://example.test/a"),
                           new("b", "B", "TV", "https://example.test/b"),
                           new("c", "C", "", "https://example.test/c")]);
            Assert.Equal((3L, 1L, true), store.Diagnose());
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void Nome_local_persiste_sem_alterar_outras_listas()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var library = new CatalogLibrary(dir.FullName, new Plain());
            library.Rename(2, " Esportes ");
            Assert.Throws<ArgumentException>(() => library.Rename(2, "https://example.test"));
            Assert.Equal("2 · Esportes", new CatalogLibrary(dir.FullName, new Plain()).Label(2));
            Assert.Equal("Lista 1", library.Label(1));
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void Ordena_em_portugues_antes_de_limitar_resultados()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var store = new CatalogLibrary(dir.FullName, new Plain()).Open(1);
            store.Replace([new("z", "Z", "", "https://example.test/z"), new("a", "Água", "", "https://example.test/a")]);
            Assert.Equal("Z", Assert.Single(store.Search("", "", false, 1)).Name);
            Assert.Equal("Água", Assert.Single(store.Search("", "", false, 1, alphabetical: true)).Name);
        }
        finally { dir.Delete(true); }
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
