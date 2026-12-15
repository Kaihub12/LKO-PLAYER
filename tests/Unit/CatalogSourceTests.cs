using Core.Domain;
using Infrastructure;
using Xunit;

public sealed class CatalogSourceTests : IDisposable
{
    sealed class Protector : ISecretProtector
    {
        public byte[] Protect(string text) => System.Text.Encoding.UTF8.GetBytes(text).Select(b => (byte)(b ^ 91)).ToArray();
        public string Unprotect(byte[] bytes) => System.Text.Encoding.UTF8.GetString(bytes.Select(b => (byte)(b ^ 91)).ToArray());
    }
    readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory();
    CatalogLibrary Library => new(_folder.FullName, new Protector());
    public void Dispose() => _folder.Delete(true);

    async IAsyncEnumerable<Channel> Items(string key)
    {
        yield return new(key, "Item", "TV", "https://example.test/stream");
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Fonte_opcional_persiste_por_lista_e_pode_ser_esquecida()
    {
        var store = Library.Open(1);
        const string source = "https://example.test/list.m3u";
        await store.ReplaceAsync(Items("a"), rememberedSource: source);
        store.ToggleFavorite("a");
        var reopened = Library.Open(1);
        Assert.Equal(source, reopened.ReadSavedCatalogSource()?.Location);
        Assert.NotNull(reopened.SavedSourceUpdatedAt());
        Assert.Null(Library.Open(2).ReadSavedCatalogSource());
        reopened.ForgetCatalogSource();
        Assert.Null(reopened.ReadSavedCatalogSource());
        Assert.Single(reopened.Search("", "", true, 10));
    }

    [Fact]
    public async Task Falha_tardia_preserva_catalogo_e_fonte_anterior()
    {
        var store = Library.Open(1);
        const string source = "https://example.test/old.m3u";
        await store.ReplaceAsync(Items("a"), rememberedSource: source);
        async IAsyncEnumerable<Channel> Broken()
        {
            yield return new("b","Novo","TV","https://example.test/stream");
            await Task.Yield();
            throw new FormatException("Falha sintética.");
        }
        await Assert.ThrowsAsync<FormatException>(() => store.ReplaceAsync(Broken(),
            rememberedSource: "https://example.test/new.m3u"));
        Assert.Equal(source, store.ReadSavedCatalogSource()?.Location);
        Assert.Equal("a", Assert.Single(store.Search("", "", false, 10)).Key);
        await Assert.ThrowsAsync<FormatException>(() => store.ReplaceAsync(Items("b"), rememberedSource: "ftp://example.test/list"));
        Assert.Equal("a", Assert.Single(store.Search("", "", false, 10)).Key);
        Assert.Equal(source, store.ReadSavedCatalogSource()?.Location);
    }

    [Fact]
    public async Task Nova_importacao_sem_consentimento_remove_fonte_lembrada()
    {
        var store = Library.Open(1);
        await store.ReplaceAsync(Items("a"), rememberedSource: "https://example.test/list.m3u");
        await store.ReplaceAsync(Items("b"));
        Assert.Null(store.ReadSavedCatalogSource());
        Assert.Equal("b", Assert.Single(store.Search("", "", false, 10)).Key);
    }

    [Fact]
    public async Task Atualizar_fonte_preserva_favorito_e_progresso_por_chave()
    {
        var store = Library.Open(1);
        var path = Path.Combine(_folder.FullName, "lista.m3u");
        await store.ReplaceAsync(Items("a"), rememberedSource: path);
        store.ToggleFavorite("a");
        store.SaveProgress("a", new(10000,60000));
        var saved = Assert.IsType<SavedCatalogSource>(store.ReadSavedCatalogSource());
        await store.ReplaceAsync(Items("a"), rememberedSource: saved.Location);
        var item = Assert.Single(store.Search("", "", true, 10));
        Assert.Equal(new PlaybackProgress(10000,60000), item.Progress);
        Assert.Equal(path, store.ReadSavedCatalogSource()?.Location);
    }
}
