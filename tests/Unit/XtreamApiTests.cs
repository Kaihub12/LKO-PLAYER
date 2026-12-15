using System.Net;
using Core.Domain;
using Infrastructure;
using Xunit;

public sealed class XtreamApiTests
{
    sealed class Fake : HttpMessageHandler
    {
        public List<string> Actions { get; } = [];
        public bool Reject { get; init; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            var query = request.RequestUri!.Query;
            var action = query.Split('&').FirstOrDefault(x=>x.StartsWith("action="))?[7..] ?? "";
            Actions.Add(action);
            string json = action switch
            {
                "" => Reject ? """{"user_info":{"auth":0}}""" : """{"user_info":{"auth":1}}""",
                "get_live_categories" => """[{"category_id":"1","category_name":"Notícias"}]""",
                "get_live_streams" => """[{"stream_id":11,"name":"Canal","category_id":1,"stream_icon":"https://example.test/logo.png","epg_channel_id":"epg"}]""",
                "get_vod_categories" => """[{"category_id":2,"category_name":"Drama"}]""",
                "get_vod_streams" => """[{"stream_id":"22","name":"Filme","category_id":"2","container_extension":"mp4","stream_icon":"","movie_image":"/images/poster.jpg","plot":"Sinopse","year":"2020"}]""",
                "get_series_categories" => """[{"category_id":"3","category_name":"Séries"}]""",
                "get_series" => """[{"series_id":33,"name":"Série","category_id":"3","cover":"https://example.test/cover.jpg"}]""",
                "get_series_info" => """{"info":{"plot":"História"},"episodes":{"1":[{"id":"44","episode_num":2,"title":"Piloto","container_extension":"mkv"}]}}""",
                _ => throw new InvalidOperationException()
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(json)});
        }
    }

    [Fact]
    public async Task Importa_tipos_categorias_capas_e_episodios()
    {
        using var handler = new Fake();
        using var client = new HttpClient(handler);
        var source = XtreamApiSource.CreateLocation("https://example.test/base/","u&x","p+q");
        var rows = new List<Channel>();
        await foreach (var row in XtreamApiSource.StreamAsync(source,client:client)) rows.Add(row);
        Assert.Equal(new[]{MediaKind.Live,MediaKind.Movie,MediaKind.Series},rows.Select(x=>x.Kind));
        Assert.Equal("Notícias",rows[0].Group);
        Assert.Equal("epg",rows[0].TvgId);
        Assert.Equal("https://example.test/base/live/u%26x/p%2Bq/11.ts",rows[0].Url);
        Assert.Equal("https://example.test/images/poster.jpg",rows[1].Artwork);
        Assert.Equal("Sinopse",rows[1].Metadata!.Synopsis);
        Assert.Equal(2020,rows[1].Metadata!.Year);
        Assert.Equal("https://example.test/cover.jpg",rows[2].Artwork);
        Assert.Equal("História",rows[2].Metadata!.Synopsis);
        Assert.Equal(new EpisodeIdentity("Série",1,2),SeriesEpisode.Parse(rows[2].Name));
        Assert.Equal("xtream|series|44",rows[2].Key);
        Assert.EndsWith("/44.mkv",rows[2].Url);
        Assert.Equal(8,handler.Actions.Count);
    }

    [Fact]
    public async Task Autenticacao_recusada_nao_importa_catalogo()
    {
        using var handler = new Fake{Reject=true};
        using var client = new HttpClient(handler);
        var error = await Assert.ThrowsAsync<HttpRequestException>(async () =>
        {
            await foreach (var row in XtreamApiSource.StreamAsync(XtreamApiSource.CreateLocation("https://example.test","u","p"),client:client)) { }
        });
        Assert.Equal(HttpStatusCode.Unauthorized,error.StatusCode);
        Assert.Single(handler.Actions);
    }

    [Fact]
    public void Fonte_nativa_nao_aceita_http_sem_consentimento()
    {
        Assert.Throws<FormatException>(()=>XtreamApiSource.CreateLocation("http://example.test","u","p"));
        Assert.True(XtreamApiSource.IsLocation(XtreamApiSource.CreateLocation("http://example.test","u","p",true)));
        Assert.False(XtreamApiSource.IsLocation(XtreamPlaylist.Create("https://example.test","u","p")));
    }
}
