using Core.Domain;
using Infrastructure;
using Xunit;

public sealed class CatalogBackupTests
{
    sealed class Bound(string prefix) : ISecretProtector
    {
        public byte[] Protect(string text) => System.Text.Encoding.UTF8.GetBytes(prefix+text);
        public string Unprotect(byte[] data)
        {
            var text = System.Text.Encoding.UTF8.GetString(data);
            if (!text.StartsWith(prefix,StringComparison.Ordinal)) throw new InvalidOperationException();
            return text[prefix.Length..];
        }
    }

    [Fact]
    public void Snapshot_restaura_nova_lista_sem_apagar_catalogo_atual()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var data = root.CreateSubdirectory("data");
            var library = new CatalogLibrary(data.FullName,new Bound("A:"));
            var store = library.Open(1);
            store.Replace([new("one","Filme","Drama","https://example.test/movie/1",Kind:MediaKind.Movie)]);
            store.ToggleFavorite("one"); store.RecordPlayed("one"); store.SaveProgress("one",new(15000,60000));
            var backup = Path.Combine(root.FullName,"copy.lkobak");
            library.Backup(1,backup);
            store.Replace([new("two","Outro","TV","https://example.test/live/2")]);
            var restored = library.RestoreAsNew(backup);
            Assert.Equal(2,restored);
            Assert.Equal("Outro",Assert.Single(store.Search("","",false,10)).Name);
            var copy = library.Open(restored);
            var row = Assert.Single(copy.Search("","",true,10));
            Assert.Equal("Filme",row.Name);
            Assert.Equal(new PlaybackProgress(15000,60000),row.Progress);
            Assert.Equal("https://example.test/movie/1",copy.Url(row.Id));
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public void Backup_nao_sobrescreve_e_recusa_outro_protetor()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var data = root.CreateSubdirectory("data");
            var library = new CatalogLibrary(data.FullName,new Bound("A:"));
            library.Open(1);
            var backup = Path.Combine(root.FullName,"copy.lkobak");
            library.Backup(1,backup);
            Assert.Throws<IOException>(()=>library.Backup(1,backup));
            Assert.Throws<ArgumentException>(()=>library.Backup(1,Path.Combine(data.FullName,"other.lkobak")));
            var other = new CatalogLibrary(data.FullName,new Bound("B:"));
            Assert.Throws<InvalidOperationException>(()=>other.RestoreAsNew(backup));
            Assert.Equal(new[]{1},library.Numbers());
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public void Arquivo_invalido_nao_cria_lista()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var data = root.CreateSubdirectory("data");
            var library = new CatalogLibrary(data.FullName,new Bound("A:"));
            library.Open(1);
            var backup = Path.Combine(root.FullName,"invalid.lkobak");
            File.WriteAllText(backup,"não é SQLite");
            Assert.ThrowsAny<Exception>(()=>library.RestoreAsNew(backup));
            Assert.Equal(new[]{1},library.Numbers());
        }
        finally { root.Delete(true); }
    }
}
