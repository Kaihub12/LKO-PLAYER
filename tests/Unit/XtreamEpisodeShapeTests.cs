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

    sealed class Source(string episodes) : HttpMessageHandler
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
