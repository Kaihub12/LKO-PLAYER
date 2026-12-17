using System.Text;
using Core.Domain;
using Infrastructure;
using Xunit;

public sealed class M3uStreamingRegressionTests
{
    sealed class Chunked(byte[] data, int chunk) : MemoryStream(data)
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) =>
            base.ReadAsync(buffer[..Math.Min(buffer.Length, chunk)], ct);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(11)]
    [InlineData(81920)]
    public async Task Resultados_independem_do_bloco_e_do_encoding_de_cada_linha(int chunk)
    {
        byte[] data = [
            ..Encoding.UTF8.GetBytes("\uFEFF#EXTM3U\r\n\r\n#EXTINF:-1 TVG-ID='A' group-title='Primeiro' GROUP-TITLE=\"TV, Brasil\" tvg-logo='https://example.test/a.jpg' tvg-description='Resumo' tvg-year='2026',  Ação, ao vivo  \r\nhttps://example.test/live/1\r\n"),
            ..Encoding.Latin1.GetBytes("#EXTINF:-1,Futebol e notícias, texto tvg-id=ignorado\nhttps://example.test/live/2\n"),
            ..Encoding.UTF8.GetBytes("#EXTINF:-1 tvg-name='Único',   \nhttps://example.test/live/3")
        ];
        using var input = new Chunked(data, chunk);
        var items = await SourceLoader.LoadStreamAsync(input);
        Assert.Equal(3, items.Count);
        Assert.Equal("Ação, ao vivo", items[0].Name);
        Assert.Equal("A", items[0].TvgId);
        Assert.Equal("TV, Brasil", items[0].Group);
        Assert.Equal("https://example.test/a.jpg", items[0].Artwork);
        Assert.Equal(new ContentMetadata("Resumo", 2026), items[0].Metadata);
        Assert.Equal("Futebol e notícias, texto tvg-id=ignorado", items[1].Name);
        Assert.Empty(items[1].TvgId);
        Assert.Empty(items[1].Artwork);
        Assert.Empty(items[1].Group);
        Assert.Null(items[1].Metadata);
        Assert.Equal("Único", items[2].Name);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task Limite_exato_por_linha_mesmo_quando_fragmentada(int excess)
    {
        string comment = "#" + new string('a', SourceLoader.MaxLineBytes - 1 + excess);
        byte[] bytes = Encoding.ASCII.GetBytes(comment + "\n#EXTINF:-1,Canal\nhttps://example.test/live/1");
        using var input = new Chunked(bytes, 4093);
        if (excess == 0) Assert.Equal("Canal", Assert.Single(await SourceLoader.LoadStreamAsync(input)).Name);
        else await Assert.ThrowsAsync<FormatException>(() => SourceLoader.LoadStreamAsync(input));
    }

    [Fact]
    public async Task Stream_local_cancela_antes_da_proxima_entrada_no_mesmo_bloco()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(folder.FullName, "local.m3u");
            await File.WriteAllTextAsync(path, "#EXTINF:-1,Um\nhttps://example.test/1\n#EXTINF:-1,Dois\nhttps://example.test/2\n");
            using var cts = new CancellationTokenSource();
            await using var rows = SourceLoader.StreamAsync(path, cts.Token).GetAsyncEnumerator();
            Assert.True(await rows.MoveNextAsync());
            Assert.Equal("Um", rows.Current.Name);
            cts.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rows.MoveNextAsync().AsTask());
        }
        finally { folder.Delete(true); }
    }
}
