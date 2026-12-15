using Core.Domain;
using Infrastructure;
using Xunit;

public sealed class ContinueWatchingTests : IDisposable
{
    sealed class Protector : ISecretProtector
    {
        public byte[] Protect(string value) => [1];
        public string Unprotect(byte[] value) => throw new InvalidOperationException("Consulta não precisa de URL.");
    }
    readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory();
    public void Dispose() => _folder.Delete(true);

    [Fact]
    public void Prateleira_mostra_apenas_progresso_real_e_respeita_limite()
    {
        var library = new CatalogLibrary(_folder.FullName, new Protector());
        var store = library.Open(1);
        store.Replace([new("a","A","Filmes",""),new("b","B S01E01","Séries",""),
            new("c","TV","TV",""),new("d","D","Filmes","")]);
        foreach (var key in new[]{"a","b","c","d"}) store.RecordPlayed(key);
        foreach (var key in new[]{"a","b","c"}) store.SaveProgress(key,new(12000,60000));
        var rows = store.ReadContinueWatching();
        Assert.Equal(new[]{"b","a"},rows.Select(row=>row.Key));
        Assert.Single(store.ReadContinueWatching(1));
        Assert.Empty(library.Open(2).ReadContinueWatching());
        Assert.Throws<ArgumentOutOfRangeException>(()=>store.ReadContinueWatching(0));
    }

    [Fact]
    public void Reimportacao_nao_exibe_posicoes_ambiguas()
    {
        var store = new CatalogLibrary(_folder.FullName,new Protector()).Open(1);
        store.Replace([new("a","A","Filmes","")]);
        store.RecordPlayed("a");
        store.SaveProgress("a",new(12000,60000));
        store.Replace([new("a","A","Filmes",""),new("a","Outra versão","Filmes","")]);
        Assert.Empty(store.ReadContinueWatching());
    }
}
