using Core.Domain;
using Xunit;

public sealed class ArtworkQueueAbandonmentTests
{
    static readonly TimeSpan Deadline = TimeSpan.FromSeconds(5);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Ultimo_consumidor_sai_e_libera_slot_para_cartao_atual(bool sameKey)
    {
        var queue = new ArtworkWorkQueue<string>(1);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var canceled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var consumer = new CancellationTokenSource();
        try
        {
            var old = queue.RequestAsync("old",ArtworkPriority.Prefetch,async token =>
            {
                started.TrySetResult();
                try { await Task.Delay(Timeout.Infinite,token); }
                catch (OperationCanceledException)
                {
                    canceled.TrySetResult();
                    await release.Task; // O transporte não devolveu seu slot ainda.
                    throw;
                }
                return "old";
            },consumer.Token);
            await started.Task.WaitAsync(Deadline);
            consumer.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => { await old; });
            await canceled.Task.WaitAsync(Deadline);

            var fresh = queue.RequestAsync(sameKey ? "old" : "new",ArtworkPriority.Selected,
                _ => Task.FromResult<string?>("fresh"),default);
            Assert.False(fresh.IsCompleted);
            release.TrySetResult();
            Assert.Equal("fresh",await fresh.WaitAsync(Deadline));
        }
        finally
        {
            release.TrySetResult();
            queue.CancelAll();
        }
    }
}
