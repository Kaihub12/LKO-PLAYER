using Core.Domain;
using Xunit;

public class VideoSessionTests
{
    [Theory]
    [InlineData("/filme.MP4?format=ts", true)]
    [InlineData("/series/123", true)]
    [InlineData("/movie/video.m3u8", true)]
    [InlineData("/vod/abc", true)]
    [InlineData("/live/programa.mp4", false)]
    [InlineData("/tv/canal.m3u8?next=/movie/um.mp4", false)]
    [InlineData("/canal.ts", false)]
    [InlineData("/canal", false)]
    public void Classificacao_considera_somente_o_caminho(string path, bool expected) =>
        Assert.Equal(expected, VodPolicy.IsVideo(new Uri("https://example.test" + path)));

    [Theory]
    [InlineData(MediaKind.Movie, "/catalogo/123", true)]
    [InlineData(MediaKind.Series, "/catalogo/456", true)]
    [InlineData(MediaKind.Movie, "/live/123", true)]
    [InlineData(MediaKind.Series, "/stream/456.m3u8", true)]
    [InlineData(MediaKind.Live, "/movie/123.mp4", false)]
    [InlineData(MediaKind.Unknown, "/catalogo/123.mp4", true)]
    [InlineData(MediaKind.Unknown, "/live/123.mp4", false)]
    [InlineData(MediaKind.Unknown, "/catalogo/456?next=/series/123", false)]
    public void Tipo_da_biblioteca_tem_prioridade_sobre_o_caminho(MediaKind kind, string path, bool expected) =>
        Assert.Equal(expected, VodPolicy.IsVideo(new Uri("https://example.test" + path), kind));

    [Fact]
    public void Tipo_da_biblioteca_nao_habilita_fontes_fora_de_http_e_https()
    {
        Assert.False(VodPolicy.IsVideo(new Uri("arquivo.mp4", UriKind.Relative), MediaKind.Movie));
        Assert.False(VodPolicy.IsVideo(new Uri("file:///serie.mp4"), MediaKind.Series));
    }

    [Fact]
    public void Aguarda_metadados_e_aplica_retomada_uma_vez_ate_reconectar()
    {
        var saved = new PlaybackProgress(32000, 90000);
        var session = new VideoSession(saved);
        Assert.Null(session.Observe(0, -1, true));
        Assert.Null(session.Observe(0, 90000, false));
        Assert.Equal(32000, session.Observe(0, 90000, true));
        Assert.Null(session.Observe(50, 90000, true));
        Assert.Equal(saved, session.Checkpoint);
        Assert.Null(session.Observe(32200, 90000, true));
        Assert.Null(session.Observe(38000, 90000, true));
        session.Reconnect();
        Assert.Equal(38000, session.Observe(0, 90000, true));
    }

    [Fact]
    public void Mudanca_de_duracao_invalida_a_retomada()
    {
        var session = new VideoSession(new(60000, 120000));
        Assert.Null(session.Observe(0, 180000, true));
        Assert.Null(session.Checkpoint);
        session.Observe(8000, 180000, true);
        Assert.Equal(new PlaybackProgress(8000, 180000), session.Checkpoint);
    }

    [Fact]
    public void Reinicio_manual_tem_prioridade_e_aguarda_o_player()
    {
        var saved = new PlaybackProgress(42000, 90000);
        var session = new VideoSession(saved);
        session.SeekRequested(0);
        Assert.Null(session.Observe(42100, 90000, true));
        Assert.Equal(saved, session.Checkpoint);
        Assert.Null(session.Observe(350, 90000, true));
        Assert.Null(session.Checkpoint);
    }

    [Fact]
    public void Salto_curto_nao_confirma_quadro_anterior_nem_apaga_progresso()
    {
        var saved = new PlaybackProgress(42000, 90000);
        var session = new VideoSession(saved);
        session.SeekRequested(2700, previousPosition: 5300);
        Assert.Null(session.Observe(5300, 90000, true));
        Assert.Null(session.Observe(5480, 90000, true));
        Assert.Equal(saved, session.Checkpoint);
        Assert.Null(session.Observe(2900, 90000, true));
        Assert.Null(session.Checkpoint);
    }

    [Fact]
    public void Salto_na_posicao_atual_nao_bloqueia_amostragem()
    {
        var session = new VideoSession(new PlaybackProgress(12000, 90000));
        session.SeekRequested(17000, previousPosition: 17000);
        Assert.Null(session.Observe(17000, 90000, true));
        Assert.Equal(new PlaybackProgress(17000, 90000), session.Checkpoint);
    }

