using System.Text;
using Infrastructure;
using Xunit;

public sealed class M3uReadBudgetV39Tests
{
    sealed class ReadProbe(byte[] bytes) : MemoryStream(bytes)
    {
        public int Reads { get; private set; }
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        {
            Reads++;
            // Simula uma fonte que retornou dados apesar do token cancelado.
            return base.ReadAsync(buffer, CancellationToken.None);
        }
    }

    sealed class Capture : IProgress<ImportReadProgress>
    {
        public List<ImportReadProgress> Values { get; } = [];
        public void Report(ImportReadProgress value) => Values.Add(value);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Aceita_limite_exato_e_nao_le_alem_de_um_byte_adicional(bool excess)
    {
        byte[] valid = Encoding.UTF8.GetBytes("#EXTINF:-1,Canal\r\nhttps://example.test/live/1\r\n");
        using var input = new ReadProbe(excess ? [..valid, ..new byte[90_000]] : valid);
        if (!excess)
        {
            Assert.Equal("Canal", Assert.Single(await SourceLoader.LoadStreamAsync(input, maxBytes: valid.Length)).Name);
            Assert.Equal(valid.Length, input.Position);
        }
        else
        {
            await Assert.ThrowsAsync<FormatException>(() => SourceLoader.LoadStreamAsync(input, maxBytes: valid.Length));
            Assert.Equal(valid.Length + 1, input.Position);
        }
    }

    [Fact]
    public async Task Cancelamento_antes_de_importar_nao_pede_nenhum_byte()
    {
        using var input = new ReadProbe([1, 2, 3]);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            SourceLoader.LoadStreamAsync(input, new CancellationToken(canceled: true)));
        Assert.Equal(0, input.Reads);
    }

    [Fact]
    public async Task Nao_notifica_fim_se_cancelado_ao_consumir_o_ultimo_item_sem_quebra()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(folder.FullName, "local.m3u");
            await File.WriteAllTextAsync(path, "#EXTINF:-1,Canal\nhttps://example.test/live/1");
            var progress = new Capture();
            using var cancel = new CancellationTokenSource();
            await using var rows = SourceLoader.StreamAsync(path, cancel.Token, progress).GetAsyncEnumerator();
            Assert.True(await rows.MoveNextAsync());
            Assert.Equal("Canal", rows.Current.Name);
            var published = progress.Values.Count;
            cancel.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rows.MoveNextAsync().AsTask());
            Assert.Equal(published, progress.Values.Count);
        }
        finally { folder.Delete(true); }
    }
}
