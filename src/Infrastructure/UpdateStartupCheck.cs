namespace Infrastructure;

// Uma conferência agendada não ocupa a operação manual de atualização.
public sealed class UpdateStartupCheck
{
    const int NotScheduled=0, Waiting=1, Consumed=2;
    int _state;

    public void Skip() => Interlocked.Exchange(ref _state,Consumed);

    public Task<bool> WaitAsync() => WaitAsync(delay=>Task.Delay(delay));

    internal async Task<bool> WaitAsync(Func<TimeSpan,Task> delay)
    {
        if(Interlocked.CompareExchange(ref _state,Waiting,NotScheduled)!=NotScheduled)
            return false;
        await delay(TimeSpan.FromSeconds(4));
        return Interlocked.CompareExchange(ref _state,Consumed,Waiting)==Waiting;
    }
}
