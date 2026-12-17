using System.Net;
using Core.Domain;
using Infrastructure;
using Xunit;

public sealed class XtreamEpisodeShapeTests
{
    sealed class Protector : ISecretProtector
    {
        public byte[] Protect(string text) => System.Text.Encoding.UTF8.GetBytes(text);
        public string Unprotect(byte[] bytes) => System.Text.Encoding.UTF8.GetString(bytes);
    }

    sealed class Source(string episodes,bool onlyAlfa=false) : HttpMessageHandler
    {
        public List<string> DetailIds { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var query=request.RequestUri!.Query.TrimStart('?').Split('&').Select(s=>s.Split('=',2))
                .ToDictionary(pair=>pair[0],pair=>pair[1]);
            string body=query.GetValueOrDefault("action") switch
            {
                null => """{"user_info":{"auth":1}}""",
                "get_series_categories" => "[]",
                "get_series" when onlyAlfa => """[{"series_id":7,"name":"Alfa"}]""",
                "get_series" => """[{"series_id":7,"name":"Alfa"},{"series_id":8,"name":"Beta"}]""",
                "get_series_info" => Detail(query["series_id"]),
                _ => throw new InvalidOperationException()
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(body)});
        }
        string Detail(string id)
        {
            DetailIds.Add(id);
            return "{\"series_id\":7,\"episodes\":" + episodes + "}";
        }
    }

    const string Endpoint="https://example.test/player_api.php?username=u&password=p";

    [Theory]
    [InlineData("""[{"id":101,"season":2,"episode_num":3,"series_id":"7","container_extension":"mkv"},{"id":102,"season":"0","episode_num":1,"container_extension":"mp4"}]""")]
    [InlineData("""{"2":[{"id":101,"episode_num":3,"container_extension":"mkv"}],"0":[{"id":102,"episode_num":1,"container_extension":"mp4"}]}""")]
    [InlineData("""[[{"id":101,"season":2,"episode_num":3,"container_extension":"mkv"}],[{"id":102,"season":0,"episode_num":1,"container_extension":"mp4"}]]""")]
    [InlineData("""{"2":{"10":{"id":101,"episode_num":3,"container_extension":"mkv"}},"0":{"20":{"id":102,"episode_num":1,"container_extension":"mp4"}}}""")]
    public async Task Selecao_consulta_so_a_serie_aberta_e_preserva_temporada_explicita(string episodes)
    {
        var folder=Directory.CreateTempSubdirectory();
        try
        {
            using var handler=new Source(episodes);
            using var client=new HttpClient(handler);
            var store=new ChannelStore(Path.Combine(folder.FullName,"catalog.db"),new Protector());
            await store.ReplaceAsync(XtreamApiSource.StreamAsync(Endpoint,client:client,deferredSeries:true,section:MediaKind.Series),
                rememberedSource:Endpoint);
            Assert.Empty(handler.DetailIds);
            var selected=Assert.Single(store.ReadSeries("Alfa","").Titles);
            await store.EnsureSeriesAsync(selected,default,client);
            await store.EnsureSeriesAsync(selected,default,client);
            Assert.Equal(new[]{"7"},handler.DetailIds);
            Assert.Equal(new[]{0,2},store.ReadSeasons(selected));
            var third=Assert.Single(store.ReadEpisodes(selected,2).Episodes);
            Assert.Equal(3,third.Episode);
            Assert.Equal("xtream|series|101",third.Channel.Key);
            Assert.Equal("xtream|series|102",Assert.Single(store.ReadEpisodes(selected,0).Episodes).Channel.Key);
        }
        finally { folder.Delete(true); }
    }

    [Theory]
    [InlineData("""{"id":101,"episode_num":1}""")]
    [InlineData("""{"id":"..","episode_num":1,"container_extension":"mp4"}""")]
    [InlineData("""{"id":101,"episode_num":1,"container_extension":"../mp4"}""")]
    [InlineData("""{"id":101,"episode_num":0,"container_extension":"mp4"}""")]
    [InlineData("""null""")]
    public async Task Detalhes_mistos_exibem_validos_preservam_cache_e_avisam_apos_reabrir(string invalid)
    {
        var folder=Directory.CreateTempSubdirectory();
        try
        {
            var path=Path.Combine(folder.FullName,"catalog.db");
            var store=new ChannelStore(path,new Protector());
            async IAsyncEnumerable<Channel> Seed()
            {
                await Task.Yield();
                yield return new("xtream|series|101","Alfa S01E01","Séries","https://example.test/101.mp4",Kind:MediaKind.Series);
                yield return new("xtream|series-index|7","Alfa","Séries","",Kind:MediaKind.Series);
            }
            await store.ReplaceAsync(Seed(),rememberedSource:Endpoint);
            store.SaveProgress("xtream|series|101",new(12000,60000));
            store.ToggleFavorite("xtream|series|101");
            var title=Assert.Single(store.ReadSeries("Alfa","").Titles);
            using var handler=new Source("{\"1\":["+invalid+""",{"id":102,"episode_num":2,"container_extension":"mkv"}]}""");
            using var client=new HttpClient(handler);
            await using (var entry=store.ReadSeriesDetailsAsync(title,client:client).GetAsyncEnumerator())
            {
                Assert.True(await entry.MoveNextAsync());
                Assert.Equal(SeriesDetailStatus.Updating,entry.Current.Status);
                Assert.Empty(handler.DetailIds);
                Assert.True(await entry.MoveNextAsync());
                Assert.Equal(SeriesDetailStatus.Partial,entry.Current.Status);
                Assert.False(await entry.MoveNextAsync());
            }
            var reopened=new ChannelStore(path,new Protector());
            var rows=reopened.ReadEpisodes(title,1).Episodes;
            Assert.Equal(new[]{"xtream|series|101","xtream|series|102"},rows.Select(r=>r.Channel.Key));
            Assert.True(rows[0].Channel.Favorite);
            Assert.Equal(new PlaybackProgress(12000,60000),rows[0].Channel.Progress);
            Assert.EndsWith("/102.mkv",reopened.Url(rows[1].Channel));
            await using var cached=reopened.ReadSeriesDetailsAsync(title,client:client).GetAsyncEnumerator();
            Assert.True(await cached.MoveNextAsync());
            Assert.Equal(SeriesDetailStatus.Partial,cached.Current.Status);
            Assert.False(await cached.MoveNextAsync());
            Assert.False(await reopened.SyncNextSeriesAsync("",default,client));
            Assert.Equal(new[]{"7"},handler.DetailIds);
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public async Task Homonimos_no_mesmo_grupo_nao_mesclam_episodios_de_ids_distintos()
    {
        var folder=Directory.CreateTempSubdirectory();
        try
        {
            var store=new ChannelStore(Path.Combine(folder.FullName,"catalog.db"),new Protector());
            async IAsyncEnumerable<Channel> Seed()
            {
                await Task.Yield();
                foreach (var id in new[]{7,8})
                    yield return new($"xtream|series-index|{id}","Alfa","Séries","",Kind:MediaKind.Series);
            }
            await store.ReplaceAsync(Seed(),rememberedSource:Endpoint);
            using var handler=new Source("""{"1":[{"id":101,"episode_num":1,"container_extension":"mp4"}]}""");
            using var client=new HttpClient(handler);
            var selected=Assert.Single(store.ReadSeries("Alfa","").Titles);
            await using var open=store.ReadSeriesDetailsAsync(selected,client:client).GetAsyncEnumerator();
            Assert.True(await open.MoveNextAsync());
            Assert.Equal(SeriesDetailStatus.Ambiguous,open.Current.Status);
            Assert.Empty(open.Current.Seasons);
            Assert.False(await open.MoveNextAsync());
            await store.EnsureSeriesAsync(selected,default,client);
            Assert.False(await store.SyncNextSeriesAsync("",default,client));
            Assert.Empty(handler.DetailIds);
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public async Task Detalhes_ocultam_dados_legados_mesclados_sem_apaga_los()
    {
        var folder=Directory.CreateTempSubdirectory();
        try
        {
            var store=new ChannelStore(Path.Combine(folder.FullName,"catalog.db"),new Protector());
            async IAsyncEnumerable<Channel> Seed()
            {
                await Task.Yield();
                yield return new("xtream|series-index|7","Alfa","Séries","",Kind:MediaKind.Series);
                yield return new("xtream|series-index|8","Alfa","Séries","",Kind:MediaKind.Series);
                yield return new("xtream|series|101","Alfa S01E01","Séries","https://example.test/101.mp4",
                    Kind:MediaKind.Series,Metadata:new("Resumo de um legado",2020));
                yield return new("xtream|series|211","Alfa S02E01","Séries","https://example.test/211.mp4",Kind:MediaKind.Series);
            }
            await store.ReplaceAsync(Seed(),rememberedSource:Endpoint);
            store.ToggleFavorite("xtream|series|101");
            store.SaveProgress("xtream|series|101",new(12000,60000));
            var selected=Assert.Single(store.ReadSeries("Alfa","").Titles);
            using var handler=new Source("""{"1":[{"id":101,"episode_num":1,"container_extension":"mp4"}]}""");
            using var client=new HttpClient(handler);
            Assert.Equal(new[]{1,2},store.ReadSeasons(selected));

            await using var open=store.ReadSeriesDetailsAsync(selected,client:client).GetAsyncEnumerator();
            Assert.True(await open.MoveNextAsync());
            Assert.Equal(SeriesDetailStatus.Ambiguous,open.Current.Status);
            Assert.Empty(open.Current.Seasons);
            Assert.Null(open.Current.Metadata);
            Assert.False(await open.MoveNextAsync());
            Assert.Empty(handler.DetailIds);

            Assert.Equal(new[]{1,2},store.ReadSeasons(selected));
            var kept=Assert.Single(store.ReadEpisodes(selected,1).Episodes).Channel;
            Assert.Equal("xtream|series|101",kept.Key);
            Assert.True(kept.Favorite);
            Assert.Equal(new PlaybackProgress(12000,60000),kept.Progress);
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public async Task Importacao_integral_incompleta_nao_substitui_biblioteca_anterior()
    {
        var folder=Directory.CreateTempSubdirectory();
        try
        {
            var store=new ChannelStore(Path.Combine(folder.FullName,"catalog.db"),new Protector());
            store.Replace(new[]{new Channel("guardado","Alfa S01E03","Séries","https://example.test/3.mp4",Kind:MediaKind.Series)});
            using var handler=new Source("""{"1":[{"id":101,"episode_num":1},{"id":102,"episode_num":2,"container_extension":"mp4"}]}""",onlyAlfa:true);
            using var client=new HttpClient(handler);
            await Assert.ThrowsAsync<FormatException>(()=>store.ReplaceAsync(XtreamApiSource.StreamAsync(Endpoint,
                client:client,section:MediaKind.Series),importSource:Endpoint));
            var saved=Assert.Single(store.ReadSeries("Alfa","").Titles);
            Assert.Equal("guardado",Assert.Single(store.ReadEpisodes(saved,1).Episodes).Channel.Key);
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public async Task Detalhe_ignora_id_repetido_mas_preserva_variantes_com_ids_diferentes()
    {
        using var handler=new Source("""{"1":[{"id":101,"episode_num":1,"title":"Original","container_extension":"mp4"},{"id":"101","episode_num":"1","title":"Cópia","container_extension":"MP4"},{"id":102,"episode_num":1,"title":"Versão alternativa","container_extension":"mkv"}]}""");
        using var client=new HttpClient(handler);
        var episodes=await XtreamApiSource.FetchSeriesEpisodesAsync(Endpoint,"7","Alfa","Séries","",
            new ContentMetadata(),default,client);
        Assert.Equal(new[]{"xtream|series|101","xtream|series|102"},episodes.Select(e=>e.Key));
        Assert.Equal(new[]{"Alfa S01E01 · Original","Alfa S01E01 · Versão alternativa"},episodes.Select(e=>e.Name));
        Assert.Equal(new[]{"7"},handler.DetailIds);
    }

    [Theory]
    [InlineData("""[{"id":1,"episode_num":1,"container_extension":"mp4"}]""")]
    [InlineData("""{"1":[{"id":1,"episode_num":1,"container_extension":"mp4"},{"id":2,"series_id":"8","episode_num":2,"container_extension":"mp4"}]}""")]
    [InlineData("""{"2":{"3":{"id":101,"container_extension":"mp4"}}}""")]
    [InlineData("""{"1":[{"id":7,"episode_num":1,"container_extension":"mp4"},{"id":7,"episode_num":2,"container_extension":"mp4"}]}""")]
    [InlineData("""{"1":[{"id":7,"episode_num":1,"container_extension":"mp4"},{"id":7,"episode_num":1,"container_extension":"mkv"}]}""")]
    public async Task Nao_publica_resultado_parcial_com_temporada_ausente_ou_identidade_divergente(string episodes)
    {
        var folder=Directory.CreateTempSubdirectory();
        try
        {
            using var handler=new Source(episodes);
            using var client=new HttpClient(handler);
            var store=new ChannelStore(Path.Combine(folder.FullName,"catalog.db"),new Protector());
            await store.ReplaceAsync(XtreamApiSource.StreamAsync(Endpoint,client:client,deferredSeries:true,section:MediaKind.Series),
                rememberedSource:Endpoint);
            var selected=Assert.Single(store.ReadSeries("Alfa","").Titles);
            await Assert.ThrowsAsync<FormatException>(()=>store.EnsureSeriesAsync(selected,default,client));
            Assert.Empty(store.ReadSeasons(selected));
            Assert.Equal(new[]{"7"},handler.DetailIds);
        }
        finally { folder.Delete(true); }
    }
}
