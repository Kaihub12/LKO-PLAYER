using Core.Domain;
using Infrastructure;
using Xunit;

public sealed class PerformanceTests
{
    [Fact]
    public void Restauracao_nao_transfere_consentimento_de_rede()
    {
        var backup = new PerformanceMode(true, AutomaticArtwork:true, AllowHttpArtwork:true, CheckForUpdates:true);
        var local = new PerformanceMode(false);
        Assert.Equal(new PerformanceMode(true), backup.WithLocalConsent(local));
        Assert.Equal(backup with { Economy = false }, local.WithLocalConsent(backup));
    }

    [Fact]
    public void Modo_economico_reduz_limites_e_desliga_animacao()
    {
        var normal = new PerformanceMode(false);
        var eco = new PerformanceMode(true);
        Assert.True(normal.Animate);
        Assert.False(eco.Animate);
        Assert.Equal(1, eco.ArtworkConcurrency);
        Assert.True(eco.ArtworkMaxDimension < normal.ArtworkMaxDimension);
        Assert.True(eco.ArtworkCacheBytes < normal.ArtworkCacheBytes);
    }

    [Fact]
    public void Cache_respeita_cota_e_descarta_menos_recente()
    {
        var cache = new BoundedLruCache<string>(10);
        cache.Put("a", "A", 4);
        cache.Put("b", "B", 4);
        Assert.True(cache.TryGet("a", out var a));
        Assert.Equal("A", a);
        cache.Put("c", "C", 4);
        Assert.False(cache.TryGet("b", out _));
        Assert.Equal(8, cache.Used);
        cache.Resize(4);
        Assert.False(cache.TryGet("a", out _));
        Assert.True(cache.TryGet("c", out _));
        cache.Clear();
        Assert.Equal(0, cache.Used);
        Assert.Equal(0, cache.Count);
    }

    [Fact]
    public void Cache_rejeita_item_excessivo_e_recalcula_substituicao()
    {
        var cache = new BoundedLruCache<string>(10);
        cache.Put("a", "A", 8);
        cache.Put("a", "B", 3);
        Assert.Equal(3, cache.Used);
        cache.Put("large", "L", 11);
        Assert.Equal(1, cache.Count);
        Assert.False(cache.TryGet("large", out _));
        cache.Resize(0);
        Assert.Equal(0, cache.Count);
    }

    [Fact]
    public void Preferencia_persiste_e_arquivo_invalido_volta_ao_padrao()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            Assert.False(PerformanceSettings.Load(folder.FullName).Economy);
            PerformanceSettings.Save(folder.FullName, new(true));
            Assert.True(PerformanceSettings.Load(folder.FullName).Economy);
            PerformanceSettings.Save(folder.FullName, new(false));
            Assert.False(PerformanceSettings.Load(folder.FullName).Economy);
            Assert.Single(folder.GetFiles());
            File.WriteAllText(Path.Combine(folder.FullName, "performance.json"), "{");
            Assert.False(PerformanceSettings.Load(folder.FullName).Economy);
        }
        finally { folder.Delete(true); }
    }
}
