using System.Text;
using Infrastructure;
using Xunit;

public sealed class M3uLineEndingV39Tests
{
    sealed class Chunked(byte[] bytes, int chunk) : MemoryStream(bytes)
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) =>
            base.ReadAsync(buffer[..Math.Min(buffer.Length, chunk)], ct);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(81920)]
    public async Task Importa_mistura_de_Cr_CrLf_e_Lf_inclusive_quando_CrLf_cruza_bloco(int chunk)
    {
        const string playlist = "\uFEFF#EXTM3U\r#EXTINF:-1,Filme Um\r\nhttps://example.test/movie/1\r"
            + "#EXTINF:-1,Canal Dois\n#EXTGRP:TV\rhttps://example.test/live/2\r\n"
            + "\r\n#EXTINF:-1,Série Três\rhttps://example.test/series/3";
        using var input = new Chunked(Encoding.UTF8.GetBytes(playlist), chunk);
        var entries = await SourceLoader.LoadStreamAsync(input);
        Assert.Equal(new[] { "Filme Um", "Canal Dois", "Série Três" }, entries.Select(row => row.Name));
        Assert.Equal("TV", entries[1].Group);
    }

    [Fact]
    public async Task Rejeita_manifesto_hls_delimitado_so_por_Cr()
    {
        const string hls = "#EXTM3U\r#EXTINF:9,A\rhttps://example.test/segment.ts\r#EXT-X-ENDLIST";
        using var input = new Chunked(Encoding.UTF8.GetBytes(hls), 3);
        var exception = await Assert.ThrowsAsync<FormatException>(() => SourceLoader.LoadStreamAsync(input));
        Assert.Contains("HLS", exception.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task Aplica_limite_por_linha_sem_contar_terminador_CrLf(int excess)
    {
        string playlist = "#" + new string('x', SourceLoader.MaxLineBytes - 1 + excess)
            + "\r\n#EXTINF:-1,A\rhttps://example.test/live/1";
        using var input = new Chunked(Encoding.UTF8.GetBytes(playlist), 4095);
        if (excess == 0) Assert.Equal("A", Assert.Single(await SourceLoader.LoadStreamAsync(input)).Name);
        else await Assert.ThrowsAsync<FormatException>(() => SourceLoader.LoadStreamAsync(input));
    }
}
