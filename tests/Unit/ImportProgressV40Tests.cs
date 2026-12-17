using System.Text;
using Core.Domain;
using Infrastructure;
using Xunit;

public sealed class ImportProgressV40Tests
{
    sealed class Clock : TimeProvider
    {
        long _ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _ticks;
        public void Advance(int milliseconds) => _ticks += TimeSpan.TicksPerMillisecond * milliseconds;
    }

    [Fact]
    public void Mostra_primeiro_item_e_limita_atualizacoes_por_tempo_sem_regredir()
    {
        var clock = new Clock();
        var sampler = new ImportProgressSampler(clock);
        Assert.False(sampler.ShouldReport(0));
        Assert.True(sampler.ShouldReport(1));
        clock.Advance(249);
        Assert.False(sampler.ShouldReport(900));
        clock.Advance(1);
        Assert.True(sampler.ShouldReport(901));
        Assert.False(sampler.ShouldReport(2000));
        clock.Advance(250);
        Assert.False(sampler.ShouldReport(901));
        Assert.False(sampler.ShouldReport(899));
        Assert.True(sampler.ShouldReport(2001));
    }

    sealed class ProgressCallback(Action<long> callback) : IProgress<long>
    {
        public void Report(long value) => callback(value);
    }

    sealed class Secret : ISecretProtector
    {
        public byte[] Protect(string value) => Encoding.UTF8.GetBytes(value);
        public string Unprotect(byte[] value) => Encoding.UTF8.GetString(value);
    }

    [Fact]
    public async Task Primeiro_item_visivel_no_progresso_sem_publicar_catalogo_cancelado()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "nova.m3u");
            await File.WriteAllTextAsync(path, "#EXTINF:-1,Primeiro\nhttps://example.test/1\n#EXTINF:-1,Segundo\nhttps://example.test/2\n");
            var store = new ChannelStore(Path.Combine(directory.FullName, "catalog.db"), new Secret());
            store.Replace([new("anterior", "Anterior", "TV", "https://example.test/old")]);
            store.ToggleFavorite("anterior");
            using var cancellation = new CancellationTokenSource();
            bool finalizing = false;
            List<long> counts = [];
            var progress = new ProgressCallback(n =>
            {
                counts.Add(n);
                // A conexão usada pela biblioteca ainda enxerga só a versão anterior.
                Assert.Equal("anterior", Assert.Single(store.Search("", "", true, 10)).Key);
                cancellation.Cancel();
            });
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.ReplaceAsync(
                SourceLoader.StreamAsync(path, cancellation.Token), cancellation.Token, progress,
                new ProgressCallback(_ => finalizing = true)));
            Assert.Equal(1L, Assert.Single(counts));
            Assert.False(finalizing);
            Assert.Equal("anterior", Assert.Single(store.Search("", "", false, 10)).Key);
        }
        finally { directory.Delete(true); }
    }

    [Fact]
    public async Task Finalizacao_exibe_total_real_mesmo_quando_amostragem_pula_itens()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "nova.m3u");
            await File.WriteAllTextAsync(path, "#EXTINF:-1,Primeiro\nhttps://example.test/1\n#EXTINF:-1,Segundo\nhttps://example.test/2\n");
            var store = new ChannelStore(Path.Combine(directory.FullName, "catalog.db"), new Secret());
            List<long> snapshots = [], final = [];
            var total = await store.ReplaceAsync(SourceLoader.StreamAsync(path),
                progress: new ProgressCallback(snapshots.Add), finalizing: new ProgressCallback(final.Add));
            Assert.Equal(1L, snapshots[0]);
            Assert.Equal(total, Assert.Single(final));
            Assert.Equal(2L, total);
            Assert.Equal(2, store.Search("", "", false, 10).Count);
        }
        finally { directory.Delete(true); }
    }
}
