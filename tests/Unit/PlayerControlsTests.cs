using Core.Domain;
using Infrastructure;
using Xunit;

public sealed class PlayerControlsTests
{
    [Theory]
    [InlineData(0,10000,0)]
    [InlineData(0.5,10000,5000)]
    [InlineData(1,10000,9999)]
    [InlineData(-1,10000,0)]
    [InlineData(2,10000,9999)]
    public void Salto_respeita_duracao(double fraction,long duration,long expected)
        => Assert.Equal(expected,PlaybackSeek.Target(fraction,duration));
    [Theory]
    [InlineData(15000, 10000, 18000, 17999)]
    [InlineData(5000, -10000, 18000, 0)]
    [InlineData(long.MaxValue - 5000, 10000, long.MaxValue, long.MaxValue - 1)]
    public void Salto_relativo_protege_limites(long position, int offset, long duration, long expected)
        => Assert.Equal(expected, PlaybackSeek.Relative(position, offset, duration));

    [Fact] public void Salto_invalido_nao_e_aplicado()
    {
        Assert.Null(PlaybackSeek.Target(double.NaN,100));
        Assert.Null(PlaybackSeek.Target(0.5,0));
    }
    [Fact] public void Proximo_episodio_e_opcional_e_persistente()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            Assert.False(PerformanceSettings.Load(folder.FullName).AutoNextEpisode);
            PerformanceSettings.Save(folder.FullName,new(false,AutoNextEpisode:true));
            Assert.True(PerformanceSettings.Load(folder.FullName).AutoNextEpisode);
        }
        finally { folder.Delete(true); }
    }
}
