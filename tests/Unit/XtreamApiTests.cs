using System.Net;
using Core.Domain;
using Infrastructure;
using Xunit;

public sealed class XtreamApiTests
{
    sealed class Fake : HttpMessageHandler
    {
        public List<string> Actions { get; } = [];
        public bool AlternateFields { get; init; }
        public bool UnnamedCategories { get; init; }
        public bool Reject { get; init; }
        public string? EmptyAction { get; set; }
        public bool Updated { get; set; }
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
            if (action == EmptyAction) json = "[]";
            if (AlternateFields)
            {
                if (action=="get_vod_categories") json="""[null,{"category_id":"?"}]""";
                if (action=="get_vod_streams") json="""[{"stream_id":"22","name":"Filme","category_id":"2","category_name":"Cinema","container_extension":"mp4","stream_icon":[null,42,{}, "/posters/first.jpg","/posters/second.jpg"]}]""";
            }
            if (UnnamedCategories)
            {
                if (action=="get_vod_categories") json="""[{"category_id":2,"category_name":"Drama"},{"category_id":"2","category_name":"  "},{"category_id":3},{"category_id":4,"category_name":"  "}]""";
                if (action=="get_vod_streams") json="""[{"stream_id":22,"name":"Primeiro","category_id":"2","category_name":"Outro","container_extension":"mp4"},{"stream_id":23,"name":"Segundo","category_id":"3","category_name":"Cinema","container_extension":"mp4"},{"stream_id":24,"name":"Terceiro","category_id":"4","container_extension":"mp4"}]""";
            }
            if (Updated) json = json.Replace("Canal","Telejornal").Replace("Filme","Longa").Replace("Série","Novela");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(json)});
        }
    }

    [Fact]
    public async Task Preserva_filme_com_categoria_invalida_e_lista_de_capas()
    {
        using var handler=new Fake { AlternateFields=true };
        using var client=new HttpClient(handler);
        var source=XtreamApiSource.CreateLocation("https://example.test","u","p");
        var rows=new List<Channel>();
        await foreach (var row in XtreamApiSource.StreamAsync(source,client:client,section:MediaKind.Movie))
            rows.Add(row);
        var movie=Assert.Single(rows);
        Assert.Equal("Cinema",movie.Group);
        Assert.Equal("https://example.test/posters/first.jpg",movie.Artwork);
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

    sealed class Protector : ISecretProtector
    {
        public byte[] Protect(string text) => System.Text.Encoding.UTF8.GetBytes(text);
        public string Unprotect(byte[] data) => System.Text.Encoding.UTF8.GetString(data);
    }

    sealed class CancelOnFinish(CancellationTokenSource cancel) : IProgress<long>
    {
        public void Report(long count) => cancel.Cancel();
    }

    [Theory]
    [InlineData(MediaKind.Live,"get_live_categories","get_live_streams","Canal","Telejornal")]
    [InlineData(MediaKind.Movie,"get_vod_categories","get_vod_streams","Filme","Longa")]
    [InlineData(MediaKind.Series,"get_series_categories","get_series","Série","Novela")]
    public async Task Atualizacao_independente_preserva_outras_secoes_e_atividade(MediaKind kind,
        string categories, string list, string oldName, string newName)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            using var handler = new Fake();
            using var client = new HttpClient(handler);
            var source = XtreamApiSource.CreateLocation("https://example.test","u","p");
            var store = new ChannelStore(Path.Combine(folder.FullName,"test.db"),new Protector());
            await store.ReplaceAsync(XtreamApiSource.StreamAsync(source,client:client),rememberedSource:source);
            var original = store.Search("","",false,10);
            var selected = Assert.Single(original,r => r.Kind == kind);
            store.ToggleFavorite(selected.Key);
            store.RecordPlayed(selected.Key);
            if (kind != MediaKind.Live) store.SaveProgress(selected.Key,new(20000,60000));
            handler.Updated = true;
            for (int n=0; n<2; n++)
            {
                handler.Actions.Clear();
                Assert.Equal(1,await store.RefreshXtreamSectionAsync(kind,source,client:client));
                Assert.Equal(new[] { "",categories,list }, handler.Actions);
                Assert.Empty(store.Search(oldName,"",false,10));
                foreach (var kept in original.Where(r => r.Kind != kind))
                    Assert.Equal(kept,Assert.Single(store.Search("","",false,10,kind:kept.Kind)));
                if (kind == MediaKind.Series)
                {
                    var pending = Assert.Single(store.SearchLibrary(newName,"",false,10).Pending);
                    await store.EnsureSeriesAsync(pending, default, client);
                    Assert.Empty(store.SearchLibrary(newName,"",false,10).Pending);
                }
                var updated = Assert.Single(store.Search(newName,"",true,10,recents:true));
                Assert.Equal(selected.Key,updated.Key);
                if (kind != MediaKind.Live) Assert.Equal(new PlaybackProgress(20000,60000),updated.Progress);
                Assert.Equal(3,store.Summary().Channels);
            }
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public async Task Resposta_vazia_cancelamento_e_fonte_esquecida_nao_alteram_catalogo()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            using var handler = new Fake();
            using var client = new HttpClient(handler);
            var source = XtreamApiSource.CreateLocation("https://example.test","u","p");
            var store = new ChannelStore(Path.Combine(folder.FullName,"test.db"),new Protector());
            await store.ReplaceAsync(XtreamApiSource.StreamAsync(source,client:client,deferredSeries:true),rememberedSource:source);
            var before = store.Search("","",false,10);
            var pending = Assert.Single(store.ReadSeries("","").Titles);
            handler.EmptyAction = "get_vod_streams";
            await Assert.ThrowsAsync<FormatException>(() => store.RefreshXtreamSectionAsync(MediaKind.Movie,source,client:client));
            handler.EmptyAction = null;
            handler.Updated = true;
            using var cancel = new CancellationTokenSource();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.RefreshXtreamSectionAsync(
                MediaKind.Live,source,cancel.Token,finalizing:new CancelOnFinish(cancel),client:client));
            Assert.Equal(before,store.Search("","",false,10));
            Assert.Single(store.Search("Canal","",false,10));
            Assert.Single(store.Search("Filme","",false,10));
            Assert.Equal(pending, Assert.Single(store.ReadSeries("","").Titles));
            store.ForgetCatalogSource();
            handler.Actions.Clear();
            await Assert.ThrowsAsync<FormatException>(() => store.RefreshXtreamSectionAsync(MediaKind.Live,source,client:client));
            Assert.Empty(handler.Actions);
            Assert.Null(store.ReadSavedCatalogSource());
            Assert.Equal(before,store.Search("","",false,10));
        }
        finally { folder.Delete(true); }
    }

    sealed class AccountResponse(string body) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Calls++;
            Assert.DoesNotContain("action=",request.RequestUri!.Query);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(body)});
        }
    }

    [Fact]
    public async Task Consulta_conta_sem_importar_catalogo()
    {
        using var handler=new AccountResponse("""{"user_info":{"auth":true,"status":"Active","exp_date":"1893456000","active_cons":"1","max_connections":3,"is_trial":"0","username":"private","password":"private"}}""");
        using var client=new HttpClient(handler);
        var source=XtreamApiSource.CreateLocation("https://example.test","u","p");
        var account=await XtreamApiSource.CheckAccountAsync(source,false,client:client);
        Assert.True(account.Authorized);
        Assert.Equal("Ativa",account.Status);
        Assert.Equal(1,account.ActiveConnections);
        Assert.Equal(3,account.MaxConnections);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1893456000),account.ExpiresAt);
        Assert.Equal(false,account.Trial);
        Assert.DoesNotContain("private",account.ToString());
        Assert.Equal(1,handler.Calls);
    }

    [Fact]
    public async Task Consulta_conta_rejeita_http_sem_consentimento_e_nao_expoe_status_arbitrario()
    {
        using var handler=new AccountResponse("""{"user_info":{"auth":0,"status":"private","exp_date":"invalid","active_cons":"-1"}}""");
        using var client=new HttpClient(handler);
        var http=XtreamApiSource.CreateLocation("http://example.test","u","p",true);
        await Assert.ThrowsAsync<FormatException>(()=>XtreamApiSource.CheckAccountAsync(http,false,client:client));
        Assert.Equal(0,handler.Calls);
        var result=await XtreamApiSource.CheckAccountAsync(http,true,client:client);
        Assert.False(result.Authorized);
        Assert.Equal("Acesso recusado",result.Status);
        Assert.Null(result.ExpiresAt);
        Assert.Null(result.ActiveConnections);
        Assert.Equal(1,handler.Calls);
    }


    [Fact]
    public async Task Categoria_sem_nome_nao_apaga_grupo_valido_nem_fallback_do_item()
    {
        using var handler = new Fake { UnnamedCategories = true };
        using var client = new HttpClient(handler);
        var source = XtreamApiSource.CreateLocation("https://example.test","u","p");
        var rows = new List<Channel>();
        await foreach (var row in XtreamApiSource.StreamAsync(source,client:client,section:MediaKind.Movie))
            rows.Add(row);
        Assert.Equal(new[]{"Drama","Cinema","Filmes"},rows.Select(x=>x.Group));
    }
}
