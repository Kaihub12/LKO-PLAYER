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

    [Fact]
    public void Vod_congelado_expira_mesmo_sem_evento_de_buffering()
    {
        var w = new PlaybackWatchdog();
        w.Start(0);
        w.Playing(1);
        w.ObserveVodPosition(8000, 4000);
        w.ObserveVodPosition(8000, 48999);
        Assert.False(w.Expired(48999, false, false));
        Assert.False(w.Stable(48999));
        w.ObserveVodPosition(8000, 49000);
        Assert.True(w.Expired(49000, false, false));
        Assert.False(w.Expired(49000, false, true));
    }

    [Fact]
    public void Pausa_e_seek_manual_dao_nova_janela_ao_vod()
    {
        var w = new PlaybackWatchdog();
        w.Start(0);
        w.Playing(0);
        w.ObserveVodPosition(8000, 1);
        w.ObserveVodPosition(8000, 20000);
        w.Pause();
        Assert.False(w.Expired(80000, true, false));
        w.Playing(80001);
        w.ObserveVodPosition(8000, 80002);
        Assert.False(w.Expired(120000, false, false));
        w.SeekRequested();
        w.ObserveVodPosition(8000, 120010);
        Assert.False(w.Expired(140000, false, false));
        w.ObserveVodPosition(28000, 140001);
        Assert.False(w.Expired(180000, false, false));
    }

    [Fact]
    public void Sem_posicao_valida_nao_ha_timeout_de_relogio()
    {
        var w = new PlaybackWatchdog();
        w.Start(0);
        w.Playing(0);
        w.ObserveVodPosition(8000, 100);
        w.ObserveVodPosition(null, 43000);
        Assert.False(w.Expired(99000, false, false));
        w.ObserveVodPosition(8000, 100000);
        w.Buffering(true, 140000);
        Assert.False(w.Expired(145000, false, false));
        Assert.True(w.Expired(185000, false, false));
    }

}
