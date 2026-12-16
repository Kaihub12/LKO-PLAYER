using System.Net;
using System.Text;
using Core.Domain;
using Infrastructure;
using Microsoft.Data.Sqlite;
using Xunit;

public sealed class ArtworkRecoveryTests
{
    const string Source = "https://example.test/base/get.php?username=u&password=p";
    const string Movie = "https://example.test/base/movie/u/p/123.mp4";

    sealed class Response(string json) : HttpMessageHandler
    {
        public int Count { get; private set; }
        public Uri? Endpoint { get; private set; }
        public string? Authentication { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            Count++;
            Endpoint = request.RequestUri;
            Authentication = request.Headers.Authorization?.ToString();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) });
        }
    }

    sealed class Protector : ISecretProtector
    {
        public byte[] Protect(string text) => Encoding.UTF8.GetBytes(text).Select(b=>(byte)(b^91)).ToArray();
        public string Unprotect(byte[] bytes) => Encoding.UTF8.GetString(bytes.Select(b=>(byte)(b^91)).ToArray());
    }

    [Fact]
    public void M3u_preserva_virgula_e_aceita_atributos_com_espacos_aspas_simples_e_sem_aspas()
    {
        var rows = M3uParser.Parse(new StringReader("""
            #EXTINF:-1 TVG-LOGO = '//cdn.example.test:8080/logo,a.jpg?a=1&amp;b=2' group-title = 'A,B',Teste, 1
            https://example.test/live/1
            #EXTINF:-1 tvg-logo = https://example.test/2.jpg,Teste 2
            https://example.test/live/2
            """));
        Assert.Equal("https://cdn.example.test:8080/logo,a.jpg?a=1&b=2",rows[0].Artwork);
        Assert.Equal("A,B",rows[0].Group);
        Assert.Equal("Teste, 1",rows[0].Name);
        Assert.Equal("https://example.test/2.jpg",rows[1].Artwork);
    }

    [Fact]
    public async Task Xtream_descarta_id_incorreto_e_nao_transforma_sentinelas_em_enderecos()
    {
        using var wrong = new HttpClient(new Response("""{"movie_data":{"stream_id":321},"info":{"movie_image":"poster.jpg"}}"""));
        Assert.Null(await XtreamApiSource.FetchMovieInfoAsync(Source,Movie,false,client:wrong));
        using var valid = new HttpClient(new Response("""
            {"movie_data":{"stream_id":"123","cover":"//cdn.example.test:8443/p.jpg"},
             "info":{"movie_image":"0","cover_big":"null","cover":"N/A","poster":"/ok.jpg","image":"/ok.jpg"}}
            """));
        var info = Assert.IsType<ProviderMovieInfo>(await XtreamApiSource.FetchMovieInfoAsync(Source,Movie,false,client:valid));
        Assert.Equal(new[]{"https://example.test/ok.jpg","https://cdn.example.test:8443/p.jpg"},info.ArtworkCandidates);
    }

    [Fact]
    public async Task Persiste_sinopse_respeita_capa_anterior_e_rejeita_resposta_obsoleta()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var store = new CatalogLibrary(folder.FullName,new Protector()).Open(1);
            var film = new Channel("k","Teste","Filmes",Movie,Kind:MediaKind.Movie,Artwork:"https://example.test/original.jpg");
            store.Replace([film]);
            var row = Assert.Single(store.Search("","",false,1));
            using var client = new HttpClient(new Response("""
                {"info":{"movie_image":"/ok.jpg","description":"Sinopse","release_date":"2024-01-01"}}
                """));
            var info = Assert.IsType<ProviderMovieInfo>(await store.ProviderMovieInfoAsync(row,false,default,client));
            Assert.Equal(film.Artwork,store.ArtworkFor(row));
            Assert.Equal(new ContentMetadata("Sinopse",2024),store.ReadDetails(row)!.Metadata);
            Assert.False(store.SaveMovieArtwork(row,info,"https://example.test/outro.jpg",default));
            Assert.True(store.SaveMovieArtwork(row,info,info.Artwork,default));
            Assert.Equal(info.Artwork,store.ArtworkFor(row));
            store.Replace([film with { Url = "https://example.test/base/movie/u/p/456.mp4" }]);
            Assert.False(store.SaveMovieArtwork(row,info,info.Artwork,default));
            Assert.Equal(film.Artwork,store.ArtworkFor(row));
        }
        finally { folder.Delete(true); }
    }

    [Theory]
    [InlineData("321","2024-01-01","/a1.jpg","https://image.tmdb.org/t/p/w342/a1.jpg")]
    [InlineData("999","2024-01-01","/a1.jpg",null)]
    [InlineData("321","2022-01-01","/a1.jpg",null)]
    [InlineData("321","2024-01-01","//evil.test/img.jpg",null)]
    public async Task Tmdb_exige_consentimento_id_e_ano_compativeis(string id,string date,string path,string? expected)
    {
        using var provider = new HttpClient(new Response("""{"info":{"tmdb_id":"321","year":"2024"}}"""));
        var info = Assert.IsType<ProviderMovieInfo>(await XtreamApiSource.FetchMovieInfoAsync(Source,Movie,false,client:provider));
        var handler = new Response($$"""{"id":{{id}},"release_date":"{{date}}","poster_path":"{{path}}"}""");
        using var client = new HttpClient(handler);
        Assert.Null(await XtreamApiSource.TmdbMoviePosterAsync(info,null,default,client));
        Assert.Equal(0,handler.Count);
        Assert.Equal(expected,await XtreamApiSource.TmdbMoviePosterAsync(info,"teste",default,client));
        Assert.Equal("https://api.themoviedb.org/3/movie/321",handler.Endpoint!.AbsoluteUri);
        Assert.Equal("Bearer teste",handler.Authentication);
    }

    [Fact]
    public async Task Tmdb_nao_pesquisa_por_titulo_ou_ids_conflitantes()
    {
        using var provider = new HttpClient(new Response("""{"info":{"name":"Filme","tmdb_id":321,"tmdb":432}}"""));
        var info = Assert.IsType<ProviderMovieInfo>(await XtreamApiSource.FetchMovieInfoAsync(Source,Movie,false,client:provider));
        var handler = new Response("{}");
        using var client = new HttpClient(handler);
        Assert.Null(await XtreamApiSource.TmdbMoviePosterAsync(info,"teste",default,client));
        Assert.Equal(0,handler.Count);
    }

    [Fact]
    public void Capas_de_episodios_conflitantes_nao_identificam_a_serie()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var store = new CatalogLibrary(folder.FullName,new Protector()).Open(1);
            store.Replace([new Channel("a","Obra S01E01","Séries","https://example.test/1",Kind:MediaKind.Series,Artwork:"https://example.test/1.jpg"),
                new Channel("b","Obra S01E02","Séries","https://example.test/2",Kind:MediaKind.Series,Artwork:"https://example.test/2.jpg")]);
            Assert.Null(store.ArtworkFor(Assert.Single(store.ReadSeries("","").Titles)));
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public async Task Reimportacao_com_id_e_endereco_reciclados_nao_reaproveita_ou_sobrescreve_a_outra_obra()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var store = new CatalogLibrary(folder.FullName,new Protector()).Open(1);
            var film = new Channel("xtream|vod|123","Antigo","Filmes",Movie,Kind:MediaKind.Movie,
                Artwork:"https://example.test/poster/123.jpg");
            store.Replace([film]);
            var old = Assert.Single(store.Search("","",false,1));
            var handler = new Response("""{"info":{"movie_image":"/anterior.jpg"}}""");
            using var client = new HttpClient(handler);
            var info = Assert.IsType<ProviderMovieInfo>(await store.ProviderMovieInfoAsync(old,false,default,client));
            store.Replace([film with { Name = "Outro" }]);
            var current = Assert.Single(store.Search("","",false,1));
            Assert.NotEqual(ChannelStore.ArtworkIdentity(old),ChannelStore.ArtworkIdentity(current));
            Assert.Equal(ChannelStore.ArtworkIdentity(current),ChannelStore.ArtworkIdentity(current with { Id=8,Favorite=true }));
            Assert.Null(store.ArtworkFor(old));
            Assert.Null(await store.ProviderMovieInfoAsync(old,false,default,client));
            Assert.Equal(1,handler.Count);
            Assert.False(store.SaveMovieArtwork(old,info,info.Artwork,default));
            Assert.Equal(film.Artwork,store.ArtworkFor(current));
        }
        finally { folder.Delete(true); }
    }

    sealed class VariableProtector : ISecretProtector
    {
        byte _sequence;
        public byte[] Protect(string text) => [++_sequence,..Encoding.UTF8.GetBytes(text)];
        public string Unprotect(byte[] data) => Encoding.UTF8.GetString(data.AsSpan(1));
    }

    [Fact]
    public void Mesma_capa_cifrada_separadamente_continua_valida_para_serie()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var protector = new VariableProtector();
            var file = Path.Combine(folder.FullName,"catalogo.db");
            var store = new ChannelStore(file,protector);
            const string cover = "https://example.test/serie.jpg";
            store.Replace([new Channel("a","Obra S01E01","Séries","https://example.test/1",Kind:MediaKind.Series,Artwork:cover),
                new Channel("b","Obra S01E02","Séries","https://example.test/2",Kind:MediaKind.Series,Artwork:cover)]);
            // Simula o mesmo endereço protegido novamente após sair do cache de importação.
            using (var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource=file,Pooling=false }.ToString()))
            {
                db.Open();
                using var command = db.CreateCommand();
                command.CommandText = "UPDATE channels SET artwork=$blob WHERE id=2";
                command.Parameters.AddWithValue("$blob",protector.Protect(cover));
                Assert.Equal(1,command.ExecuteNonQuery());
            }
            Assert.Equal(cover,store.ArtworkFor(Assert.Single(store.ReadSeries("","").Titles)));
        }
        finally { folder.Delete(true); }
    }
}
