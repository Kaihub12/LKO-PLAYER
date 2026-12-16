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
}
