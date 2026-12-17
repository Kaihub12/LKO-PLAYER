using System.Net;
using System.Collections.Concurrent;
using Infrastructure;
using Core.Domain;
using Xunit;

public sealed class XtreamConcurrencyTests
{
    sealed class Fake : HttpMessageHandler
    {
        int _active,_peak;
        public int Peak => Volatile.Read(ref _peak);
        public bool Fail { get; init; }
        public Func<string, CancellationToken, Task>? BeforeDetail { get; init; }
        public ConcurrentBag<string> Requested { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            var fields = request.RequestUri!.Query.TrimStart('?').Split('&')
                .Select(p=>p.Split('=',2)).ToDictionary(p=>p[0],p=>p[1]);
            var action=fields.GetValueOrDefault("action","");
            string json=action switch
            {
                ""=>"""{"user_info":{"auth":1}}""",
                "get_live_categories" or "get_live_streams" or "get_vod_categories" or "get_vod_streams" => "[]",
                "get_series_categories"=>"""[{"category_id":1,"category_name":"Series"}]""",
                "get_series"=>System.Text.Json.JsonSerializer.Serialize(Enumerable.Range(1,7).Select(i=>new {series_id=i,name="Series "+i,category_id=1})),
                _=>""
            };
            if (action=="get_series_info")
            {
                var id=fields["series_id"];
                Requested.Add(id);
                var active=Interlocked.Increment(ref _active);
                int prev;
                do { prev=Volatile.Read(ref _peak); if (active<=prev) break; }
                while (Interlocked.CompareExchange(ref _peak,active,prev)!=prev);
                try
                {
                    if (BeforeDetail is not null) await BeforeDetail(id, ct);
                    else await Task.Delay(id=="1"?100:40,ct);
                    if (Fail && id=="2") return new(HttpStatusCode.ServiceUnavailable);
                    json = """{"episodes":{"1":[{"id":""" + id + ""","episode_num":1,"container_extension":"mp4"}]}}""";
                }
                finally { Interlocked.Decrement(ref _active); }
            }
            return new(HttpStatusCode.OK){Content=new StringContent(json)};
        }
    }

    [Fact]
    public async Task Catalogo_basico_nao_consulta_episodios()
    {
        using var handler=new Fake();
        using var client=new HttpClient(handler);
        var source=XtreamApiSource.CreateLocation("https://example.test","u","p");
        var rows=new List<Channel>();
        await foreach(var row in XtreamApiSource.StreamAsync(source,client:client,deferredSeries:true)) rows.Add(row);
        Assert.Empty(handler.Requested);
        Assert.Equal(7,rows.Count);
        Assert.All(rows,r=>Assert.StartsWith("xtream|series-index|",r.Key));
    }

    sealed class Protector : ISecretProtector
    {
        public byte[] Protect(string text) => System.Text.Encoding.UTF8.GetBytes(text);
        public string Unprotect(byte[] data) => System.Text.Encoding.UTF8.GetString(data);
    }

