using Core.Domain;
using Xunit;
public sealed class PlaybackWatchdogTests
{
    [Fact] public void Abertura_tem_prazo()
    {
        var w=new PlaybackWatchdog(); w.Start(1000);
        Assert.False(w.Expired(30999,false,false));
        Assert.True(w.Expired(31000,false,false));
        w.Playing(31001); Assert.False(w.Expired(100000,false,false));
    }
    [Fact] public void Buffering_continuo_tem_prazo()
    {
        var w=new PlaybackWatchdog(); w.Start(0); w.Playing(0);
        w.Buffering(true,100); w.Buffering(true,40000);
        Assert.True(w.Expired(45100,false,false));
        w.Buffering(false,45101); Assert.False(w.Expired(90000,false,false));
    }
    [Fact] public void Pausa_reconexao_e_reset_nao_disparam()
    {
        var w=new PlaybackWatchdog(); w.Start(0);
        Assert.False(w.Expired(100000,true,false));
        Assert.False(w.Expired(100000,false,true));
        w.Reset(); Assert.False(w.Expired(100000,false,false));
    }

    [Fact] public void Buffer_longo_nao_renova_as_tentativas()
    {
        var w = new PlaybackWatchdog();
        w.Start(0);
        w.Buffering(false, 1);
        Assert.False(w.Stable(60000));
        w.Playing(60001);
        w.Buffering(true, 60002);
        w.Playing(60003);
        Assert.True(w.Expired(105002, false, false));
        Assert.False(w.Stable(105002));
        w.Buffering(false, 110000);
        Assert.False(w.Stable(139999));
        Assert.True(w.Stable(140000));
        w.Reset();
        Assert.False(w.Stable(200000));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Buffer_ativo_ao_retomar_tem_novo_prazo(bool antesDaPausa)
    {
        var w = new PlaybackWatchdog();
        w.Start(0);
        w.Playing(0);
        if (antesDaPausa) w.Buffering(true,100);
        w.Pause();
        if (!antesDaPausa) w.Buffering(true,200);
        Assert.False(w.Expired(100000,true,false));
        w.Playing(100001);
        Assert.False(w.Stable(140000));
        Assert.False(w.Expired(145000,false,false));
        Assert.True(w.Expired(145001,false,false));
    }

    [Fact]
    public void Buffer_resolvido_na_pausa_reinicia_contagem_estavel_ao_retomar()
    {
        var w = new PlaybackWatchdog();
        w.Start(0);
        w.Playing(0);
        w.Pause();
        w.Buffering(true,100);
        w.Buffering(false,101);
        Assert.False(w.Stable(90000));
        w.Playing(90000);
        Assert.False(w.Stable(119999));
        Assert.True(w.Stable(120000));
        Assert.False(w.Expired(140000,false,false));
    }

}
