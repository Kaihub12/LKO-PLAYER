using Infrastructure;
using Core.Domain;
using SkiaSharp;
using Xunit;

public sealed class ArtworkCompatibilityTests
{
    [Theory]
    [InlineData("PNG")]
    [InlineData("JPEG")]
    [InlineData("WEBP")]
    public void Decodifica_e_reduz_formatos_reais(string format)
    {
        using var image = new SKBitmap(600,300);
        image.Erase(SKColors.Purple);
        var encoding = format switch { "PNG" => SKEncodedImageFormat.Png, "JPEG" => SKEncodedImageFormat.Jpeg, _ => SKEncodedImageFormat.Webp };
        using var encoded = image.Encode(encoding,90);
        Assert.NotNull(encoded);
        Assert.Equal(format,ArtworkThumbnail.Format(encoded.ToArray()));
        var bytes = Assert.IsType<byte[]>(ArtworkThumbnail.Decode(encoded.ToArray(),160));
        using var decoded=SKBitmap.Decode(bytes);
        Assert.NotNull(decoded);
        Assert.Equal(160,decoded.Width);
        Assert.Equal(80,decoded.Height);
        Assert.Equal("PNG",ArtworkThumbnail.Format(bytes));
    }

    [Fact]
    public void Bloqueia_html_e_imagem_acima_dos_limites()
    {
        Assert.Null(ArtworkThumbnail.Decode("<html>erro</html>"u8.ToArray(),160));
        Assert.Null(ArtworkThumbnail.Decode(new byte[ArtworkThumbnail.MaxBytes+1],160));
        using var image = new SKBitmap(4097,1);
        image.Erase(SKColors.Purple);
        using var encoded = image.Encode(SKEncodedImageFormat.Png,100);
        Assert.NotNull(encoded);
        Assert.Null(ArtworkThumbnail.Decode(encoded.ToArray(),160));
    }

    [Fact]
    public void Consentimento_http_persistente_e_desativado_por_padrao()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            Assert.False(PerformanceSettings.Load(folder.FullName).AllowHttpArtwork);
            PerformanceSettings.Save(folder.FullName,new PerformanceMode(false,AutomaticArtwork:true,AllowHttpArtwork:true));
            Assert.True(PerformanceSettings.Load(folder.FullName).AllowHttpArtwork);
            Assert.True(PerformanceSettings.Load(folder.FullName).AutomaticArtwork);
        }
        finally { folder.Delete(true); }
    }

    [Theory]
    [InlineData("/images/poster.jpg","https://example.test/images/poster.jpg")]
    [InlineData("images/poster.jpg","https://example.test/images/poster.jpg")]
    [InlineData("?username=u&password=p",null)]
    [InlineData("//cdn.example.test/poster.jpg","https://cdn.example.test/poster.jpg")]
    [InlineData("http://example.test/poster.jpg","http://example.test/poster.jpg")]
    [InlineData("file:///tmp/img",null)]
    [InlineData("/\\evil.test/img",null)]
    [InlineData("https://user:pass@example.test/img",null)]
    public void Resolve_imagem_do_provedor_sem_copiar_query(string address,string? expected)
    {
        var endpoint = new Uri("https://example.test/player_api.php?username=u&password=p");
        Assert.Equal(expected,ArtworkAddress.ResolveProvider(address,endpoint));
    }

    [Fact]
    public async Task M3u_remoto_resolve_capa_relativa_sem_credenciais()
    {
        async IAsyncEnumerable<string> Lines()
        {
            await Task.Yield();
            yield return "#EXTM3U";
            yield return "#EXTINF:-1 tvg-logo=\"images/poster.webp\",Filme";
            yield return "https://example.test/movie/1";
        }
        var rows=new List<Channel>();
        await foreach(var row in M3uParser.ParseItemsAsync(Lines(),artworkBase:new Uri("https://example.test/base/get.php?username=u&password=p")))
            rows.Add(row);
        Assert.Equal("https://example.test/base/images/poster.webp",Assert.Single(rows).Artwork);
    }

    [Fact]
    public void Enderecos_e_redirecionamentos()
    {
        const string address="http://example.test/cover.webp";
        Assert.Null(ArtworkAddress.Accept(address));
        Assert.Equal(address,ArtworkAddress.Accept(address,true));
        var secure=new Uri("https://example.test/cover");
        Assert.Equal("https://example.test/new.webp",ArtworkAddress.Redirect(secure,new Uri("/new.webp",UriKind.Relative),false)?.AbsoluteUri);
        Assert.Null(ArtworkAddress.Redirect(secure,new Uri(address),true));
        Assert.Null(ArtworkAddress.Redirect(secure,new Uri("https://localhost/img"),true));
        Assert.Null(ArtworkAddress.Redirect(secure,new Uri("https://a:b@example.test/img"),true));
        Assert.NotNull(ArtworkAddress.Redirect(new Uri(address),secure,true));
    }

    sealed class Protector : ISecretProtector
    {
        public byte[] Protect(string text) => System.Text.Encoding.UTF8.GetBytes(text).Select(b=>(byte)(b^91)).ToArray();
        public string Unprotect(byte[] bytes) => System.Text.Encoding.UTF8.GetString(bytes.Select(b=>(byte)(b^91)).ToArray());
    }

    [Fact]
    public void Campos_alternativos_e_http_sobrevivem_importacao()
    {
        var rows=M3uParser.Parse(new StringReader("""
            #EXTM3U
            #EXTINF:-1 tvg-logo="" cover="http://example.test/cover.webp",A
            https://example.test/movie/a
            #EXTINF:-1 tvg-logo="file:///tmp/a" stream_icon="https://example.test/logo.png",B
            https://example.test/live/b
            """));
        Assert.Equal("http://example.test/cover.webp",rows[0].Artwork);
        Assert.Equal("https://example.test/logo.png",rows[1].Artwork);
        var folder=Directory.CreateTempSubdirectory();
        try
        {
            var store=new CatalogLibrary(folder.FullName,new Protector()).Open(1);
            store.Replace(rows);
            Assert.Equal(rows[0].Artwork,store.ArtworkFor(store.Search("","",false,10)[0]));
        }
        finally { folder.Delete(true); }
    }
}