    [Fact]
    public async Task Fila_prioriza_busca_persiste_e_preserva_historico()
    {
        var dir=Directory.CreateTempSubdirectory();
        try
        {
            using var handler=new Fake();
            using var client=new HttpClient(handler);
            var source=XtreamApiSource.CreateLocation("https://example.test","u","p");
            var path=Path.Combine(dir.FullName,"catalog.db");
            var store=new ChannelStore(path,new Protector());
            store.Replace([new("xtream|series|7","Series 7 S01E01","Series","https://example.test/series/7",Kind:MediaKind.Series)]);
            store.ToggleFavorite("xtream|series|7");
            store.RecordPlayed("xtream|series|7");
            store.SaveProgress("xtream|series|7",new(1000,5000));
            Assert.Equal(7L,await store.ReplaceAsync(XtreamApiSource.StreamAsync(source,client:client,deferredSeries:true),rememberedSource:source));
            Assert.Empty(handler.Requested);
            Assert.Equal(7,store.ReadSeries("","").Titles.Count);
            var title=Assert.Single(store.ReadSeries("Series 7","").Titles);
            Assert.Equal(0,title.Episodes);
            Assert.True(store.SetSeriesFavorite(title,true));
            Assert.True(await store.SyncNextSeriesAsync("Series 7",CancellationToken.None,client));
            Assert.Equal("7",Assert.Single(handler.Requested));
            store=new ChannelStore(path,new Protector());
            title=Assert.Single(store.ReadSeries("Series 7","",favorites:true).Titles);
            Assert.Equal(1,title.Episodes);
            await store.EnsureSeriesAsync(title,CancellationToken.None,client);
            Assert.Single(handler.Requested);
            var episode=Assert.Single(store.ReadEpisodes(title,1).Episodes);
            Assert.True(episode.Channel.Favorite);
            Assert.Equal(new PlaybackProgress(1000,5000),episode.Channel.Progress);
            Assert.Single(store.Search("","",false,10,recents:true));
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public async Task Reimportacao_da_mesma_fonte_restaura_atividade_ao_ressincronizar_episodios()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            using var handler = new Fake();
            using var client = new HttpClient(handler);
            var source = XtreamApiSource.CreateLocation("https://example.test","u","p");
            var path = Path.Combine(dir.FullName,"catalog.db");
            var store = new ChannelStore(path,new Protector());
            Task<long> Refresh() => store.ReplaceAsync(
                XtreamApiSource.StreamAsync(source,client:client,deferredSeries:true),rememberedSource:source);

            await Refresh();
            var title = Assert.Single(store.ReadSeries("Series 7","").Titles);
            Assert.True(store.SetSeriesFavorite(title,true));
            await store.EnsureSeriesAsync(title,default,client);
            var original = Assert.Single(store.ReadEpisodes(title,1).Episodes).Channel;
            var position = new PlaybackProgress(12000,48000);
            store.ToggleFavorite(original.Key);
            store.RecordPlayed(original.Key);
            store.SaveProgress(original.Key,position);

            // Falha depois de iniciar a troca não deve invalidar o catálogo anterior.
            await Assert.ThrowsAsync<FormatException>(() => store.ReplaceAsync(
                Titles("A","B"),rememberedSource:source));
            Assert.Equal(position, Assert.Single(store.ReadContinueWatching()).Progress);

            await Refresh();
            Assert.Single(handler.Requested);
            store = new ChannelStore(path,new Protector());
            var favorite = Assert.Single(store.ReadSeries("","",favorites:true).Titles);
            Assert.Equal(title.Title, favorite.Title);
            Assert.Equal(position, store.LoadProgress(original.Key));
            await store.EnsureSeriesAsync(favorite,default,client);
            var resumed = Assert.Single(store.ReadContinueWatching());
            Assert.Equal(original.Key,resumed.Key);
            Assert.Equal(position,resumed.Progress);
            Assert.True(resumed.Favorite);
            Assert.Equal(resumed,Assert.Single(store.Search("","",true,10,recents:true)));
            Assert.Equal(resumed,store.Summary().LastPlayed);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public async Task Selecao_concorrente_compartilha_consulta()
    {
        var dir=Directory.CreateTempSubdirectory();
        try
        {
            using var handler=new Fake();
            using var client=new HttpClient(handler);
            var source=XtreamApiSource.CreateLocation("https://example.test","u","p");
            var store=new ChannelStore(Path.Combine(dir.FullName,"catalog.db"),new Protector());
            await store.ReplaceAsync(XtreamApiSource.StreamAsync(source,client:client,deferredSeries:true),rememberedSource:source);
            var title=Assert.Single(store.ReadSeries("Series 1","").Titles);
            await Task.WhenAll(store.EnsureSeriesAsync(title,CancellationToken.None,client),
                store.EnsureSeriesAsync(title,CancellationToken.None,client));
            Assert.Equal("1",Assert.Single(handler.Requested));
            Assert.Single(store.ReadEpisodes(title,1).Episodes);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public async Task Capa_lenta_nao_bloqueia_selecao_e_cancelamento_permite_retomada()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            using var viewport = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
            var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var handler = new Fake
            {
                BeforeDetail = (id, token) => id == "1" && started.TrySetResult()
                    ? Task.Delay(Timeout.Infinite, token) : Task.CompletedTask
            };
            using var client = new HttpClient(handler);
            var source = XtreamApiSource.CreateLocation("https://example.test","u","p");
            var store = new ChannelStore(Path.Combine(dir.FullName,"catalog.db"), new Protector());
            await store.ReplaceAsync(XtreamApiSource.StreamAsync(source,client:client,deferredSeries:true),rememberedSource:source);
            var page = store.ReadSeries("","").Titles;
            var cover = store.EnsureSeriesArtworkAsync(page[0], viewport.Token, client);
            await started.Task.WaitAsync(stop.Token);
            await store.EnsureSeriesAsync(page[1], stop.Token, client);
            Assert.Equal(2, handler.Peak);
            viewport.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cover);
            Assert.Empty(store.ReadSeasons(page[0]));
            Assert.Single(store.ReadSeasons(page[1]));
            Assert.True(await store.SyncNextSeriesAsync("Series 1", stop.Token, client));
            Assert.Single(store.ReadSeasons(page[0]));
            Assert.Equal(2, handler.Requested.Count(id => id == "1"));
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public async Task Reabrir_serie_aguarda_consulta_cancelada_sem_bloquear_outra_serie()
    {
        var dir=Directory.CreateTempSubdirectory();
        try
        {
            using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(12));
            using var viewport=CancellationTokenSource.CreateLinkedTokenSource(deadline.Token);
            var firstStarted=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var cancelObserved=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var releaseFirst=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var prematureRetry=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var handler=new Fake
            {
                BeforeDetail=async (id,token) =>
                {
                    if (id!="1") return;
                    if (firstStarted.TrySetResult())
                    {
                        try { await Task.Delay(Timeout.Infinite,token); }
                        catch (OperationCanceledException) when (token.IsCancellationRequested)
                        {
                            cancelObserved.TrySetResult();
                            await releaseFirst.Task.WaitAsync(deadline.Token);
                            throw;
                        }
                    }
                    else if (!releaseFirst.Task.IsCompleted) prematureRetry.TrySetResult();
                }
            };
            using var client=new HttpClient(handler);
            var source=XtreamApiSource.CreateLocation("https://example.test","u","p");
            var store=new ChannelStore(Path.Combine(dir.FullName,"catalog.db"),new Protector());
            await store.ReplaceAsync(XtreamApiSource.StreamAsync(source,client:client,deferredSeries:true),rememberedSource:source);
            var first=Assert.Single(store.ReadSeries("Series 1","").Titles);
            var second=Assert.Single(store.ReadSeries("Series 2","").Titles);
            var old=store.EnsureSeriesArtworkAsync(first,viewport.Token,client);
            Task reopen=Task.CompletedTask;
            try
            {
                await firstStarted.Task.WaitAsync(deadline.Token);
                viewport.Cancel();
                await cancelObserved.Task.WaitAsync(deadline.Token);
                reopen=store.EnsureSeriesAsync(first,deadline.Token,client);
                await store.EnsureSeriesAsync(second,deadline.Token,client);
                Assert.Single(store.ReadSeasons(second));
                await Task.WhenAny(prematureRetry.Task,Task.Delay(300,deadline.Token));
                Assert.False(prematureRetry.Task.IsCompleted);
                Assert.Equal(1,handler.Requested.Count(id=>id=="1"));
            }
            finally
            {
                viewport.Cancel();
                releaseFirst.TrySetResult();
                await Task.WhenAll(old,reopen).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
            }
            await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>old);
            await reopen;
            Assert.Single(store.ReadSeasons(first));
            Assert.Equal(2,handler.Requested.Count(id=>id=="1"));
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public async Task Capa_respeita_retry_persistente_e_selecao_explicita_pode_tentar_antes()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            using var handler = new Fake { Fail = true };
            using var client = new HttpClient(handler);
            var source = XtreamApiSource.CreateLocation("https://example.test","u","p");
            var path = Path.Combine(dir.FullName,"catalog.db");
            var store = new ChannelStore(path,new Protector());
            await store.ReplaceAsync(XtreamApiSource.StreamAsync(source,client:client,deferredSeries:true),rememberedSource:source);
            var title = Assert.Single(store.ReadSeries("Series 2","").Titles);
            await Assert.ThrowsAsync<HttpRequestException>(() => store.EnsureSeriesArtworkAsync(title, default, client));
            store = new ChannelStore(path,new Protector());
            await store.EnsureSeriesArtworkAsync(title, default, client);
            Assert.Single(handler.Requested);
            await Assert.ThrowsAsync<HttpRequestException>(() => store.EnsureSeriesAsync(title, default, client));
            Assert.Equal(2, handler.Requested.Count);
        }
        finally { dir.Delete(true); }
    }

    static async IAsyncEnumerable<Channel> Titles(params string[] names)
    {
        await Task.Yield();
        foreach (var name in names)
            yield return new("xtream|series-index|1", name, "Series", "", Kind: MediaKind.Series,
                Metadata: new("Sinopse", 2025));
    }

    [Fact]
    public async Task Indice_deduplica_repeticoes_rejeita_conflitos_e_descarta_resposta_de_outra_geracao()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var handler = new Fake
            {
                BeforeDetail = (_, token) => { started.TrySetResult(); return release.Task.WaitAsync(token); }
            };
            using var client = new HttpClient(handler);
            var source = XtreamApiSource.CreateLocation("https://example.test","u","p");
            var store = new ChannelStore(Path.Combine(dir.FullName,"catalog.db"),new Protector());
            Assert.Equal(1, await store.ReplaceAsync(Titles("A","A"),rememberedSource:source));
            await Assert.ThrowsAsync<FormatException>(() => store.ReplaceAsync(Titles("B","C"),rememberedSource:source));
            var title = Assert.Single(store.ReadSeries("","").Titles);
            Assert.Equal("A", title.Title);
            Assert.Equal(new ContentMetadata("Sinopse", 2025), store.ReadSeriesMetadata(title));
            var old = store.SyncNextSeriesAsync("", stop.Token, client);
            await started.Task.WaitAsync(stop.Token);
            await store.ReplaceAsync(Titles("B"),rememberedSource:source);
            release.SetResult();
            await old;
            Assert.Equal("B", Assert.Single(store.ReadSeries("","").Titles).Title);
            Assert.Empty(store.Search("","",false,10));
            Assert.True(await store.SyncNextSeriesAsync("", stop.Token, client));
            Assert.Single(store.Search("","",false,10));
            Assert.Throws<OperationCanceledException>(() => store.ReadSeries("","",token:new CancellationToken(true)));
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public async Task Episodios_em_lotes_limitados_preservam_ordem()
    {
        using var handler=new Fake();
        using var client=new HttpClient(handler);
        var source=XtreamApiSource.CreateLocation("https://example.test","u","p");
        var rows=new List<Channel>();
        await foreach(var row in XtreamApiSource.StreamAsync(source,client:client)) rows.Add(row);
        Assert.Equal(3,handler.Peak);
        Assert.Equal(7,handler.Requested.Count);
        Assert.Equal(Enumerable.Range(1,7).Select(i=>$"xtream|series|{i}"),rows.Select(r=>r.Key));
    }

    [Fact]
    public async Task Falha_interrompe_lote_sem_importar_lotes_posteriores()
    {
        using var handler=new Fake{Fail=true};
        using var client=new HttpClient(handler);
        var source=XtreamApiSource.CreateLocation("https://example.test","u","p");
        var error=await Assert.ThrowsAsync<HttpRequestException>(async ()=>
        {
            await foreach(var row in XtreamApiSource.StreamAsync(source,client:client)) { }
        });
        Assert.Equal(HttpStatusCode.ServiceUnavailable,error.StatusCode);
        Assert.InRange(handler.Requested.Count,1,3);
    }
}
