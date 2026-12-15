using System.Net;
using Infrastructure;
using Xunit;

public class ImportTests
{
    [Fact]
    public async Task Importa_arquivo_local_com_espacos_e_bom()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(folder.FullName, "Minha lista.m3u8");
            await File.WriteAllTextAsync(path, "#EXTM3U\n#EXTINF:-1,Ação\nhttps://example.test/a", System.Text.Encoding.UTF8);
            Assert.Equal("Ação", Assert.Single(await SourceLoader.LoadAsync(path)).Name);
        }
        finally { folder.Delete(true); }
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "Autenticação")]
    [InlineData(HttpStatusCode.Forbidden, "Acesso negado")]
    [InlineData(HttpStatusCode.NotFound, "não encontrada")]
    [InlineData(HttpStatusCode.BadGateway, "servidor")]
    public void Explica_erro_sem_expor_dados(HttpStatusCode status, string expected)
    {
        var error = new HttpRequestException("segredo", null, status);
        var message = ImportError.Describe(error);
        Assert.Contains(expected, message);
        Assert.DoesNotContain("segredo", message);
    }

    [Theory]
    [InlineData(" ")]
    [InlineData("ftp://example.test/segredo")]
    public async Task Valida_fonte_antes_da_leitura(string source)
    {
        var error = await Assert.ThrowsAsync<FormatException>(() => SourceLoader.LoadAsync(source));
        Assert.DoesNotContain("segredo", error.Message);
    }

    [Fact]
    public async Task Importa_lista_maior_que_50_MiB_sem_buffer_integral()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(folder.FullName, "grande.m3u");
            await using (var file = File.Create(path))
            {
                var line = System.Text.Encoding.ASCII.GetBytes("#" + new string('a', 65534) + "\n");
                for (int n = 0; n < 820; n++) await file.WriteAsync(line);
                await file.WriteAsync(System.Text.Encoding.UTF8.GetBytes("#EXTINF:-1,Ação\nhttps://example.test/a"));
            }
            Assert.True(new FileInfo(path).Length > 50L * 1024 * 1024);
            Assert.Equal("Ação", Assert.Single(await SourceLoader.LoadAsync(path)).Name);
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public async Task Limites_de_bytes_e_linha_sao_aplicados()
    {
        using var data = new MemoryStream(new byte[1024]);
        await Assert.ThrowsAsync<FormatException>(() => SourceLoader.LoadStreamAsync(data, maxBytes: 100));
        using var longLine = new MemoryStream(new byte[SourceLoader.MaxLineBytes + 1]);
        await Assert.ThrowsAsync<FormatException>(() => SourceLoader.LoadStreamAsync(longLine));
    }

    [Fact]
    public async Task Le_latin1_e_utf8_sem_perder_linhas_finais()
    {
        using var data = new MemoryStream(System.Text.Encoding.Latin1.GetBytes("#EXTM3U\r\n#EXTINF:-1,Ação\r\nhttps://example.test/a"));
        Assert.Equal("Ação", Assert.Single(await SourceLoader.LoadStreamAsync(data)).Name);
    }

    [Fact]
    public async Task Cancelamento_interrompe_leitura()
    {
        using var data = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("#EXTM3U"));
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SourceLoader.LoadStreamAsync(data, cancel.Token));
    }
}
