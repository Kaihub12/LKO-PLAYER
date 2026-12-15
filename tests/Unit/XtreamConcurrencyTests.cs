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
                    await Task.Delay(id=="1"?100:40,ct);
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
