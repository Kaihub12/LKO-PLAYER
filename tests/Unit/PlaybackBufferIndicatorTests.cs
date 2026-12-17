using Core.Domain;
using Xunit;

public sealed class PlaybackBufferIndicatorTests
{
    [Fact]
    public void Buffer_que_chega_antes_da_abertura_reaparece_sem_piscar_ao_reconectar()
    {
        var indicator = new PlaybackBufferIndicator();
        indicator.StateChanged(PlaybackState.Reconnecting);
        indicator.BufferingChanged(true);
        Assert.Equal(PlaybackState.Reconnecting, indicator.VisibleState);

        indicator.StateChanged(PlaybackState.Opening);
        Assert.Equal(PlaybackState.Buffering, indicator.VisibleState);
        indicator.StateChanged(PlaybackState.Playing);
        Assert.Equal(PlaybackState.Buffering, indicator.VisibleState);
        Assert.Equal(PlaybackState.Playing, indicator.TransportState);
        Assert.False(indicator.DelayPending);

        indicator.BufferingChanged(false);
        Assert.Equal(PlaybackState.Playing, indicator.VisibleState);
    }

    [Fact]
    public void Buffer_breve_no_meio_do_video_nao_pisca()
    {
        var indicator = new PlaybackBufferIndicator();
        indicator.StateChanged(PlaybackState.Playing);
        indicator.BufferingChanged(true);
        Assert.True(indicator.DelayPending);
        Assert.Equal(PlaybackState.Playing, indicator.VisibleState);
        indicator.BufferingChanged(false);
        indicator.DelayElapsed();
        Assert.Equal(PlaybackState.Playing, indicator.VisibleState);
        Assert.False(indicator.DelayPending);
    }

    [Fact]
    public void Pausa_prevalece_e_atraso_so_recomeca_se_buffer_seguir_ativo()
    {
        var indicator = new PlaybackBufferIndicator();
        indicator.StateChanged(PlaybackState.Playing);
        indicator.BufferingChanged(true);
        indicator.StateChanged(PlaybackState.Paused);
        indicator.DelayElapsed();
        Assert.Equal(PlaybackState.Paused, indicator.VisibleState);
        Assert.False(indicator.DelayPending);
        indicator.StateChanged(PlaybackState.Playing);
        Assert.True(indicator.DelayPending);
        indicator.DelayElapsed();
        Assert.Equal(PlaybackState.Buffering, indicator.VisibleState);
        Assert.False(indicator.DelayPending);
    }

    [Theory]
    [InlineData(PlaybackState.Reconnecting)]
    [InlineData(PlaybackState.Ended)]
    [InlineData(PlaybackState.Idle)]
    [InlineData(PlaybackState.Error)]
    public void Transicao_terminal_invalida_buffer_do_item_anterior(PlaybackState state)
    {
        var indicator = new PlaybackBufferIndicator();
        indicator.StateChanged(PlaybackState.Playing);
        indicator.BufferingChanged(true);
        indicator.DelayElapsed();
        indicator.StateChanged(state);
        Assert.Equal(state, indicator.VisibleState);
        indicator.StateChanged(PlaybackState.Opening);
        Assert.Equal(PlaybackState.Opening, indicator.VisibleState);
    }

    [Fact]
    public void Trocar_item_limpa_rotulo_sem_reescrever_estado_de_transporte()
    {
        var indicator = new PlaybackBufferIndicator();
        indicator.StateChanged(PlaybackState.Paused);
        indicator.BufferingChanged(true);
        indicator.ResetBuffering();
        Assert.Equal(PlaybackState.Paused, indicator.TransportState);
        indicator.StateChanged(PlaybackState.Opening);
        Assert.Equal(PlaybackState.Opening, indicator.VisibleState);
    }
}
