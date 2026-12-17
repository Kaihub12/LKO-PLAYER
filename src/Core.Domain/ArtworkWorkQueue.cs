namespace Core.Domain;

public enum ArtworkPriority { Prefetch, Visible, Search, Selected }

// Uma operação por chave; cancelar um consumidor não cancela outros.
// A fila tem tamanho fixo; trabalhos iniciados têm timeout no carregador.
public sealed class ArtworkWorkQueue<T> where T : class
{
    sealed class Work(string key,ArtworkPriority priority,Func<CancellationToken,Task<T?>> load)
    {
        public string Key { get; } = key;
        public ArtworkPriority Priority = priority;
        public Func<CancellationToken,Task<T?>> Load { get; } = load;
        public CancellationTokenSource Lifetime { get; } = new();
        public TaskCompletionSource<T?> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Started;
        public int Subscribers;
        public Task Cancellation = Task.CompletedTask;
    }
    readonly object _gate = new();
    readonly Dictionary<string,Work> _entries = new(StringComparer.Ordinal);
    int _running, _concurrency;
    const int MaxEntries=64;
    public ArtworkWorkQueue(int concurrency) => _concurrency=Math.Clamp(concurrency,1,3);
    public void Resize(int concurrency)
    {
        lock (_gate) { _concurrency=Math.Clamp(concurrency,1,3); Dispatch(); }
    }
    public async Task<T?> RequestAsync(string key,ArtworkPriority priority,
        Func<CancellationToken,Task<T?>> load,CancellationToken consumer)
    {
        consumer.ThrowIfCancellationRequested();
        Work work;
        lock (_gate)
        {
            if (!_entries.TryGetValue(key,out work!))
            {
                if (_entries.Count>=MaxEntries)
                {
                    var lowest=_entries.Values.Where(w=>!w.Started && w.Priority<priority).MinBy(w=>w.Priority);
                    if (lowest is null) return null;
                    _entries.Remove(lowest.Key);
                    lowest.Result.TrySetResult(null);
                    lowest.Lifetime.Dispose();
                }
                _entries.Add(key,work=new(key,priority,load));
            }
            if (priority>work.Priority) work.Priority=priority;
            work.Subscribers++;
            Dispatch();
        }
        try { return await work.Result.Task.WaitAsync(consumer).ConfigureAwait(false); }
        finally
        {
            lock (_gate)
            {
                work.Subscribers--;
                if (work.Subscribers==0 && !work.Result.Task.IsCompleted &&
                    _entries.TryGetValue(key,out var current) && ReferenceEquals(current,work))
                {
                    _entries.Remove(key);
                    Cancel(work);
                }
            }
        }
    }
    public void CancelAll()
    {
        lock (_gate)
        {
            foreach(var work in _entries.Values) Cancel(work);
            _entries.Clear();
        }
    }
    static void Cancel(Work work)
    {
        work.Result.TrySetCanceled();
        // A chave fica livre para novos consumidores, mas o slot só é liberado
        // por Run, depois que o download abandonado realmente sair.
        if (work.Started) work.Cancellation = work.Lifetime.CancelAsync();
        else work.Lifetime.Dispose();
    }
    void Dispatch()
    {
        while (_running<_concurrency)
        {
            var next=_entries.Values.Where(w=>!w.Started).MaxBy(w=>w.Priority);
            if (next is null) return;
            next.Started=true;
            _running++;
            _=Task.Run(()=>Run(next));
        }
    }
    async Task Run(Work work)
    {
        try { work.Result.TrySetResult(await work.Load(work.Lifetime.Token).ConfigureAwait(false)); }
        catch (OperationCanceledException) { work.Result.TrySetCanceled(); }
        catch (Exception) { work.Result.TrySetResult(null); }
        finally
        {
            Task cancellation;
            lock (_gate)
            {
                if (_entries.TryGetValue(work.Key,out var current) && ReferenceEquals(current,work)) _entries.Remove(work.Key);
                cancellation = work.Cancellation;
                _running--;
                Dispatch();
            }
            // Não executar callbacks de cancelamento sob o lock nem dispor do
            // token enquanto um callback ainda estiver em andamento.
            try { await cancellation.ConfigureAwait(false); }
            catch (AggregateException) { }
            finally { work.Lifetime.Dispose(); }
        }
    }
}
