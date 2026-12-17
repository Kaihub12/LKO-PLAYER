using System.Net;
using System.Text;
using System.Text.Json;
using Core.Domain;
using Infrastructure;
using Xunit;

public sealed class SeriesArtworkRepairCacheTests
{
    const string Host = "series-cache.test";
    const string Root = "https://" + Host;
    const string Primary = Root + "/primary.png", Alternative = Root + "/alternate.png";
    const string Title = "Obra de teste", Group = "Séries";

    sealed class Fixture(string host = Host) : HttpMessageHandler
    {
        public string SeriesId { get; set; } = "71";
        public string Candidate { get; set; } = Alternative;
        public bool Ambiguous { get; set; }
        public bool HoldDetail { get; set; }
        public int Details { get; private set; }
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            Assert.Equal(host,request.RequestUri!.Host);
            var query = request.RequestUri.Query;
            string json;
            if (query.Contains("action=get_series_categories",StringComparison.Ordinal))
                json = JsonSerializer.Serialize(new[]{new { category_id = "1", category_name = Group }});
            else if (query.Contains("action=get_series_info",StringComparison.Ordinal))
            {
                Details++;
                Assert.Contains("series_id=" + SeriesId,query);
                if (HoldDetail)
                {
                    Entered.TrySetResult();
                    await Release.Task.WaitAsync(token);
                }
                json = JsonSerializer.Serialize(new { info = new { series_id = SeriesId, cover_big = Candidate } });
            }
            else
            {
                Assert.EndsWith("action=get_series",query);
                var first = new { series_id = SeriesId, name = Title, category_id = "1", cover = Primary };
                json = JsonSerializer.Serialize(Ambiguous ? new[]{first, new { series_id = "99", name = Title, category_id = "1", cover = Primary }} : new[]{first});
            }
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json,Encoding.UTF8,"application/json") };
        }
    }

    sealed class Protector : ISecretProtector
    {
        public byte[] Protect(string text) => Encoding.UTF8.GetBytes(text);
        public string Unprotect(byte[] data) => Encoding.UTF8.GetString(data);
    }

    static async Task<SeriesTitle> Seed(ChannelStore store,string mode,string host = Host)
    {
        string root = "https://" + host;
        async IAsyncEnumerable<Channel> Items()
        {
            await Task.Yield();
            yield return mode == "nativo"
                ? new("xtream|series-index|71",Title,Group,"",Kind:MediaKind.Series)
                : new("episode",Title+" S01E01",Group,root+"/series/u/p/1.mp4",Kind:MediaKind.Series);
        }
        var source = mode switch
        {
            "nativo" => XtreamApiSource.CreateLocation(root,"u","p"),
            "inferido" => null,
            _ => root+"/get.php?username=u&password=p&type=m3u_plus&output=ts"
        };
        await store.ReplaceAsync(Items(),rememberedSource:source,importSource:source);
        return store.ReadSeries("","").Titles.Single();
    }

    [Theory]
    [InlineData("nativo")]
    [InlineData("lembrado")]
    [InlineData("inferido")]
    public async Task Novo_reparo_mantem_alternativa_sem_consultar_episodios(string mode)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var library = new CatalogLibrary(folder.FullName,new Protector());
            var store = library.Open(1);
            var title = await Seed(store,mode);
            using var fixture = new Fixture();
            using var client = new HttpClient(fixture);
            Assert.Equal(1,await store.RefreshSeriesArtworkIndexAsync(false,true,client:client,recoverFromEpisodes:true));
            Assert.Equal(new[]{Alternative},await store.SeriesArtworkAlternativesAsync(title,false,client:client));

            Assert.Equal(1,await store.RefreshSeriesArtworkIndexAsync(false,true,client:client,recoverFromEpisodes:true));

            Assert.Equal(new[]{Alternative},library.Open(1).ReadCachedSeriesArtworkAlternatives(title,false));
            Assert.Equal(1,fixture.Details);
            Assert.Equal(mode == "nativo" ? 0 : 1,store.ReadSeries("","").Titles.Single().Episodes);
        }
        finally { folder.Delete(true); }
    }

    [Theory]
    [InlineData("outro id")]
    [InlineData("ambiguidade")]
    [InlineData("outra origem")]
    public async Task Novo_reparo_descarta_alternativa_quando_associacao_deixa_de_ser_inequivoca(string change)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var store = new CatalogLibrary(folder.FullName,new Protector()).Open(1);
            var title = await Seed(store,"lembrado");
            using var fixture = new Fixture();
            using var client = new HttpClient(fixture);
            await store.RefreshSeriesArtworkIndexAsync(false,true,client:client);
            Assert.Single(await store.SeriesArtworkAlternativesAsync(title,false,client:client));

            if (change == "outra origem")
            {
                const string other = "outra-origem.test";
                title = await Seed(store,"lembrado",other);
                using var otherClient = new HttpClient(new Fixture(other));
                Assert.Equal(1,await store.RefreshSeriesArtworkIndexAsync(false,true,client:otherClient));
            }
            else
            {
                if (change == "outro id") fixture.SeriesId = "72";
                else fixture.Ambiguous = true;
                Assert.Equal(fixture.Ambiguous ? 0 : 1,await store.RefreshSeriesArtworkIndexAsync(false,true,client:client));
            }

            Assert.Empty(store.ReadCachedSeriesArtworkAlternatives(title,false));
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public async Task Resposta_anterior_ao_reparo_nao_substitui_candidatos_atuais()
    {
        var folder = Directory.CreateTempSubdirectory();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        using var old = new Fixture { HoldDetail = true };
        using var oldClient = new HttpClient(old);
        try
        {
            var store = new CatalogLibrary(folder.FullName,new Protector()).Open(1);
            var title = await Seed(store,"nativo");
            using var fresh = new Fixture { Candidate = Root + "/fresh.png" };
            using var client = new HttpClient(fresh);
            await store.RefreshSeriesArtworkIndexAsync(false,true,timeout.Token,client);
            var pending = store.SeriesArtworkAlternativesAsync(title,false,timeout.Token,oldClient);
            await old.Entered.Task.WaitAsync(timeout.Token);

            await store.RefreshSeriesArtworkIndexAsync(false,true,timeout.Token,client);
            Assert.Equal(new[]{fresh.Candidate},await store.SeriesArtworkAlternativesAsync(title,false,timeout.Token,client));
            old.Release.TrySetResult();

            Assert.Empty(await pending);
            Assert.Equal(new[]{fresh.Candidate},store.ReadCachedSeriesArtworkAlternatives(title,false));
        }
        finally { old.Release.TrySetResult(); folder.Delete(true); }
    }
}
