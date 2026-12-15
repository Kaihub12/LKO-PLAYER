using Core.Domain;
using Infrastructure;
using Xunit;

public sealed class NextEpisodeTests : IDisposable
{
    sealed class Protector : ISecretProtector
    {
        public byte[] Protect(string text) => [1];
        public string Unprotect(byte[] bytes) => throw new InvalidOperationException("Não ler URLs para consultar a sequência.");
    }
    readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory();
    CatalogLibrary Library => new(_folder.FullName, new Protector());
    public void Dispose() => _folder.Delete(true);

    static ChannelRow Row(ChannelStore store, string key) =>
        store.Search("", "", false, 100).Single(c => c.Key == key);

    [Fact]
    public void Proximo_em_ordem_numerica_e_entre_temporadas()
    {
        var store = Library.Open(1);
        store.Replace([new("a","A S02E01","Séries",""), new("b","A S01E10","Séries",""),
            new("c","A S01E02","Séries",""), new("d","A S01E03","Séries Dubladas",""),
            new("e","B S01E03","Séries",""), new("f","A S01E03","Filmes","")]);
        Assert.Equal("b",store.ReadNextEpisode(Row(store,"c"))?.Key);
        Assert.Equal("a",store.ReadNextEpisode(Row(store,"b"))?.Key);
        Assert.Null(store.ReadNextEpisode(Row(store,"a")));
        Assert.Null(store.ReadNextEpisode(Row(store,"f")));
        Assert.Null(Library.Open(2).ReadNextEpisode(Row(store,"c")));
    }

    [Fact]
    public void Proximo_ambiguo_nao_escolhe_versao_arbitraria()
    {
        var store = Library.Open(1);
        store.Replace([new("a","A S01E01","Séries",""),new("b","A S01E02 - 720p","Séries",""),
            new("c","A S01E02 - 1080p","Séries",""),new("d","A S01E03","Séries","")]);
        Assert.Null(store.ReadNextEpisode(Row(store,"a")));
        Assert.Equal("d",store.ReadNextEpisode(Row(store,"b"))?.Key);
    }

    [Fact]
    public void Reimportacao_nao_usa_id_antigo_e_progresso_e_preservado()
    {
        var store = Library.Open(1);
        store.Replace([new("a","A S01E01","Séries",""),new("b","A S01E02","Séries","")]);
        var stale = Row(store,"a");
        store.ToggleFavorite("b");
        store.SaveProgress("b",new(12000,60000));
        var next = Assert.IsType<ChannelRow>(store.ReadNextEpisode(stale));
        Assert.True(next.Favorite);
        Assert.Equal(new PlaybackProgress(12000,60000),next.Progress);
        store.Replace([new("b","A S01E02","Séries",""),new("a","A S01E01","Séries","")]);
        Assert.Null(store.ReadNextEpisode(stale));
        Assert.Equal("b",store.ReadNextEpisode(Row(store,"a"))?.Key);
    }

    [Fact]
    public void Episodio_sem_numeracao_nao_tem_sucessor_inventado()
    {
        var store = Library.Open(1);
        store.Replace([new("a","Sem número","Séries",""),new("b","A S01E01","Séries","")]);
        Assert.Null(store.ReadNextEpisode(Row(store,"a")));
    }
}
