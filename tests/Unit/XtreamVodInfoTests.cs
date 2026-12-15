using System.Net;
using Infrastructure;
using Xunit;

public sealed class XtreamVodInfoTests
{
    const string Source="https://example.test/base/get.php?username=u&password=p&type=m3u_plus&output=ts";
    const string Movie="https://example.test/base/movie/u/p/123.mp4";
    [Theory]
    [InlineData("https://example.test/base/movie/u/p/123.mp4",true)]
    [InlineData("https://other.test/base/movie/u/p/123.mp4",false)]
    [InlineData("https://example.test/base/movie/u/other/123.mp4",false)]
    [InlineData("https://example.test/base/live/u/p/123.ts",false)]
    [InlineData("https://example.test/base/movie/u/p/abc.mp4",false)]
    public void Consulta_somente_filme_da_mesma_fonte(string media,bool expected)
    {
        var endpoint = XtreamApiSource.MovieInfoEndpoint(Source,media,false);
        Assert.Equal(expected,endpoint is not null);
        if (expected) Assert.EndsWith("&action=get_vod_info&vod_id=123",endpoint);
    }
    [Fact] public void Http_exige_consentimento()
    {
        Assert.Null(XtreamApiSource.MovieInfoEndpoint(Source.Replace("https:","http:"),Movie.Replace("https:","http:"),false));
        Assert.NotNull(XtreamApiSource.MovieInfoEndpoint(Source.Replace("https:","http:"),Movie.Replace("https:","http:"),true));
    }
    sealed class Fake : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            Assert.EndsWith("&action=get_vod_info&vod_id=123",request.RequestUri!.Query);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content=new StringContent(
                """{"info":{"movie_image":"/images/poster.jpg","plot":"Sinopse","releasedate":"2024-01-02"}}""") });
        }
    }
    sealed class Alternate : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content=new StringContent(
                """{"info":{"plot":"Sinopse"},"movie_data":{"stream_icon":"images/poster.webp","year":"2024"}}""") });
    }
    [Fact] public async Task Consulta_capa_alternativa_em_movie_data()
    {
        using var client=new HttpClient(new Alternate());
        var info=Assert.IsType<ProviderMovieInfo>(await XtreamApiSource.FetchMovieInfoAsync(Source,Movie,false,client:client));
        Assert.Equal("https://example.test/base/images/poster.webp",info.Artwork);
        Assert.Equal(2024,info.Metadata.Year);
    }

    [Fact] public async Task Consulta_detalhes_quando_solicitado()
    {
        using var client = new HttpClient(new Fake());
        var info = Assert.IsType<ProviderMovieInfo>(await XtreamApiSource.FetchMovieInfoAsync(Source,Movie,false,client:client));
        Assert.Equal("https://example.test/images/poster.jpg",info.Artwork);
        Assert.Equal("Sinopse",info.Metadata.Synopsis);
        Assert.Equal(2024,info.Metadata.Year);
    }
}
