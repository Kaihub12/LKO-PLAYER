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

    [Fact]
    public async Task Fluxo_processa_mais_de_250_mil_itens_sem_lista_intermediaria()
    {
        async IAsyncEnumerable<string> Lines()
        {
            yield return "#EXTM3U";
            for (int i = 0; i < 250_001; i++)
            {
                yield return "#EXTINF:-1,Canal";
                yield return "https://example.test/a";
            }
            await Task.CompletedTask;
        }
        int count = 0;
        await foreach (var channel in Core.Domain.M3uParser.ParseItemsAsync(Lines()))
            count++;
        Assert.Equal(250_001, count);
    }

    sealed class Protector : Core.Domain.ISecretProtector
    {
        public byte[] Protect(string text) => System.Text.Encoding.UTF8.GetBytes(text);
        public string Unprotect(byte[] bytes) => System.Text.Encoding.UTF8.GetString(bytes);
    }

    [Fact]
    public async Task Grava_fluxo_e_preserva_anterior_se_leitura_falhar()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var store = new CatalogLibrary(folder.FullName, new Protector()).Open(1);
            store.Replace([new("antigo","Antigo","TV","https://example.test/old")]);
            store.ToggleFavorite("antigo");
            var path = Path.Combine(folder.FullName, "lista.m3u");
            await File.WriteAllTextAsync(path, "#EXTM3U\n#EXTINF:-1,Novo\nhttps://example.test/a\n#EXT-X-ENDLIST");
            await Assert.ThrowsAsync<FormatException>(() => store.ReplaceAsync(SourceLoader.StreamAsync(path)));
            Assert.Equal("Antigo", Assert.Single(store.Search("", "", true, 10)).Name);
            await File.WriteAllTextAsync(path, "#EXTM3U\n#EXTINF:-1 group-title=\"Séries\",Série A S01E02\nhttps://example.test/a");
            Assert.Equal(1L, await store.ReplaceAsync(SourceLoader.StreamAsync(path)));
            Assert.Equal("Série A", Assert.Single(store.ReadSeries("", "").Titles).Title);
            Assert.Empty(store.Search("", "", true, 10));
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public async Task Cancelamento_apos_primeiro_item_reverte_transacao()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var store = new CatalogLibrary(folder.FullName, new Protector()).Open(1);
            store.Replace([new("antigo","Antigo","TV","https://example.test/old")]);
            using var cancel = new CancellationTokenSource();
            async IAsyncEnumerable<Core.Domain.Channel> Items()
            {
                yield return new("novo","Novo","TV","https://example.test/new");
                cancel.Cancel();
                await Task.CompletedTask;
                yield return new("outro","Outro","TV","https://example.test/other");
            }
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.ReplaceAsync(Items(), cancel.Token));
            Assert.Equal("Antigo", Assert.Single(store.Search("", "", false, 10)).Name);
        }
        finally { folder.Delete(true); }
    }

    sealed class Capture<T> : IProgress<T>
    {
        public List<T> Values { get; } = [];
        public void Report(T value) => Values.Add(value);
    }

    [Fact]
    public async Task Progresso_informa_bytes_reais_e_finalizacao()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(folder.FullName, "lista.m3u");
            await File.WriteAllTextAsync(path, "#EXTM3U\n#EXTINF:-1,Ação\nhttps://example.test/a");
            var store = new CatalogLibrary(folder.FullName, new Protector()).Open(1);
            var reads = new Capture<ImportReadProgress>();
            var finish = new Capture<long>();
            Assert.Equal(1L, await store.ReplaceAsync(SourceLoader.StreamAsync(path, progress: reads), finalizing: finish));
            Assert.Equal(0L, reads.Values[0].Bytes);
            Assert.Equal(new FileInfo(path).Length, reads.Values[^1].Bytes);
            Assert.Equal(100d, reads.Values[^1].Percent);
            Assert.Equal(1L, Assert.Single(finish.Values));
            Assert.Null(new ImportReadProgress(1024, null).Percent);
        }
        finally { folder.Delete(true); }
    }
}
