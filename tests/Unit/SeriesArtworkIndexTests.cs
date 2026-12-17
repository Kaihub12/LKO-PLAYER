using System.Net;
using System.Text;
using Core.Domain;
using Infrastructure;
using Xunit;

public sealed class SeriesArtworkIndexTests
{
    const string M3u="https://example.test/get.php?username=u&password=p&type=m3u_plus&output=ts";
    sealed class Protector : ISecretProtector
    {
        public byte[] Protect(string text)=>Encoding.UTF8.GetBytes(text);
        public string Unprotect(byte[] data)=>Encoding.UTF8.GetString(data);
    }
    sealed class Api(bool decorated=false,bool noCover=false,bool wrongId=false,CancellationTokenSource? cancelFirst=null) : HttpMessageHandler
    {
        public int CatalogCalls { get; private set; }
        public int DetailCalls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var query=request.RequestUri!.Query;
            Assert.Equal("example.test",request.RequestUri.Host);
            string json;
            if(query.Contains("action=get_series_categories"))
                json="""[{"category_id":"1","category_name":"Catálogo"}]""";
            else if(query.Contains("action=get_series_info"))
            {
                Assert.Contains("series_id=71",query);
                DetailCalls++;
                if(DetailCalls==1 && cancelFirst is not null)
                {
                    cancelFirst.Cancel();
                    token.ThrowIfCancellationRequested();
                }
                json=wrongId ? """{"info":{"series_id":"72","cover":"https://cdn.example.test/wrong.jpg"}}""" :
                    """{"info":{"series_id":"71","cover":"https://cdn.example.test/broken.jpg","cover_big":[null,"https://cdn.example.test/broken.jpg","https://cdn.example.test/large.jpg"]},"episodes":{"1":[{"id":"1","info":{"movie_image":"https://cdn.example.test/still.jpg"}}]}}""";
            }
            else if(query.Contains("action=get_series"))
            {
                CatalogCalls++;
                json="""[{"series_id":"71","name":"Obra","category_id":"1","cover":"https://cdn.example.test/show.jpg","plot":"Sinopse atualizada","year":"2024"},{"series_id":"72","name":"Ambígua","category_id":"1","cover":"https://cdn.example.test/other.jpg"},{"series_id":"73","name":"Ambígua","category_id":"1","cover":"https://cdn.example.test/other2.jpg"}]""";
            }
            else { Assert.DoesNotContain("action=",query); json="""{"user_info":{"auth":1}}"""; }
            if(noCover) json=json.Replace("https://cdn.example.test/show.jpg","");
            if(decorated) json=json.Replace("\"name\":\"Obra\"","\"name\":\"+ Obra\"");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(json)});
        }
    }

    [Fact]
    public void Reconhece_exportacao_explicita_sem_mudar_origem()
    {
        Assert.Equal("https://example.test/player_api.php?username=u&password=p",XtreamApiSource.TryPlaylistLocation(M3u));
        Assert.Null(XtreamApiSource.TryPlaylistLocation("https://example.test/list.m3u"));
        Assert.Null(XtreamApiSource.TryPlaylistLocation(M3u+"&username=other"));
        Assert.Null(XtreamApiSource.TryPlaylistLocation(M3u+"&category=1"));
    }

    [Fact]
    public async Task Repara_series_legadas_sem_reimportar_episodios_ou_perder_progresso()
    {
        var folder=Directory.CreateTempSubdirectory();
        try
        {
            var store=new CatalogLibrary(folder.FullName,new Protector()).Open(1);
            async IAsyncEnumerable<Channel> Items()
            {
                await Task.Yield();
                yield return new("old1","Obra S01E01","Séries","https://example.test/series/u/p/1.mp4",Kind:MediaKind.Series,Artwork:"https://cdn.example.test/ep1.jpg");
                yield return new("old2","Obra S01E02","Séries","https://example.test/series/u/p/2.mp4",Kind:MediaKind.Series,Artwork:"https://cdn.example.test/ep2.jpg");
                yield return new("old3","Ambígua S01E01","Séries","https://example.test/series/u/p/3.mp4",Kind:MediaKind.Series);
            }
            await store.ReplaceAsync(Items(),rememberedSource:M3u,importSource:M3u);
            var title=store.ReadSeries("Obra","").Titles.Single();
            Assert.Null(store.ArtworkFor(title));
            store.ToggleFavorite("old1");
            store.SaveProgress("old1",new PlaybackProgress(1000,5000));
            using var handler=new Api();
            using var client=new HttpClient(handler);
            Assert.Equal(1,await store.RefreshSeriesArtworkIndexAsync(false,true,client:client));
            Assert.Equal("https://cdn.example.test/show.jpg",store.ArtworkFor(title));
            Assert.Equal(new ContentMetadata("Sinopse atualizada",2024),store.ReadSeriesMetadata(title));
            Assert.Null(store.ArtworkFor(store.ReadSeries("Ambígua","").Titles.Single()));
            Assert.Equal(0,await store.RefreshSeriesArtworkIndexAsync(false,false,client:client));
            Assert.Equal(1,handler.CatalogCalls);
            Assert.Equal(2,store.ReadEpisodes(title,1).Episodes.Count);
            Assert.Equal(new PlaybackProgress(1000,5000),store.LoadProgress("old1"));
            Assert.True(store.Search("","",true,10).Single().Favorite);
            store.ForgetCatalogSource();
            Assert.Null(store.ArtworkFor(title));
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public async Task Atualiza_indice_nativo_sem_consultar_episodios_e_busca_sem_correspondencia_nao_sincroniza()
    {
        var folder=Directory.CreateTempSubdirectory();
        try
        {
            var store=new CatalogLibrary(folder.FullName,new Protector()).Open(1);
            var api=XtreamApiSource.TryPlaylistLocation(M3u)!;
            async IAsyncEnumerable<Channel> Items()
            {
                await Task.Yield();
                yield return new("xtream|series-index|71","Obra","Catálogo","","",MediaKind.Series,
                    "https://cdn.example.test/old.jpg",new ContentMetadata("Antiga",2024));
            }
            await store.ReplaceAsync(Items(),rememberedSource:api,importSource:api);
            var title=store.ReadSeries("Obra","").Titles.Single();
            using var handler=new Api();
            using var client=new HttpClient(handler);
            Assert.False(await store.SyncNextSeriesAsync("Inexistente",default,client,matchingOnly:true));
            Assert.Equal(0,handler.CatalogCalls);
            Assert.Equal(1,await store.RefreshSeriesArtworkIndexAsync(false,true,client:client));
            Assert.Equal("https://cdn.example.test/show.jpg",store.ArtworkFor(title));
            Assert.Equal(new ContentMetadata("Sinopse atualizada",2024),store.ReadSeriesMetadata(title));
            Assert.Equal(0,store.ReadSeries("Obra","").Titles.Single().Episodes);
            Assert.Equal(1,handler.CatalogCalls);
        }
        finally { folder.Delete(true); }
    }


    [Fact]
    public async Task Reparo_explicito_sem_fonte_lembrada_recupera_marcadores_sem_mudar_lista()
    {
        var folder=Directory.CreateTempSubdirectory();
        try
        {
            var store=new CatalogLibrary(folder.FullName,new Protector()).Open(1);
            async IAsyncEnumerable<Channel> Items()
            {
                await Task.Yield();
                yield return new("one","Obra S01E01","Séries","https://example.test/series/u/p/1.mp4",Kind:MediaKind.Series);
                yield return new("other","Obra S01E01","Outra origem","https://other.example.test/series/u/p/1.mp4",Kind:MediaKind.Series);
            }
            await store.ReplaceAsync(Items());
            using var handler=new Api(decorated:true);
            using var client=new HttpClient(handler);
            Assert.Equal(0,await store.RefreshSeriesArtworkIndexAsync(false,false,client:client));
            Assert.Equal(0,handler.CatalogCalls);
            // Há dois títulos equivalentes locais. Sem categoria correspondente,
            // a associação é ambígua e deve ser recusada.
            Assert.Equal(0,await store.RefreshSeriesArtworkIndexAsync(false,true,client:client,recoverFromEpisodes:true));
            Assert.Null(store.ReadSavedCatalogSource());
            async IAsyncEnumerable<Channel> SingleSource()
            {
                await Task.Yield();
                yield return new("one","Obra S01E01","Séries","https://example.test/series/u/p/1.mp4",Kind:MediaKind.Series);
            }
            await store.ReplaceAsync(SingleSource());
            Assert.Equal(1,await store.RefreshSeriesArtworkIndexAsync(false,true,client:client,recoverFromEpisodes:true));
            var title=store.ReadSeries("Obra","").Titles.Single();
            Assert.Equal("https://cdn.example.test/show.jpg",store.ArtworkFor(title));
            Assert.Equal(1,store.LastSeriesArtworkReport.Covers);
            Assert.Null(store.ReadSavedCatalogSource());
            Assert.Single(store.ReadEpisodes(title,1).Episodes);
            store.ForgetCatalogSource();
            Assert.Null(store.ArtworkFor(title));
        }
        finally { folder.Delete(true); }
    }


    [Theory]
    [InlineData(false,false)]
    [InlineData(true,false)]
    [InlineData(false,true)]
    public async Task Busca_alternativas_da_serie_identificada_mesmo_sem_cover(bool wrongId,bool cancelFirst)
    {
        var folder=Directory.CreateTempSubdirectory();
        try
        {
            var store=new CatalogLibrary(folder.FullName,new Protector()).Open(1);
            async IAsyncEnumerable<Channel> Items()
            {
                await Task.Yield();
                yield return new("old","Obra S01E01","Séries","https://example.test/series/u/p/1.mp4",Kind:MediaKind.Series);
            }
            await store.ReplaceAsync(Items(),rememberedSource:M3u,importSource:M3u);
            using var cancel=new CancellationTokenSource();
            using var handler=new Api(noCover:true,wrongId:wrongId,cancelFirst:cancelFirst ? cancel : null);
            using var client=new HttpClient(handler);
            await store.RefreshSeriesArtworkIndexAsync(false,true,client:client);
            var title=store.ReadSeries("Obra","").Titles.Single();
            Assert.Null(store.ArtworkFor(title));
            Assert.Empty(store.ReadCachedSeriesArtworkAlternatives(title,false));
            Assert.Equal(0,handler.DetailCalls);
            if(cancelFirst)
                await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>
                    store.SeriesArtworkAlternativesAsync(title,false,cancel.Token,client));
            var expected=wrongId ? Array.Empty<string>() : new[]{"https://cdn.example.test/broken.jpg","https://cdn.example.test/large.jpg"};
            Assert.Equal(expected,await store.SeriesArtworkAlternativesAsync(title,false,client:client));
            Assert.Equal(expected,await store.SeriesArtworkAlternativesAsync(title,false,client:client));
            Assert.Equal(cancelFirst ? 2 : 1,handler.DetailCalls);
            Assert.Single(store.ReadEpisodes(title,1).Episodes);
            var reopened = new CatalogLibrary(folder.FullName,new Protector()).Open(1);
            Assert.Equal(expected,reopened.ReadCachedSeriesArtworkAlternatives(title,false));
            store.ForgetCatalogSource();
            Assert.Empty(reopened.ReadCachedSeriesArtworkAlternatives(title,false));
            Assert.Empty(await store.SeriesArtworkAlternativesAsync(title,false,client:client));
        }
        finally { folder.Delete(true); }
    }

}
