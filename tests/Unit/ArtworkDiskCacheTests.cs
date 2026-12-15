using Core.Domain;
using Infrastructure;
using Xunit;

public sealed class ArtworkDiskCacheTests : IDisposable
{
    readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory();
    static string Key(char c) => new(c, 64);
    public void Dispose() => _folder.Delete(true);

    [Fact]
    public void Persiste_entre_instancias_e_limpa_somente_cache()
    {
        var cache = new ArtworkDiskCache(_folder.FullName, 100);
        cache.Put(Key('A'), [1, 2, 3]);
        File.WriteAllText(Path.Combine(_folder.FullName, "catalogo.db"), "preservar");
        var reopened = new ArtworkDiskCache(_folder.FullName, 100);
        Assert.Equal(new byte[] { 1, 2, 3 }, reopened.Read(Key('A')));
        Assert.Equal(3L, reopened.Used);
        reopened.Clear();
        Assert.Equal(0L, reopened.Used);
        Assert.Null(reopened.Read(Key('A')));
        Assert.True(File.Exists(Path.Combine(_folder.FullName, "catalogo.db")));
    }

    [Fact]
    public void Descarte_LRU_e_reducao_de_cota()
    {
        var cache = new ArtworkDiskCache(_folder.FullName, 8);
        cache.Put(Key('A'), [1, 2, 3, 4]);
        cache.Put(Key('B'), [5, 6, 7, 8]);
        File.SetLastWriteTimeUtc(Path.Combine(_folder.FullName, Key('B') + ".thumb"), DateTime.UtcNow.AddDays(-1));
        cache = new ArtworkDiskCache(_folder.FullName, 8);
        Assert.NotNull(cache.Read(Key('A')));
        cache.Put(Key('C'), [9, 10, 11, 12]);
        Assert.Null(cache.Read(Key('B')));
        Assert.Equal(8L, cache.Used);
        cache.Resize(4);
        Assert.Equal(4L, cache.Used);
    }

    [Fact]
    public void Rejeita_chaves_arbitrarias_e_itens_acima_do_limite()
    {
        var cache = new ArtworkDiskCache(_folder.FullName, 10);
        Assert.Throws<ArgumentException>(() => cache.Put("../fora", [1]));
        Assert.Null(cache.Read("../fora"));
        cache.Put(Key('A'), new byte[11]);
        cache.Put(Key('B'), new byte[ArtworkDiskCache.MaxEntryBytes+1]);
        Assert.Equal(0L, cache.Used);
    }

    [Fact]
    public void Atualizar_entrada_recalcula_espaco_e_reabrir_aplica_cota()
    {
        var cache = new ArtworkDiskCache(_folder.FullName, 10);
        cache.Put(Key('A'), [1, 2, 3]);
        cache.Put(Key('A'), [4, 5]);
        Assert.Equal(2L, cache.Used);
        Assert.Equal(new byte[] {4, 5}, cache.Read(Key('A')));
        Assert.Equal(0L, new ArtworkDiskCache(_folder.FullName, 1).Used);
        Assert.Equal(300_000_000L, new PerformanceMode(false).ArtworkDiskBytes);
        Assert.Equal(60_000_000L, new PerformanceMode(true).ArtworkDiskBytes);
    }
}
