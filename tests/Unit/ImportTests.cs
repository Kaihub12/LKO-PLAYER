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
}
