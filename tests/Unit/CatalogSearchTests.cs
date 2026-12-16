using Core.Domain;
using Infrastructure;
using Xunit;

public sealed class CatalogSearchTests : IDisposable
{
    sealed class Protector : ISecretProtector
    {
        public byte[] Protect(string value) => [1];
        public string Unprotect(byte[] value) => throw new InvalidOperationException();
    }

    readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory();
    readonly ChannelStore _store;

    public CatalogSearchTests()
    {
        _store = new ChannelStore(Path.Combine(_directory.FullName, "search.db"), new Protector());
        _store.Replace([
            new("a", "Estação Norte 2021", "Filmes", "https://example.invalid/movie/a"),
            new("b", "Estação Sul 2022", "Filmes", "https://example.invalid/movie/b"),
            new("c", "Estação Norte 2021", "TV", "https://example.invalid/live/c"),
            new("d", "Estágio", "Filmes", "https://example.invalid/movie/d")
        ]);
    }

    public void Dispose() => _directory.Delete(true);

    [Theory]
    [InlineData("estacoa")]
    [InlineData("estacaoo")]
    [InlineData("estaco")]
    [InlineData("estaçaoo")]
    [InlineData("estacau")]
    public void Corrige_uma_letra_sem_perder_filtro_ordem_e_pagina(string query)
    {
        Assert.Equal("b", Assert.Single(_store.Search(query, "Filmes", false, 1, kind: MediaKind.Movie, offset: 1)).Key);
        Assert.Equal("c", Assert.Single(_store.Search(query + " nor", "", false, 1, kind: MediaKind.Live)).Key);
        Assert.Empty(_store.Search(query + " 2020", "", false, 10));
        _store.ToggleFavorite("a");
        _store.RecordPlayed("a");
        Assert.Equal("a", Assert.Single(_store.Search(query + " Norte", "Filmes", true, 10, recents: true, alphabetical: true)).Key);
    }

    [Fact]
    public void Prefixo_exato_nao_mistura_grafias_e_indice_e_atualizado_na_reimportacao()
    {
        _store.Replace([
            new("a", "Solar", "TV", "https://example.invalid/live/a"),
            new("b", "Sonar", "TV", "https://example.invalid/live/b")
        ]);
        Assert.Equal("a", Assert.Single(_store.Search("sola", "", false, 1)).Key);
        Assert.Empty(_store.Search("solar", "", false, 1, offset: 1));
        Assert.Empty(_store.Search("estacoa", "", false, 10));
        Assert.Equal(new[] { "a", "b" }, _store.Search("sodar", "", false, 10).Select(x => x.Key));
    }

    [Fact]
    public void Consulta_cancelada_nao_prejudica_proxima_busca_e_nao_interpreta_operadores()
    {
        var canceled = new CancellationToken(canceled: true);
        Assert.Throws<OperationCanceledException>(() => _store.Search("norte", "", false, 10, token: canceled));
        Assert.Empty(_store.Search("Norte \" OR \"Sul", "", false, 10));
        Assert.Empty(_store.Search(new string('x', 4096), "", false, 10));
        Assert.Equal(new[] { "a", "c" }, _store.Search("Esta\tNorte", "", false, 10).Select(x => x.Key));
    }
}
