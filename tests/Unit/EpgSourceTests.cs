using System.IO.Compression;
using System.Net;
using System.Text;
using Core.Domain;
using Infrastructure;
using Xunit;

public sealed class EpgSourceTests
{
    const string Xml = """
        <tv><channel id="a"><display-name>Canal</display-name></channel>
        <programme channel="a" start="20261215150000" stop="20261215160000"><title>Programa</title></programme></tv>
        """;
    sealed class Transport(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            => send(request, token);
    }
    static HttpResponseMessage Body(byte[] data) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(data) };
    static HttpClient Client(Func<HttpRequestMessage, HttpResponseMessage> send) =>
        new(new Transport((request, _) => Task.FromResult(send(request))));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Importa_xml_e_gzip_pelo_conteudo(bool compressed)
    {
        byte[] data = Encoding.UTF8.GetBytes(Xml);
        if (compressed)
        {
            using var bytes = new MemoryStream();
            using (var zip = new GZipStream(bytes, CompressionMode.Compress, true)) zip.Write(data);
            data = bytes.ToArray();
        }
        using var http = Client(_ => Body(data));
        var guide = await EpgSourceLoader.LoadUrlAsync("https://example.test/guide", http);
        Assert.Equal("Programa", Assert.Single(guide.Programmes).Title);
    }

    [Theory]
    [InlineData("file:///tmp/guide.xml")]
    [InlineData("ftp://example.test/a")]
    [InlineData("https://user:password@example.test/guide")]
    [InlineData("https://example.test/guide#fragment")]
    [InlineData("not a URL")]
    public async Task Rejeita_enderecos_invalidos_antes_de_rede(string source)
    {
        using var http = Client(_ => throw new InvalidOperationException("Rede não esperada."));
        Assert.False(EpgSourceLoader.IsRemote(source));
        await Assert.ThrowsAsync<FormatException>(() => EpgSourceLoader.LoadUrlAsync(source, http));
    }

    [Fact]
    public async Task Segue_redirecionamento_relativo_mas_nao_degrada_https()
    {
        int count = 0;
        using var http = Client(request =>
        {
            count++;
            if (request.RequestUri!.AbsolutePath == "/start")
            {
                var redirect = new HttpResponseMessage(HttpStatusCode.Redirect);
                redirect.Headers.Location = new Uri("/guide", UriKind.Relative);
                return redirect;
            }
            Assert.Equal("/guide", request.RequestUri.AbsolutePath);
            return Body(Encoding.UTF8.GetBytes(Xml));
        });
        Assert.Single((await EpgSourceLoader.LoadUrlAsync("https://example.test/start", http)).Programmes);
        Assert.Equal(2, count);
        using var downgrade = Client(_ =>
        {
            var redirect = new HttpResponseMessage(HttpStatusCode.Redirect);
            redirect.Headers.Location = new Uri("http://example.test/guide");
            return redirect;
        });
        await Assert.ThrowsAsync<FormatException>(() => EpgSourceLoader.LoadUrlAsync("https://example.test/start", downgrade));
    }

    [Fact]
    public async Task Limita_resposta_e_redirecionamentos()
    {
        using var large = Client(_ => Body(new byte[65]));
        await Assert.ThrowsAsync<FormatException>(() => EpgSourceLoader.LoadUrlAsync("https://example.test/guide", large, maxBytes: 64));
        int count = 0;
        using var loop = Client(_ =>
        {
            count++;
            var response = new HttpResponseMessage(HttpStatusCode.Redirect);
            response.Headers.Location = new Uri("/again", UriKind.Relative);
            return response;
        });
        await Assert.ThrowsAsync<FormatException>(() => EpgSourceLoader.LoadUrlAsync("https://example.test/again", loop));
        Assert.Equal(6, count);
    }

    [Fact]
    public async Task Cancelamento_interrompe_transporte()
    {
        using var cancel = new CancellationTokenSource();
        using var http = new HttpClient(new Transport(async (_, token) =>
        {
            cancel.Cancel();
            await Task.Delay(Timeout.Infinite, token);
            return Body([]);
        }));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            EpgSourceLoader.LoadUrlAsync("https://example.test/guide", http, cancel.Token));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "Autenticação")]
    [InlineData(HttpStatusCode.Forbidden, "negado")]
    [InlineData(HttpStatusCode.NotFound, "não encontrado")]
    [InlineData(HttpStatusCode.TooManyRequests, "Aguarde")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "mais tarde")]
    public async Task Erro_http_sem_expor_endereco(HttpStatusCode status, string message)
    {
        using var http = Client(_ => new HttpResponseMessage(status));
        var error = await Assert.ThrowsAsync<HttpRequestException>(() =>
            EpgSourceLoader.LoadUrlAsync("https://example.test/guide?token=segredo", http));
        Assert.Contains(message, EpgSourceLoader.Describe(error));
        Assert.DoesNotContain("segredo", EpgSourceLoader.Describe(error));
    }

    [Theory]
    [InlineData("xml", "formato")]
    [InlineData("tamanho", "limite de leitura")]
    [InlineData("codificacao", "Codificação")]
    [InlineData("redirecionamento", "redirecionamento")]
    [InlineData("304", "sem o guia")]
    public async Task Identifica_a_etapa_exata_de_uma_falha_sem_revelar_a_resposta(string stage, string expected)
    {
        using var http = Client(_ =>
        {
            if (stage == "redirecionamento")
                return new HttpResponseMessage(HttpStatusCode.Redirect)
                {
                    Headers = { Location = new Uri("http://example.test/?privado-na-resposta") }
                };
            if (stage == "304") return new HttpResponseMessage(HttpStatusCode.NotModified);
            var response = Body(stage == "tamanho" ? new byte[129] : Encoding.UTF8.GetBytes("<privado-na-resposta/>"));
            if (stage == "codificacao") response.Content.Headers.ContentEncoding.Add("br");
            return response;
        });
        var error = await Assert.ThrowsAsync<FormatException>(() =>
            EpgSourceLoader.LoadUrlAsync("https://example.test/?privado-na-url", http, maxBytes: 128));
        var message = EpgSourceLoader.Describe(error);
        Assert.Contains(expected, message);
        Assert.DoesNotContain("privado", message);
        Assert.DoesNotContain("example.test", message);
    }

    [Fact]
    public void Falha_desconhecida_nao_expoe_texto_privado_nem_acusa_a_fonte()
    {
        var result = EpgSourceLoader.Describe(new Exception("token-privado e caminho sensível"));
        Assert.DoesNotContain("privado", result);
        Assert.DoesNotContain("servidor", result);
    }

    [Fact]
    public async Task Arquivo_local_usa_mesmo_parser()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(folder.FullName, "guia.xml");
            await File.WriteAllTextAsync(path, Xml);
            Assert.Single((await EpgSourceLoader.LoadFileAsync(path)).Programmes);
        }
        finally { folder.Delete(true); }
    }
}
