using Core.Domain;
using Infrastructure;
using Xunit;

public sealed class LibrarySearchTests : IDisposable
{
    sealed class Protector : ISecretProtector
    {
        public byte[] Protect(string value) => [1];
        public string Unprotect(byte[] value) => throw new InvalidOperationException();
    }

    readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory();
    readonly ChannelStore _store;

    public LibrarySearchTests() =>
        _store = new ChannelStore(Path.Combine(_directory.FullName, "pending.db"), new Protector());

    public void Dispose() => _directory.Delete(true);

    static async IAsyncEnumerable<Channel> Catalog()
    {
        await Task.Yield();
        yield return new("live", "Estação", "TV", "https://example.invalid/live/1", Kind: MediaKind.Live);
        yield return new("xtream|series-index|1", "Estação", "A", "", Kind: MediaKind.Series);
        yield return new("xtream|series-index|2", "Estação", "B", "", Kind: MediaKind.Series);
        yield return new("xtream|series-index|3", "Estação", "C", "", Kind: MediaKind.Series);
        yield return new("xtream|series-index|4", "Estação", "C", "", Kind: MediaKind.Series);
        for (int i = 5; i <= 24; i++)
            yield return new($"xtream|series-index|{i}", $"Título {i}", "A", "", Kind: MediaKind.Series);
    }

    Task Import() => _store.ReplaceAsync(Catalog(),
        rememberedSource: XtreamApiSource.CreateLocation("https://example.invalid", "fixture", "fixture"));

    [Fact]
    public async Task Diferencia_canais_e_series_preserva_categoria_e_nao_mistura_homonimos()
    {
        await Import();
        var (rows, pending) = _store.SearchLibrary("estacao", "", false, 20);
        Assert.Equal("live", Assert.Single(rows).Key);
        Assert.Equal(new[] { "A", "B" }, pending.Select(s => s.Group));
        var title = Assert.Single(_store.SearchLibrary("Estação", "B", false, 20).Pending);
        Assert.True(_store.SetSeriesFavorite(title, true));
        var favorites = _store.SearchLibrary("Estação", "", true, 20, alphabetical: true);
        Assert.Empty(favorites.Rows);
        Assert.Equal(title with { Favorite = true }, Assert.Single(favorites.Pending));
        Assert.Empty(_store.SearchLibrary("estacao", "A", true, 20).Pending);
        Assert.Empty(_store.SearchLibrary("estacao", "C", false, 20).Pending);
    }

    [Fact]
    public async Task Limita_sugestoes_e_respeita_cancelamento_e_remocao_da_fonte()
    {
        await Import();
        Assert.Empty(_store.SearchLibrary(" ", "", false, 20).Pending);
        Assert.Equal(12, _store.SearchLibrary("titulo", "", false, 20).Pending.Count);
        Assert.Throws<OperationCanceledException>(() =>
            _store.SearchLibrary("titulo", "", false, 20, token: new CancellationToken(true)));
        _store.ForgetCatalogSource();
        Assert.Empty(_store.SearchLibrary("titulo", "", false, 20).Pending);
    }

    [Fact]
    public async Task Busca_pendente_preserva_prioridade_exata_marcacoes_e_identidade_por_categoria()
    {
        static async IAsyncEnumerable<Channel> Fixture()
        {
            await Task.Yield();
            yield return new("xtream|series-index|1", "A Estação", "A", "", Kind: MediaKind.Series);
            yield return new("xtream|series-index|2", "Estação", "A", "", Kind: MediaKind.Series);
            yield return new("xtream|series-index|3", "Estação", "B", "", Kind: MediaKind.Series);
            yield return new("xtream|series-index|4", "Estação", "B", "", Kind: MediaKind.Series);
            yield return new("xtream|series-index|5", "Estação", "C", "", Kind: MediaKind.Series);
        }
        await _store.ReplaceAsync(Fixture(),
            rememberedSource: XtreamApiSource.CreateLocation("https://example.invalid", "fixture", "fixture"));
        Assert.True(_store.SetSeriesFavorite(new("A Estação", "A", 0, 0), true));
        Assert.True(_store.SetSeriesFavorite(new("Estação", "B", 0, 0), true));
        Assert.True(_store.SetSeriesFavorite(new("Estação", "C", 0, 0), true));

        var all = _store.SearchLibrary("estação", "", false, 20).Pending;
        Assert.Equal(new[] { ("Estação", "A", false), ("Estação", "C", true), ("A Estação", "A", true) },
            all.Select(s => (s.Title, s.Group, s.Favorite)));
        Assert.Equal(new[] { ("A Estação", "A"), ("Estação", "C") },
            _store.SearchLibrary("estação", "", true, 20, alphabetical: true).Pending.Select(s => (s.Title, s.Group)));
        Assert.Equal("A Estação", Assert.Single(_store.SearchLibrary("estação", "A", true, 20).Pending).Title);
        Assert.Empty(_store.SearchLibrary("estação", "B", true, 20).Pending);
        _store.ForgetCatalogSource();
        Assert.Empty(_store.SearchLibrary("estação", "", true, 20).Pending);
    }
}
