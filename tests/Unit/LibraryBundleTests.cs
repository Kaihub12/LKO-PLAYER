using System.IO.Compression;
using System.Text;
using Core.Domain;
using Infrastructure;
using Xunit;

public sealed class LibraryBundleTests
{
    sealed class Bound(string key):ISecretProtector
    {
        public byte[] Protect(string value)=>Encoding.UTF8.GetBytes(key+value);
        public string Unprotect(byte[] value)
        {
            var text=Encoding.UTF8.GetString(value);
            if(!text.StartsWith(key,StringComparison.Ordinal)) throw new InvalidOperationException();
            return text[key.Length..];
        }
    }
    [Fact] public void Restaura_duas_listas_nomes_e_preferencias_sem_substituir()
    {
        var root=Directory.CreateTempSubdirectory();
        try
        {
            var dir=root.CreateSubdirectory("data").FullName;
            var lib=new CatalogLibrary(dir,new Bound("a:"));
            var first=lib.Open(1); first.Replace([new("a","Filme","Filmes","https://example.test/movie/1",Kind:MediaKind.Movie)]);
            first.ToggleFavorite("a"); first.SaveProgress("a",new(12000,60000)); lib.Rename(1,"Cinema");
            lib.Open(2).Replace([new("b","Canal","TV","https://example.test/live/2")]); lib.Rename(2,"TV");
            PerformanceSettings.Save(dir,new(true,3000));
            var path=Path.Combine(root.FullName,"all.lkolib"); lib.BackupAll(path);
            first.Replace([new("c","Novo","TV","https://example.test/live/3")]);
            PerformanceSettings.Save(dir,new(false));
            var result=lib.RestoreAllAsNew(path);
            Assert.Equal(new[]{3,4},result.Numbers);
            Assert.Equal("Cinema",lib.CustomName(3)); Assert.Equal("TV",lib.CustomName(4));
            Assert.Equal("c",Assert.Single(first.Search("","",false,10)).Key);
            var row=Assert.Single(lib.Open(3).Search("","",true,10));
            Assert.Equal(new PlaybackProgress(12000,60000),row.Progress);
            Assert.Equal("b",Assert.Single(lib.Open(4).Search("","",false,10)).Key);
            Assert.True(result.Preferences.Economy); Assert.False(PerformanceSettings.Load(dir).Economy);
            Assert.Throws<IOException>(()=>lib.BackupAll(path));
        }
        finally{root.Delete(true);}
    }
    [Fact] public void Recusa_outro_usuario_e_arquivo_adulterado_sem_criar_listas()
    {
        var root=Directory.CreateTempSubdirectory();
        try
        {
            var dir=root.CreateSubdirectory("data").FullName;
            var lib=new CatalogLibrary(dir,new Bound("a:")); lib.Open(1); lib.Open(2);
            var path=Path.Combine(root.FullName,"all.lkolib"); lib.BackupAll(path);
            Assert.ThrowsAny<Exception>(()=>new CatalogLibrary(dir,new Bound("b:")).RestoreAllAsNew(path));
            Assert.Equal(new[]{1,2},lib.Numbers());
            using(var zip=ZipFile.Open(path,ZipArchiveMode.Update))
            {
                zip.GetEntry("list-2.lkobak")!.Delete();
                using var writer=new StreamWriter(zip.CreateEntry("list-2.lkobak").Open()); writer.Write("inválido");
            }
            Assert.ThrowsAny<Exception>(()=>lib.RestoreAllAsNew(path));
            Assert.Equal(new[]{1,2},lib.Numbers());
        }
        finally{root.Delete(true);}
    }
}
