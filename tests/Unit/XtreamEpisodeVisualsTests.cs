using System.Net;
using System.Text;
using Core.Domain;
using Infrastructure;
using Xunit;

public sealed class XtreamEpisodeVisualsTests
{
    sealed class Body(string json):HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r,CancellationToken token) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(json)});
    }
    sealed class Protector:ISecretProtector
    {
        public byte[] Protect(string text)=>Encoding.UTF8.GetBytes(text).Select(x=>(byte)(x^0x65)).ToArray();
        public string Unprotect(byte[] bytes)=>Encoding.UTF8.GetString(bytes.Select(x=>(byte)(x^0x65)).ToArray());
    }

    const string Source="https://example.test/player_api.php?username=fixture&password=fixture";
    static async Task<List<Channel>> Read(string json,string source=Source)
    {
        using var client=new HttpClient(new Body(json));
        return await XtreamApiSource.FetchSeriesEpisodesAsync(source,"4","Alfa","Drama","",new ContentMetadata(),default,client);
    }

    [Fact]
    public async Task Separa_poster_fundo_e_miniatura_ate_o_detalhe_no_banco()
    {
        const string fixture="""
            {"info":{"series_id":4,"cover":"/poster.png","backdrop_path":[false,"0","/wide.jpg"]},
             "episodes":{"1":[{"id":7,"episode_num":1,"container_extension":"mp4","info":{"movie_image":"/one.jpg"}},
                              {"id":8,"episode_num":2,"container_extension":"mp4","info":{"movie_image":"/two.jpg"}}]}}
            """;
        var folder=Directory.CreateTempSubdirectory();
        try
        {
            var db=new ChannelStore(Path.Combine(folder.FullName,"a.db"),new Protector());
            db.Replace(await Read(fixture));
            var series=Assert.Single(db.ReadSeries("","").Titles);
            Assert.Equal("https://example.test/poster.png",db.ArtworkFor(series));
            var eps=db.ReadEpisodes(series,1).Episodes;
            var one=Assert.IsType<DetailVisuals>(db.ReadDetails(eps[0].Channel)!.Visuals);
            var two=Assert.IsType<DetailVisuals>(db.ReadDetails(eps[1].Channel)!.Visuals);
            Assert.Equal("https://example.test/one.jpg",one.Thumbnail);
            Assert.Equal("https://example.test/two.jpg",two.Thumbnail);
            Assert.Equal("https://example.test/wide.jpg",one.Backdrop);
            Assert.Equal(one.BackdropIdentity,two.BackdropIdentity);
            Assert.NotEqual(one.ThumbnailIdentity,two.ThumbnailIdentity);
            Assert.DoesNotContain("fixture",one.BackdropIdentity);
            db.Replace(await Read(fixture,Source.Replace("username=fixture","username=outro")));
            var changed=Assert.IsType<DetailVisuals>(db.ReadDetails(db.ReadEpisodes(series,1).Episodes[0].Channel)!.Visuals);
            Assert.NotEqual(one.BackdropIdentity,changed.BackdropIdentity);
        }
        finally {folder.Delete(true);}
    }

    [Fact]
    public async Task Repara_somente_a_serie_nativa_selecionada_sem_reimportar_ou_perder_atividade()
    {
        var folder=Directory.CreateTempSubdirectory();
        const string input="""
            {"info":{"series_id":4,"cover":"/p","backdrop_path":["/bg"]},"episodes":{"1":[
            {"id":7,"episode_num":1,"container_extension":"mp4","info":{"movie_image":"/thumb"}},
            {"id":9,"episode_num":3,"container_extension":"mp4","info":{"movie_image":"/neverinsert"}}]}}
            """;
        try
        {
            var db=new ChannelStore(Path.Combine(folder.FullName,"old.db"),new Protector());
            async IAsyncEnumerable<Channel> Old()
            {
                await Task.Yield();
                yield return new("xtream|series-index|4","Alfa","Drama","",Kind:MediaKind.Series);
                yield return new("xtream|series-index|5","Beta","Drama","",Kind:MediaKind.Series);
                yield return new("xtream|series|7","Alfa S01E01","Drama","https://example.test/series/fixture/fixture/7.mp4",Kind:MediaKind.Series);
                yield return new("xtream|series|8","Beta S01E01","Drama","https://example.test/series/fixture/fixture/8.mp4",Kind:MediaKind.Series);
            }
            await db.ReplaceAsync(Old(),rememberedSource:Source);
            db.SaveProgress("xtream|series|7",new PlaybackProgress(10000,50000));
            var alfa=Assert.Single(db.ReadSeries("Alfa","").Titles);
            using var client=new HttpClient(new Body(input));
            var repair=await db.RepairSeriesVisualsAsync(alfa,false,client:client);
            Assert.True(repair.Identified);
            Assert.Equal(1,repair.Episodes);
            Assert.Equal("https://example.test/p",db.ArtworkFor(alfa));
            var ep=Assert.Single(db.ReadEpisodes(alfa,1).Episodes).Channel;
            Assert.Equal(10000,ep.Progress!.PositionMs);
            Assert.Equal("https://example.test/thumb",db.ReadDetails(ep)!.Visuals!.Thumbnail);
            var beta=Assert.Single(db.ReadSeries("Beta","").Titles);
            Assert.Null(db.ReadDetails(Assert.Single(db.ReadEpisodes(beta,1).Episodes).Channel)!.Visuals);
            db.ForgetCatalogSource();
            Assert.False((await db.RepairSeriesVisualsAsync(alfa,false,client:client)).Identified);
        }
        finally {folder.Delete(true);}
    }

    [Fact]
    public async Task Nao_oferece_episodio_de_outra_serie_quando_a_divergencia_esta_nos_metadados()
    {
        var row=Assert.Single(await Read("""
            {"episodes":{"1":[{"id":7,"episode_num":1,"container_extension":"mp4",
            "info":{"series_id":9,"movie_image":"/wrong.jpg"}},
            {"id":8,"episode_num":2,"container_extension":"mp4",
            "info":{"series_id":4,"movie_image":"/correct.jpg"}}]}}
            """));
        Assert.Equal("xtream|series|8",row.Key);
        Assert.Equal("https://example.test/correct.jpg",row.Visuals!.Thumbnail);
    }

    [Theory]
    [InlineData("4","/wide.jpg","/ep.jpg","https://example.test/ep.jpg")]
    [InlineData("4","/wide.jpg","file:///local.jpg",null)]
    public async Task Fundo_ou_frame_nao_substituem_poster_e_imagens_invalidas_nao_vazam(string nestedSeries,string bg,string thumb,string? expected)
    {
        var row=Assert.Single(await Read($$$"""
            {"info":{"backdrop_path":["{{{bg}}}"]},"episodes":{"1":[{"id":7,"episode_num":1,"container_extension":"mp4",
            "info":{"series_id":"{{{nestedSeries}}}","movie_image":"{{{thumb}}}"}}]}}
            """));
        Assert.Empty(row.Artwork);
        Assert.Equal("https://example.test/wide.jpg",row.Visuals!.Backdrop);
        Assert.Equal(expected??"",row.Visuals.Thumbnail);
    }
}
