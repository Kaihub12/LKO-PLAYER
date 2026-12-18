using System.Text;
using Core.Domain;
using Infrastructure;
using Xunit;

public sealed class SeriesGalleryPageTests : IDisposable
{
    sealed class Protector : ISecretProtector
    {
        public byte[] Protect(string text) => Encoding.UTF8.GetBytes(text);
        public string Unprotect(byte[] data) => throw new InvalidOperationException("A galeria não precisa da URL de reprodução.");
    }
    readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory();
    ChannelStore Store => new CatalogLibrary(_folder.FullName, new Protector()).Open(1);
    public void Dispose() => _folder.Delete(true);

    [Fact]
    public void Apenas_avulsos_exibe_paginas_sem_inventar_temporadas_e_respeita_ordem()
    {
        var store = Store;
        store.Replace(Enumerable.Range(1, 53).Reverse().Select(i => new Channel($"a{i}", $"Avulso {i:000}", "Séries", "", Kind: MediaKind.Series))
            .Append(new Channel("movie", "Outro conteúdo", "Filmes", "", Kind: MediaKind.Movie)));
        var a = store.ReadSeriesGallery("", "", alphabetical: true);
        var b = store.ReadSeriesGallery("", "", 50, alphabetical: true);
        Assert.Empty(a.Grouped.Titles);
        Assert.True(a.HasMore);
        Assert.False(b.HasMore);
        Assert.Equal(Enumerable.Range(1, 53).Select(i => $"a{i}"), a.LooseEpisodes.Concat(b.LooseEpisodes).Select(c => c.Key));
        Assert.All(a.LooseEpisodes, c => Assert.Equal(MediaKind.Series, c.Kind));
        Assert.Equal("a53", store.ReadSeriesGallery("", "").LooseEpisodes[0].Key);
    }

    [Fact]
    public void Lista_mista_busca_categoria_pagina_e_favoritos_nao_expoem_episodios_fora_do_escopo()
    {
        var store = Store;
        store.Replace([new("a", "Sem numeração", "Séries A", "", Kind: MediaKind.Series),
            new("b", "Exemplo S01E01", "Séries B", "", Kind: MediaKind.Series)]);
        Assert.Single(store.ReadSeriesGallery("", "").Grouped.Titles);
        Assert.Empty(store.ReadSeriesGallery("", "").LooseEpisodes);
        Assert.Equal("a", Assert.Single(store.ReadSeriesGallery("", "Séries A").LooseEpisodes).Key);
        Assert.Empty(store.ReadSeriesGallery("Não encontrado", "Séries A").LooseEpisodes);
        Assert.Empty(store.ReadSeriesGallery("", "Séries A", favorites: true).LooseEpisodes);
        Assert.Empty(store.ReadSeriesGallery("", "", 1).LooseEpisodes);
        using var ct = new CancellationTokenSource();
        ct.Cancel();
        Assert.Throws<OperationCanceledException>(() => store.ReadSeriesGallery("", "", token: ct.Token));
    }
}
