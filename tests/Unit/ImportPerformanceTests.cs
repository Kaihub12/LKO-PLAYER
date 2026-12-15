using Core.Domain;
using Infrastructure;
using System.Text;
using Xunit;

public sealed class ImportPerformanceTests
{
    sealed class CountingProtector : ISecretProtector
    {
        public int Calls { get; private set; }
        public byte[] Protect(string value) { Calls++; return Encoding.UTF8.GetBytes(value); }
        public string Unprotect(byte[] value) => Encoding.UTF8.GetString(value);
    }

    [Fact]
    public async Task Metadados_repetidos_sao_protegidos_uma_vez_por_importacao()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var protector = new CountingProtector();
            var store = new ChannelStore(Path.Combine(folder.FullName,"test.db"),protector);
            var items = Enumerable.Range(0,100).Select(i=>new Channel(
                $"key{i}",$"Serie S01E{i+1:D2}","Séries",$"https://example.test/series/{i}","",
                MediaKind.Series,"https://example.test/cover.webp",new ContentMetadata("Sinopse repetida",2020))).ToArray();
            store.Replace(items);
            Assert.Equal(102,protector.Calls);
            var first = store.Search("","",false,1)[0];
            Assert.Equal(items[0].Artwork,store.ArtworkFor(first));
            Assert.Equal(items[0].Url,store.Url(first.Id));
            async IAsyncEnumerable<Channel> Stream()
            {
                foreach(var item in items) { await Task.Yield(); yield return item; }
            }
            Assert.Equal(100,await store.ReplaceAsync(Stream()));
            Assert.Equal(204,protector.Calls);
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void Paginacao_limita_ids_sem_perder_progresso_favoritos_e_busca()
    {
        var folder=Directory.CreateTempSubdirectory();
        try
        {
            var store=new ChannelStore(Path.Combine(folder.FullName,"test.db"),new CountingProtector());
            var rows=Enumerable.Range(1,120).Select(i=>new Channel("k"+i,"Filme "+i,"Drama",
                "https://example.test/movie/"+i,Kind:MediaKind.Movie)).ToArray();
            store.Replace(rows);
            store.ToggleFavorite("k51");
            store.SaveProgress("k51",new(12000,60000));
            var page=store.Search("Filme","Drama",false,50,kind:MediaKind.Movie,offset:50);
            Assert.Equal(50,page.Count);
            Assert.Equal("k51",page[0].Key);
            Assert.True(page[0].Favorite);
            Assert.Equal(new PlaybackProgress(12000,60000),page[0].Progress);
            store.Replace(rows.Take(10));
            Assert.Empty(store.Search("Filme 51","Drama",false,50));
            Assert.Equal(10,store.Search("Filme","Drama",false,50).Count);
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void Indice_fts_em_lotes_inclui_itens_apos_limite()
    {
        var folder=Directory.CreateTempSubdirectory();
        try
        {
            var store=new ChannelStore(Path.Combine(folder.FullName,"test.db"),new CountingProtector());
            store.Replace(Enumerable.Range(1,10002).Select(i=>new Channel("k"+i,"Canal "+i,"TV",
                "https://example.test/live/"+i,Kind:MediaKind.Live)));
            Assert.Equal("k10001",Assert.Single(store.Search("Canal 10001","TV",false,10)).Key);
            Assert.Equal(10002,store.Summary().Channels);
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void Consultas_de_historico_e_favoritos_preservam_filtros()
    {
        var folder=Directory.CreateTempSubdirectory();
        try
        {
            var store=new ChannelStore(Path.Combine(folder.FullName,"test.db"),new CountingProtector());
            store.Replace([new("a","Filme A","Filmes","https://example.test/movie/a"),
                new("b","Filme B","Filmes","https://example.test/movie/b"),
                new("c","Canal C","TV","https://example.test/live/c")]);
            store.ToggleFavorite("a");
            store.ToggleFavorite("c");
            store.RecordPlayed("b");
            store.RecordPlayed("a");
            store.SaveProgress("a",new(12000,60000));
            Assert.Equal(new[]{"a","c"},store.Search("","",true,10).Select(x=>x.Key));
            Assert.Equal(new[]{"a","b"},store.Search("","",false,10,recents:true).Select(x=>x.Key));
            Assert.Equal("a",Assert.Single(store.Search("Filme","Filmes",true,10,recents:true,kind:MediaKind.Movie)).Key);
            Assert.Equal("a",Assert.Single(store.ReadContinueWatching()).Key);
        }
        finally { folder.Delete(true); }
    }
}
