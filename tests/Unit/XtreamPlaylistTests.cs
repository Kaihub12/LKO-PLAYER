using Core.Domain;
using Infrastructure;
using Xunit;

public sealed class XtreamPlaylistTests
{
    [Fact]
    public void Gera_exportacao_m3u_com_credenciais_escapadas()
    {
        var result = new Uri(XtreamPlaylist.Create("https://example.test:8443/base/", "u&x", "p+?/#%"));
        Assert.Equal("/base/get.php", result.AbsolutePath);
        Assert.Equal(8443, result.Port);
        Assert.Equal("?username=u%26x&password=p%2B%3F%2F%23%25&type=m3u_plus&output=ts", result.Query);
    }

    [Theory]
    [InlineData("ftp://example.test")]
    [InlineData("https://user:pass@example.test")]
    [InlineData("https://example.test?a=b")]
    [InlineData("https://example.test#fragment")]
    [InlineData("http://example.test")]
    [InlineData("example.test")]
    public void Rejeita_servidor_invalido_ou_http_nao_autorizado(string server)
        => Assert.Throws<FormatException>(() => XtreamPlaylist.Create(server,"u","p"));

    [Fact]
    public void Http_precisa_de_consentimento_e_senha_nao_pode_ser_vazia()
    {
        Assert.StartsWith("http://example.test/get.php?", XtreamPlaylist.Create("http://example.test","u","p",true));
        Assert.Throws<FormatException>(() => XtreamPlaylist.Create("https://example.test","u"," "));
    }

    [Fact]
    public void Exportacao_m3u_preserva_tipo_grupo_e_imagens_da_fonte()
    {
        using var input = new StringReader("""
            #EXTM3U
            #EXTINF:-1 tvg-logo="https://example.test/logo.png" group-title="Notícias",Canal
            https://example.test/live/u/p/1.ts
            #EXTINF:-1 tvg-logo="https://example.test/poster.jpg" group-title="Drama",Filme
            https://example.test/movie/u/p/2.mp4
            #EXTINF:-1 group-title="Drama",Série S01E01
            https://example.test/series/u/p/3.mp4
            """);
        var list = M3uParser.Parse(input);
        Assert.Equal(new[]{MediaKind.Live,MediaKind.Movie,MediaKind.Series}, list.Select(x=>x.Kind));
        Assert.Equal("Notícias",list[0].Group);
        Assert.Equal("https://example.test/poster.jpg",list[1].Artwork);
    }

    sealed class Plain : ISecretProtector
    {
        public byte[] Protect(string text) => System.Text.Encoding.UTF8.GetBytes(text);
        public string Unprotect(byte[] data) => System.Text.Encoding.UTF8.GetString(data);
    }

    [Fact]
    public void Abrir_catalogos_nao_mantem_arquivos_bloqueados()
    {
        for (int i=0;i<5;i++)
        {
            var folder = Directory.CreateTempSubdirectory();
            var library = new CatalogLibrary(folder.FullName,new Plain());
            library.Open(1);
            library.Open(2);
            folder.Delete(true);
        }
    }
}
