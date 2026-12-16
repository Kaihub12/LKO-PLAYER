using Core.Domain;
using Xunit;

public sealed class ArtworkWorkQueueTests
{
    [Fact]
    public async Task Compartilha_download_e_cancelar_um_consumidor_nao_cancela_o_outro()
    {
        var queue=new ArtworkWorkQueue<string>(1);
        var started=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish=new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        int count=0;
        async Task<string?> Load(CancellationToken ct)
        {
            Interlocked.Increment(ref count);
            started.TrySetResult();
            return await finish.Task.WaitAsync(ct);
        }
        using var firstCancellation=new CancellationTokenSource();
        var first=queue.RequestAsync("same",ArtworkPriority.Visible,Load,firstCancellation.Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var second=queue.RequestAsync("same",ArtworkPriority.Selected,Load,default);
        firstCancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async ()=> { await first; });
        finish.SetResult("image");
        Assert.Equal("image",await second.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(1,count);
    }
    [Fact]
    public async Task Selecionado_passara_antes_do_prefetch_e_uma_chave_pode_ser_promovida()
    {
        var queue=new ArtworkWorkQueue<string>(1);
        var block=new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var order=new System.Collections.Concurrent.ConcurrentQueue<string>();
        var first=queue.RequestAsync("first",ArtworkPriority.Visible,ct=>block.Task.WaitAsync(ct),default);
        Task<string?> Record(string name) { order.Enqueue(name); return Task.FromResult<string?>(name); }
        var low=queue.RequestAsync("low",ArtworkPriority.Prefetch,_=>Record("low"),default);
        var promoted=queue.RequestAsync("high",ArtworkPriority.Prefetch,_=>Record("high"),default);
        var same=queue.RequestAsync("high",ArtworkPriority.Selected,_=>Record("duplicate"),default);
        block.SetResult("done");
        await Task.WhenAll(first,low,promoted,same).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(new[]{"high","low"},order.ToArray());
    }
}
