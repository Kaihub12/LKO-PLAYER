using Core.Domain;
using Infrastructure;
using Xunit;

public sealed class ContentDetailsTests : IDisposable
{
    sealed class Protector : ISecretProtector
    {
        public byte[] Protect(string text) => System.Text.Encoding.UTF8.GetBytes(text).Select(b => (byte)(b ^ 91)).ToArray();
        public string Unprotect(byte[] data) => System.Text.Encoding.UTF8.GetString(data.Select(b => (byte)(b ^ 91)).ToArray());
    }
    readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory();
    CatalogLibrary Library => new(_folder.FullName, new Protector());
    public void Dispose() => _folder.Delete(true);

    [Fact]
    public void Parser_preserva_apenas_metadados_explicitos_sem_herdar()
    {
        var rows = M3uParser.Parse(new StringReader("""
            #EXTM3U
            #EXTINF:-1 group-title="Filmes" tvg-description="Sinopse, com vírgula" tvg-year="2020",A
            https://example.test/movie/a
            #EXTINF:-1 group-title="Filmes",B (2024)
            https://example.test/movie/b
            #EXTINF:-1 group-title="Séries" description="Episódio" year="inválido",C S01E01
            https://example.test/series/c
            """));
        Assert.Equal(new ContentMetadata("Sinopse, com vírgula",2020),rows[0].Metadata);
        Assert.Null(rows[1].Metadata);
        Assert.Equal(new ContentMetadata("Episódio"),rows[2].Metadata);
    }

    [Fact]
    public void Detalhes_atualizados_e_isolados_sem_inventar_campos()
    {
        var store = Library.Open(1);
        store.Replace([new("a","Filme","Filmes","",Metadata:new("Descrição",2019)),
            new("b","Outro","Filmes",""),new("c","Canal","TV","",Metadata:new("Texto",2020))]);
        var row = store.Search("Filme","Filmes",false,10).Single(c=>c.Key=="a");
        store.ToggleFavorite("a");
        store.SaveProgress("a",new(10000,60000));
        var details = Assert.IsType<ContentDetails>(Library.Open(1).ReadDetails(row));
        Assert.Equal(new ContentMetadata("Descrição",2019),details.Metadata);
        Assert.True(details.Channel.Favorite);
        Assert.Equal(new PlaybackProgress(10000,60000),details.Channel.Progress);
        Assert.Null(Library.Open(2).ReadDetails(row));
        Assert.Equal(new ContentMetadata(),store.ReadDetails(store.Search("Outro","",false,10).Single())?.Metadata);
        Assert.Equal(new ContentMetadata(),store.ReadDetails(store.Search("Canal","",false,10).Single())?.Metadata);
        store.Replace([new("b","Outro","Filmes","")]);
        Assert.Null(store.ReadDetails(row));
    }

    [Fact]
    public void Limites_de_texto_e_ano()
    {
        Assert.Equal(2000,ContentMetadata.FromSource(new string('x',9000),"2020").Synopsis.Length);
        Assert.Equal("A B",ContentMetadata.FromSource("A\nB","9999").Synopsis);
        Assert.Null(ContentMetadata.FromSource("","9999").Year);
    }
}
