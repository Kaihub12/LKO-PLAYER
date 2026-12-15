using Core.Domain;
using Xunit;

public sealed class PlaybackTracksTests
{
    [Fact]
    public void Audio_usa_ids_reais_e_marca_faixa_selecionada()
    {
        var options = PlaybackTracks.Options([(-1, "Disable"), (7, "Português"), (42, "English"), (7, "Duplicado")],
            42, PlaybackTrackKind.Audio);
        Assert.Equal(new[] { 7, 42 }, options.Select(t => t.Id));
        Assert.Equal(42, Assert.Single(options.Where(t => t.Selected)).Id);
        Assert.Equal("Português", options[0].Label);
    }

    [Fact]
    public void Legendas_permite_desativar_sem_duplicar_opcao_nativa()
    {
        var options = PlaybackTracks.Options([(-1, "Disable"), (11, "Português")], -1, PlaybackTrackKind.Subtitle);
        Assert.Equal(new[] { -1, 11 }, options.Select(t => t.Id));
        Assert.True(options[0].Selected);
        Assert.Equal("Desativar legendas", options[0].Label);
        Assert.False(options[1].Selected);
    }

    [Theory]
    [InlineData(PlaybackTrackKind.Audio)]
    [InlineData(PlaybackTrackKind.Subtitle)]
    public void Sem_faixas_nao_inventa_opcoes(PlaybackTrackKind kind)
        => Assert.Empty(PlaybackTracks.Options([(-1, "Disable")], -1, kind));

    [Fact]
    public void Metadados_vazios_e_extensos_tem_apresentacao_limitada()
    {
        var options = PlaybackTracks.Options([(3, null), (4, new string('x', 300)), (5, "\n\t")],
            99, PlaybackTrackKind.Audio);
        Assert.Equal("Áudio 3", options[0].Label);
        Assert.Equal(180, options[1].Label.Length);
        Assert.Equal("Áudio 5", options[2].Label);
        Assert.DoesNotContain(options, t => t.Selected);
    }
}
