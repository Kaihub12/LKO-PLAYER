using System.IO.Compression;
using System.Text;
using Core.Domain;
using Xunit;

public class XmlTvTests
{
    const string Sample = """
        <tv>
          <channel id="a"><display-name>Canal Ação</display-name></channel>
          <channel id="b"><display-name>Outro</display-name></channel>
          <programme channel="a" start="20261215120000 -0300" stop="20261215130000 -0300"><title>Um</title><desc>Descrição</desc></programme>
          <programme channel="a" start="20261215160000 +0000" stop="20261215170000 +0000"><title>Dois</title></programme>
          <programme channel="b" start="20261215150000" stop="20261215160000"><title>Outro</title></programme>
        </tv>
        """;

    static EpgGuide Parse(string xml, long maxCharacters = XmlTvParser.MaxXmlCharacters, int maxEntries = XmlTvParser.MaxEntries)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        return XmlTvParser.Parse(stream, maxCharacters: maxCharacters, maxEntries: maxEntries);
    }

    [Fact]
    public void Le_xmltv_normaliza_fuso_e_respeita_limites_de_horario()
    {
        var guide = Parse(Sample);
        Assert.Equal(2, guide.Channels.Count);
        Assert.Equal(3, guide.Programmes.Count);
        Assert.Equal(0, guide.Skipped);
        var at = new DateTimeOffset(2026, 12, 15, 12, 30, 0, TimeSpan.FromHours(-3));
        var result = guide.NowNext("a", at);
        var current = Assert.Single(result.Current);
        Assert.Equal("Um", current.Title);
        Assert.Equal("Descrição", current.Description);
        Assert.Equal(new DateTimeOffset(2026, 12, 15, 15, 0, 0, TimeSpan.Zero), current.StartsUtc);
        Assert.Equal(TimeSpan.Zero, current.StartsUtc.Offset);
        Assert.Equal("Dois", Assert.Single(result.Next).Title);
        Assert.Equal("Dois", Assert.Single(guide.NowNext("a", at.AddMinutes(30)).Current).Title);
        Assert.Equal("Outro", Assert.Single(guide.NowNext("b", at).Current).Title);
        Assert.Empty(guide.NowNext("inexistente", at).Current);
    }

    [Fact]
    public void Prioriza_id_e_so_usa_nome_sem_id()
    {
        var guide = Parse(Sample);
        Assert.Equal(new EpgMatch(EpgMatchStatus.Matched, "a"), guide.Match("a", "Outro"));
        Assert.Equal(new EpgMatch(EpgMatchStatus.Matched, "a"), guide.Match(null, " CANAL  ACAO "));
        Assert.Equal(EpgMatchStatus.NotFound, guide.Match("desconhecido", "Canal Ação").Status);
        Assert.Equal(EpgMatchStatus.NotFound, guide.Match(null, "desconhecido").Status);
    }

    [Fact]
    public void Nomes_e_ids_duplicados_nao_escolhem_canal_arbitrariamente()
    {
        var guide = Parse("""
            <tv><channel id="a"><display-name>Nome</display-name></channel>
            <channel id="b"><display-name>Nôme</display-name></channel>
            <channel id="c"><display-name>C</display-name></channel>
            <channel id="c"><display-name>C2</display-name></channel></tv>
            """);
        Assert.Equal(EpgMatchStatus.Ambiguous, guide.Match(null, "Nome").Status);
        Assert.Equal(EpgMatchStatus.Ambiguous, guide.Match("c", null).Status);
        Assert.Equal(EpgMatchStatus.Ambiguous, guide.Match(null, "C").Status);
        Assert.Equal(EpgMatchStatus.Matched, guide.Match("a", null).Status);
    }

    [Fact]
    public void Preserva_sobreposicoes_e_proximos_simultaneos()
    {
        var guide = Parse(Sample.Replace("</tv>", """
            <programme channel="a" start="20261215153000 +0000" stop="20261215163000 +0000"><title>Sobreposto</title></programme>
            <programme channel="a" start="20261215160000 +0000" stop="20261215170000 +0000"><title>Outro próximo</title></programme>
            </tv>
            """));
        var result = guide.NowNext("a", new DateTimeOffset(2026, 12, 15, 15, 45, 0, TimeSpan.Zero));
        Assert.Equal(2, result.Current.Count);
        Assert.Equal(2, result.Next.Count);
    }

    [Fact]
    public void Ignora_registros_incompletos_sem_inventar_horarios()
    {
        var guide = Parse("""
            <tv><channel id="a"/>
            <channel/>
            <programme channel="a" start="20261215150000"><title>Sem fim</title></programme>
            <programme channel="a" start="20261215150000" stop="20261215140000"><title>Invertido</title></programme>
            <programme channel="a" start="20261215150000 XYZ" stop="20261215160000"><title>Fuso inválido</title></programme>
            <programme channel="desconhecido" start="20261215150000" stop="20261215160000"><title>Órfão</title></programme>
            </tv>
            """);
        Assert.Empty(guide.Programmes);
        Assert.Equal(5, guide.Skipped);
    }

    [Theory]
    [InlineData("<!DOCTYPE tv [<!ENTITY x SYSTEM 'file:///inexistente'>]><tv>&x;</tv>")]
    [InlineData("<!DOCTYPE tv [<!ENTITY x 'texto'>]><tv>&x;</tv>")]
    [InlineData("<tv><channel id='a'></tv>")]
    [InlineData("<html/>")]
    [InlineData("<tv/><tv/>")]
    public void Rejeita_xml_hostil_ou_invalido(string xml) =>
        Assert.Throws<FormatException>(() => Parse(xml));

    [Fact]
    public void Limita_registros_e_caracteres()
    {
        Assert.Throws<FormatException>(() => Parse(Sample, maxEntries: 2));
        Assert.Throws<FormatException>(() => Parse(Sample, maxCharacters: 100));
    }

    [Fact]
    public void Le_gzip_e_limita_expansao_sem_fechar_stream_do_chamador()
    {
        using var stream = new MemoryStream();
        using (var zip = new GZipStream(stream, CompressionMode.Compress, leaveOpen: true))
            zip.Write(Encoding.UTF8.GetBytes(Sample));
        stream.Position = 0;
        Assert.Equal(3, XmlTvParser.Parse(stream, gzip: true).Programmes.Count);
        Assert.True(stream.CanRead);
        stream.Position = 0;
        Assert.Throws<FormatException>(() => XmlTvParser.Parse(stream, gzip: true, maxCharacters: 100));
    }

    [Fact]
    public void Respeita_cancelamento()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(Sample));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => XmlTvParser.Parse(stream, cancellationToken: cancellation.Token));
    }
}
