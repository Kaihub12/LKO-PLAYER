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

    [Fact]
    public void Ordem_alfabetica_pagina_antes_de_carregar_metadados_sem_perder_empates()
    {
        _store.Replace([
            new("z", "Estação Sul", "Filmes", "https://example.invalid/movie/z", Kind: MediaKind.Movie),
            new("a", "Estação Norte", "Filmes", "https://example.invalid/movie/a", Kind: MediaKind.Movie),
            new("b", "Estação Norte", "Filmes", "https://example.invalid/movie/b", Kind: MediaKind.Movie),
            new("tv", "Estação A", "Filmes", "https://example.invalid/live/1", Kind: MediaKind.Live)]);
        _store.ToggleFavorite("b");
        _store.SaveProgress("b", new PlaybackProgress(10_000, 60_000));
        var item = Assert.Single(_store.Search("estacao", "Filmes", false, 1, alphabetical: true, kind: MediaKind.Movie, offset: 1));
        Assert.Equal("b", item.Key);
        Assert.True(item.Favorite);
        Assert.Equal(new PlaybackProgress(10_000, 60_000), item.Progress);
        Assert.Equal(new[]{"a", "b", "z"}, _store.Search("", "Filmes", false, 3, alphabetical: true, kind: MediaKind.Movie).Select(x => x.Key));
    }


    [Fact]
    public void Prefixo_em_favoritos_e_historico_preserva_duplicatas_filtros_e_ordens()
    {
        _store.Replace([
            new("a", "Estação Z", "Filmes", "https://example.invalid/movie/a", Kind: MediaKind.Movie),
            new("dup", "Estação B", "Filmes", "https://example.invalid/movie/b", Kind: MediaKind.Movie),
            new("dup", "Estação A", "Filmes", "https://example.invalid/movie/c", Kind: MediaKind.Movie),
            new("tv", "Estação TV", "TV", "https://example.invalid/live/d", Kind: MediaKind.Live),
            new("fora", "Outro nome", "Filmes", "https://example.invalid/movie/e", Kind: MediaKind.Movie)
        ]);
        foreach (var key in new[] { "dup", "fora", "tv", "removido" }) _store.ToggleFavorite(key);
        foreach (var key in new[] { "dup", "a", "fora", "removido" }) _store.RecordPlayed(key);

        Assert.Equal(new[] { "Estação B", "Estação A", "Estação TV" },
            _store.Search("est", "", true, 12).Select(r => r.Name));
        Assert.Equal(new[] { "Estação Z", "Estação B", "Estação A" },
            _store.Search("est", "", false, 12, recents: true).Select(r => r.Name));
        var second = Assert.Single(_store.Search("est", "Filmes", true, 1,
            recents: true, alphabetical: true, kind: MediaKind.Movie, offset: 1));
        Assert.Equal("Estação B", second.Name);
        Assert.True(second.Favorite);
        Assert.Empty(_store.Search("est", "TV", true, 12, recents: true));
    }

    [Fact]
    public void Indice_novo_no_historico_preserva_empates_paginacao_e_itens_removidos()
    {
        var path = Path.Combine(_directory.FullName, "search.db");
        _store.RecordPlayed("a");
        _store.RecordPlayed("b");
        _store.RecordPlayed("removido");
        _store.RecordPlayed("c");
        _store.ToggleFavorite("a");
        var progress = new PlaybackProgress(10_000, 60_000);
        _store.SaveProgress("a", progress);
        // Simula banco anterior sem índice temporal e reproduções no mesmo instante.
        using (var db = new Microsoft.Data.Sqlite.SqliteConnection(
            new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString()))
        {
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = "DROP INDEX IF EXISTS history_played_at; UPDATE history SET played_at=1";
            cmd.ExecuteNonQuery();
        }

        var reopened = new ChannelStore(path, new Protector());
        Assert.Equal("c", Assert.Single(reopened.Search("", "", false, 1, recents: true)).Key);
        var page = reopened.Search("", "Filmes", false, 2, recents: true, kind: MediaKind.Movie);
        Assert.Equal(new[] { "b", "a" }, page.Select(row => row.Key));
        var second = Assert.Single(reopened.Search("", "Filmes", false, 1,
            recents: true, kind: MediaKind.Movie, offset: 1));
        Assert.Equal(page[1], second);
        Assert.True(second.Favorite);
        Assert.Equal(progress, second.Progress);
    }
}
