using Core.Domain;
using Infrastructure;
using Xunit;

public sealed class SeriesFavoriteTests : IDisposable
{
    sealed class Protector : ISecretProtector
    {
        public byte[] Protect(string text) => [1];
        public string Unprotect(byte[] bytes) => throw new InvalidOperationException("Favoritos não devem acessar URLs.");
    }
    readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory();
    CatalogLibrary Library => new(_folder.FullName, new Protector());
    public void Dispose() => _folder.Delete(true);

    [Fact]
    public void Favorita_titulo_sem_favoritar_episodios_ou_outras_categorias()
    {
        var store = Library.Open(1);
        store.Replace([new("a","A S01E01","Séries",""), new("b","A S01E02","Séries",""),
            new("c","A S01E01","Séries Dubladas",""), new("d","B S01E01","Séries","")]);
        var title = store.ReadSeries("A","Séries").Titles.Single();
        Assert.True(store.SetSeriesFavorite(title,true));
        Assert.True(store.SetSeriesFavorite(title,true));
        var reopened = Library.Open(1);
        var favorite = Assert.Single(reopened.ReadSeries("","",favorites:true).Titles);
        Assert.True(favorite.Favorite);
        Assert.Equal("Séries",favorite.Group);
        Assert.Equal(2,favorite.Episodes);
        Assert.Empty(reopened.Search("","",true,20));
        Assert.Empty(Library.Open(2).ReadSeries("","",favorites:true).Titles);
        Assert.True(reopened.SetSeriesFavorite(favorite,false));
        Assert.Empty(reopened.ReadSeries("","",favorites:true).Titles);
    }

    [Fact]
    public void Reimportacao_preserva_favorito_mas_nao_exibe_titulo_ausente()
    {
        var store = Library.Open(1);
        store.Replace([new("a","A S01E01","Séries","")]);
        var title = Assert.Single(store.ReadSeries("","").Titles);
        Assert.True(store.SetSeriesFavorite(title,true));
        store.Replace([new("b","B S01E01","Séries","")]);
        Assert.Empty(store.ReadSeries("","",favorites:true).Titles);
        Assert.False(store.SetSeriesFavorite(new("Inexistente","Séries",0,0),true));
        store.Replace([new("c","A S02E03","Séries","")]);
        Assert.True(Assert.Single(store.ReadSeries("","",favorites:true).Titles).Favorite);
    }

    [Fact]
    public void Favoritos_paginam_e_combinam_busca_e_categoria()
    {
        var store = Library.Open(1);
        store.Replace(Enumerable.Range(1,52).Select(i=>new Channel($"k{i}",$"Ação {i:D2} S01E01","Séries","")));
        var first = store.ReadSeries("acao","Séries");
        foreach (var title in first.Titles.Concat(store.ReadSeries("acao","Séries",50).Titles))
            Assert.True(store.SetSeriesFavorite(title,true));
        var page = store.ReadSeries("acao","Séries",favorites:true);
        Assert.Equal(50,page.Titles.Count);
        Assert.True(page.HasMore);
        Assert.Equal(2,store.ReadSeries("acao","Séries",50,true).Titles.Count);
        Assert.Empty(store.ReadSeries("outro","",favorites:true).Titles);
    }

    [Fact]
    public async Task Favoritos_hibridos_preservam_titulo_sem_episodios_e_isolam_grupos_homonimos()
    {
        static async IAsyncEnumerable<Channel> Catalog()
        {
            await Task.Yield();
            yield return new("xtream|series-index|1", "Ação", "Originais", "", Kind: MediaKind.Series);
            yield return new("xtream|series-index|2", "Ação", "Dubladas", "", Kind: MediaKind.Series);
            yield return new("xtream|series-index|3", "Ação", "Outras", "", Kind: MediaKind.Series);
            yield return new("a", "Ação S01E01", "Originais", "", Kind: MediaKind.Series);
            yield return new("b", "Ação S02E01", "Originais", "", Kind: MediaKind.Series);
            yield return new("c", "Ação S01E01", "Outras", "", Kind: MediaKind.Series);
        }

        var store = Library.Open(1);
        await store.ReplaceAsync(Catalog(), rememberedSource: XtreamApiSource.CreateLocation("https://example.invalid", "u", "p"));
        Assert.True(store.SetSeriesFavorite(new("Ação", "Originais", 2, 2), true));
        Assert.True(store.SetSeriesFavorite(new("Ação", "Dubladas", 0, 0), true));
        Assert.Equal(new[] {
            new SeriesTitle("Ação", "Dubladas", 0, 0, true),
            new SeriesTitle("Ação", "Originais", 2, 2, true)
        }, store.ReadSeries("acao", "", favorites: true).Titles);
        Assert.Empty(store.ReadSeries("", "Outras", favorites: true).Titles);
        Assert.Single(store.ReadSeries("acao", "Dubladas", favorites: true).Titles);
        store.ToggleFavorite("b");
        Assert.Equal("b", Assert.Single(store.Search("acao", "Originais", true, 12, kind: MediaKind.Series)).Key);
        Assert.Empty(store.Search("", "Outras", true, 12));
    }
}