    [Fact]
    public void Saltos_rapidos_somam_enquanto_o_relogio_nao_atualiza()
    {
        var session = new VideoSession(null);
        const long duration = 90000, before = 20000;
        long Request(int offset)
        {
            var target = PlaybackSeek.Relative(before, offset, duration, session.PendingSeekTarget);
            session.SeekRequested(target, before);
            return target;
        }

        Assert.Equal(30000, Request(10000));
        Assert.Equal(40000, Request(10000));
        Assert.Equal(30000, Request(-10000));
        Assert.Null(session.Observe(30050, duration, true));
        Assert.Null(session.PendingSeekTarget);
        Assert.Equal(40050, PlaybackSeek.Relative(30050, 10000, duration, session.PendingSeekTarget));
    }

    [Fact]
    public void Salto_pendente_respeita_duracao_e_e_limpo_ao_reconectar()
    {
        var session = new VideoSession(null);
        session.SeekRequested(89000, 20000);
        Assert.Equal(89999, PlaybackSeek.Relative(20000, 10000, 90000, session.PendingSeekTarget));
        session.Reconnect();
        Assert.Null(session.PendingSeekTarget);
        Assert.Equal(30000, PlaybackSeek.Relative(20000, 10000, 90000, session.PendingSeekTarget));
    }

    sealed class ManualClock : TimeProvider
    {
        long _now;
        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => _now;
        public void Advance(long milliseconds) => _now += milliseconds;
    }

    [Fact]
    public void Retomada_ignorada_volta_a_gravar_onde_a_reproducao_realmente_avancou()
    {
        var clock = new ManualClock();
        var saved = new PlaybackProgress(90000, 180000);
        var session = new VideoSession(saved, clock);
        Assert.Equal(90000, session.Observe(0, 180000, true));
        Assert.Null(session.Observe(300, 180000, true));
        clock.Advance(9999);
        Assert.Null(session.Observe(6200, 180000, true));
        Assert.Equal(saved, session.Checkpoint);
        clock.Advance(1);
        Assert.Null(session.Observe(7100, 180000, true));
        Assert.Equal(new PlaybackProgress(7100, 180000), session.Checkpoint);
        session.Reconnect();
        Assert.Equal(7100, session.Observe(0, 180000, true));
    }

    [Fact]
    public void Salto_em_buffer_ou_pausa_nao_grava_o_quadro_parado_e_novo_salto_reinicia_a_guarda()
    {
        var clock = new ManualClock();
        var saved = new PlaybackProgress(40000, 180000);
        var session = new VideoSession(saved, clock);
        session.SeekRequested(110000);
        session.Observe(40000, 180000, true);
        clock.Advance(1000);
        session.Observe(45000, 180000, true);
        clock.Advance(60000);
        session.Observe(45000, 180000, true);
        Assert.Equal(saved, session.Checkpoint);
        session.SeekRequested(75000);
        session.Observe(46000, 180000, true);
        clock.Advance(1000);
        session.Observe(51000, 180000, true);
        Assert.Equal(saved, session.Checkpoint);
        session.Observe(74800, 180000, true);
        Assert.Equal(new PlaybackProgress(74800, 180000), session.Checkpoint);
    }

    [Fact]
    public void Salto_para_tras_em_quadro_chave_inicia_nova_janela_sem_apagar_a_marca()
    {
        var clock = new ManualClock();
        var saved = new PlaybackProgress(90000, 180000);
        var session = new VideoSession(saved, clock);
        session.SeekRequested(35000);
        session.Observe(90000, 180000, true);
        clock.Advance(12000);
        session.Observe(24000, 180000, true);
        Assert.Equal(saved, session.Checkpoint);
        clock.Advance(10000);
        session.Observe(28000, 180000, true);
        Assert.Equal(new PlaybackProgress(28000, 180000), session.Checkpoint);
    }

    [Fact]
    public void Nao_salva_inicio_fim_ou_midia_sem_suporte_a_saltos()
    {
        var session = new VideoSession(null);
        session.Observe(10000, 60000, false);
        Assert.Null(session.Checkpoint);
        session.Observe(4999, 60000, true);
        Assert.Null(session.Checkpoint);
        session.Observe(5000, 60000, true);
        Assert.NotNull(session.Checkpoint);
        session.Observe(57000, 60000, true);
        Assert.Null(session.Checkpoint);
        session.Observe(100000, 120000, true);
        Assert.NotNull(session.Checkpoint);
        session.Observe(115000, 120000, true);
        Assert.Null(session.Checkpoint);
    }

    [Fact]
    public void Rotulo_exibe_horas_sem_reiniciar_apos_um_dia()
    {
        var progress = new PlaybackProgress(65000, 90000000);
        Assert.Equal("01:05 / 25:00:00", progress.TimeLabel);
        Assert.Equal(0.5, new PlaybackProgress(15000, 30000).Fraction);
    }
}
