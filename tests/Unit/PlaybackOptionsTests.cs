using Core.Domain;
using Infrastructure;
using Xunit;

public sealed class PlaybackOptionsTests
{
    [Theory]
    [InlineData(500,500)]
    [InlineData(1500,1500)]
    [InlineData(3000,3000)]
    [InlineData(-1,1500)]
    [InlineData(60001,1500)]
    public void Buffer_aceita_apenas_perfis_previstos(int input, int expected)
        => Assert.Equal(expected,new PlaybackOptions(input).Normalized().NetworkBufferMs);

    [Fact]
    public void Fallback_somente_na_primeira_falha_de_abertura_em_auto()
    {
        var options = new PlaybackOptions();
        Assert.True(options.CanTrySoftware(false,false,0));
        Assert.False(options.CanTrySoftware(false,true,0));
        Assert.False(options.CanTrySoftware(true,false,0));
        Assert.False(options.CanTrySoftware(false,false,1));
        Assert.False(new PlaybackOptions(1500,true).CanTrySoftware(false,false,0));
    }

    [Fact]
    public void Preferencias_antigas_e_novas_sao_compativeis()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(folder.FullName,"performance.json");
            File.WriteAllText(path,"{\"Economy\":true}");
            var old = PerformanceSettings.Load(folder.FullName);
            Assert.True(old.Economy);
            Assert.Equal(new PlaybackOptions(),old.Playback);
            PerformanceSettings.Save(folder.FullName,new PerformanceMode(true,3000,true));
            Assert.Equal(new PerformanceMode(true,3000,true),PerformanceSettings.Load(folder.FullName));
            File.WriteAllText(path,"{\"Economy\":false,\"NetworkBufferMs\":999999,\"SoftwareDecoding\":true}");
            Assert.Equal(new PlaybackOptions(1500,true),PerformanceSettings.Load(folder.FullName).Playback);
        }
        finally { folder.Delete(true); }
    }
}
