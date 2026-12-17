using System.Collections.Concurrent;
using System.Net;
using Core.Domain;
using Infrastructure;
using Xunit;

public sealed class XtreamSeriesDetailsTests : IDisposable
{
    sealed class Protector : ISecretProtector
    {
        public byte[] Protect(string text) => System.Text.Encoding.UTF8.GetBytes(text);
        public string Unprotect(byte[] data) => System.Text.Encoding.UTF8.GetString(data);
    }

    sealed class Details(bool unavailable = false, bool wait = true) : HttpMessageHandler
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public ConcurrentQueue<string> SeriesIds { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            var fields=request.RequestUri!.Query.TrimStart('?').Split('&')
                .Select(x=>x.Split('=',2)).ToDictionary(x=>x[0],x=>x[1]);
            Assert.Equal("get_series_info",fields["action"]);
            SeriesIds.Enqueue(fields["series_id"]);
            Started.TrySetResult();
            if (wait) await Release.Task.WaitAsync(ct);
            if (unavailable) return new(HttpStatusCode.ServiceUnavailable);
            return new(HttpStatusCode.OK)
            {
                Content=new StringContent("""{"series_id":7,"episodes":{"2":[{"id":102,"episode_num":1,"container_extension":"mp4"}]}}""")
            };
        }
    }

    readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory();
    public void Dispose() => _folder.Delete(true);

    async Task<(ChannelStore Store, SeriesTitle Title)> Seed(bool pending)
    {
        var store=new ChannelStore(Path.Combine(_folder.FullName,"catalog.db"),new Protector());
        async IAsyncEnumerable<Channel> Rows()
        {
            await Task.Yield();
            yield return new("xtream|series|101","Alfa S01E01","Séries","https://example.test/101.mp4",Kind:MediaKind.Series);
            if (pending)
            {
                yield return new("xtream|series-index|7","Alfa","Séries","",Kind:MediaKind.Series);
                yield return new("xtream|series-index|8","Beta","Séries","",Kind:MediaKind.Series);
            }
        }
        var source=XtreamApiSource.CreateLocation("https://example.test","fixture","fixture");
        await store.ReplaceAsync(Rows(),rememberedSource:source);
        store.SaveProgress("xtream|series|101",new PlaybackProgress(12000,60000));
        return (store,Assert.Single(store.ReadSeries("Alfa","").Titles));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Abre_episodio_salvo_antes_da_fonte_e_preserva_progresso(bool unavailable)
    {
        var (store,title)=await Seed(pending:true);
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var handler=new Details(unavailable);
        using var client=new HttpClient(handler);
        await using var stream=store.ReadSeriesDetailsAsync(title,deadline.Token,client).GetAsyncEnumerator();
        Assert.True(await stream.MoveNextAsync());
        Assert.Equal(SeriesDetailStatus.Updating,stream.Current.Status);
        Assert.Equal(new[]{1},stream.Current.Seasons);
        Assert.Empty(handler.SeriesIds);

        var next=stream.MoveNextAsync().AsTask();
        try
        {
            await handler.Started.Task.WaitAsync(deadline.Token);
            Assert.False(next.IsCompleted);
            Assert.Equal(new PlaybackProgress(12000,60000),Assert.Single(store.ReadEpisodes(title,1).Episodes).Channel.Progress);
        }
        finally { handler.Release.TrySetResult(); }
        Assert.True(await next);
        Assert.Equal(unavailable ? SeriesDetailStatus.Incomplete : SeriesDetailStatus.Ready,stream.Current.Status);
        Assert.Equal(unavailable ? new[]{1} : new[]{1,2},stream.Current.Seasons);
        Assert.Equal(new PlaybackProgress(12000,60000),Assert.Single(store.ReadEpisodes(title,1).Episodes).Channel.Progress);
        Assert.Equal(new[]{"7"},handler.SeriesIds);
        Assert.False(await stream.MoveNextAsync());
    }

    [Fact]
    public async Task Serie_sem_pendencias_so_consulta_a_biblioteca_local()
    {
        var (store,title)=await Seed(pending:false);
        using var handler=new Details();
        using var client=new HttpClient(handler);
        await using var stream=store.ReadSeriesDetailsAsync(title,client:client).GetAsyncEnumerator();
        Assert.True(await stream.MoveNextAsync());
        Assert.Equal(SeriesDetailStatus.Ready,stream.Current.Status);
        Assert.Equal(new[]{1},stream.Current.Seasons);
        Assert.False(await stream.MoveNextAsync());
        Assert.Empty(handler.SeriesIds);
    }

    [Fact]
    public async Task Sair_cancelando_nao_invalida_catalogo_nem_impede_reabrir()
    {
        var (store,title)=await Seed(pending:true);
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var close=CancellationTokenSource.CreateLinkedTokenSource(deadline.Token);
        using var handler=new Details();
        using var client=new HttpClient(handler);
        await using var stream=store.ReadSeriesDetailsAsync(title,close.Token,client).GetAsyncEnumerator();
        Assert.True(await stream.MoveNextAsync());
        var slow=stream.MoveNextAsync().AsTask();
        try { await handler.Started.Task.WaitAsync(deadline.Token); }
        finally { close.Cancel(); }
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>slow);
        Assert.Equal(new[]{1},store.ReadSeasons(title));

        using var retryHandler=new Details(wait:false);
        using var retryClient=new HttpClient(retryHandler);
        await using var retry=store.ReadSeriesDetailsAsync(title,deadline.Token,retryClient).GetAsyncEnumerator();
        Assert.True(await retry.MoveNextAsync());
        Assert.Equal(new[]{1},retry.Current.Seasons);
        Assert.True(await retry.MoveNextAsync());
        Assert.Equal(new[]{1,2},retry.Current.Seasons);
        Assert.Equal(SeriesDetailStatus.Ready,retry.Current.Status);
        Assert.Equal(new[]{"7"},retryHandler.SeriesIds);
    }
}
