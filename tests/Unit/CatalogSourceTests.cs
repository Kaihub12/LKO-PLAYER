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

    [Theory]
    [InlineData("https://other.test/api", "Alice", true)]
    [InlineData("https://example.test/api", "alice", false)]
    [InlineData("https://example.test:8080/api", "Alice", false)]
    [InlineData("https://example.test/API", "Alice", true)]
    [InlineData("http://example.test/api", "Alice", true)]
    public async Task Conta_xtream_diferente_exige_nova_lista_antes_de_consultar_fonte(
        string server, string user, bool remember)
    {
        const string key = "xtream|vod|7";
        var store = Library.Open(1);
        var original = XtreamApiSource.CreateLocation("https://example.test/api", "Alice", "pwd1");
        var candidate = XtreamApiSource.CreateLocation(server, user, "pwd2", allowHttp:true);
        await store.ReplaceAsync(Items(key),rememberedSource:original);
        store.ToggleFavorite(key);
        store.RecordPlayed(key);
        store.SaveProgress(key,new(10000,60000));
        var before = store.Summary();
        var started = false;
        async IAsyncEnumerable<Channel> Other()
        {
            started = true;
            await Task.Yield();
            yield return new(key, "Outro item", "Filmes", "https://example.test/other");
        }

        var error = await Assert.ThrowsAsync<FormatException>(() => remember
            ? store.ReplaceAsync(Other(),rememberedSource:candidate)
            : store.ReplaceAsync(Other(),importSource:candidate));
        Assert.False(started);
        Assert.Contains("Nova lista",error.Message);
        Assert.DoesNotContain("://",error.Message);
        Assert.DoesNotContain(user,error.Message);
        Assert.DoesNotContain("pwd",error.Message);
        Assert.Equal(new[]{1},Library.Numbers());
        Assert.Equal(before,Library.Open(1).Summary());
        Assert.Equal(original,store.ReadSavedCatalogSource()?.Location);

        var separate = Library.Open(2);
        await separate.ReplaceAsync(Other(),rememberedSource:remember ? candidate : null,importSource:candidate);
        Assert.Equal("Outro item", Assert.Single(separate.Search("","",false,5)).Name);
        Assert.Empty(separate.Search("","",true,5));
        Assert.Null(separate.LoadProgress(key));
        Assert.Null(separate.Summary().LastPlayed);
    }

    [Fact]
    public async Task Mesma_conta_xtream_aceita_senha_nova_ordem_e_codificacao_dos_parametros()
    {
        var store = Library.Open(1);
        var original = XtreamApiSource.CreateLocation("https://EXAMPLE.test:443/api/", "A + ç", "pwd1");
        const string updated = "https://example.test/api/player_api.php?password=pwd2&username=%41%20%2B%20%C3%A7";
        await store.ReplaceAsync(Items("xtream|vod|7"),rememberedSource:original);
        store.ToggleFavorite("xtream|vod|7");
        await store.ReplaceAsync(Items("xtream|vod|7"),rememberedSource:updated,importSource:updated);
        Assert.Single(store.Search("","",true,5));
        Assert.Equal(updated,store.ReadSavedCatalogSource()?.Location);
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
