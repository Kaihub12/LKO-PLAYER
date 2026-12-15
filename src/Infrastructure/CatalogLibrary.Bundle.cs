using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Core.Domain;

namespace Infrastructure;

public sealed record LibraryRestoreResult(IReadOnlyList<int> Numbers,PerformanceMode Preferences);

public sealed partial class CatalogLibrary
{
    const int BundleMaxLists=64;
    const long BundleMaxBytes=8L*1024*1024*1024;
    const int BundleManifestMax=128*1024;
    sealed record BundleEntry(int Slot,string? Name,long Bytes,string Sha256);
    sealed record BundleManifest(int Format,List<BundleEntry> Lists,PerformanceMode Preferences);
    static string BundleEntryName(int slot) => $"list-{slot}.lkobak";
    static string FileDigest(string path)
    {
        using var input=File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(input));
    }
    static void ValidateBundleName(string? name)
    {
        if(name is not null && (name.Length is 0 or >40 || name.Any(char.IsControl) || name.Contains("://")))
            throw new FormatException("Nome de lista inválido.");
    }

    public void BackupAll(string destination)
    {
        destination=Path.GetFullPath(destination);
        var relative=Path.GetRelativePath(Path.GetFullPath(folder),destination);
        if(!Path.IsPathRooted(relative) && relative!=".." && !relative.StartsWith(".."+Path.DirectorySeparatorChar,StringComparison.Ordinal))
            throw new ArgumentException("Escolha destino fora da pasta de dados.");
        if(File.Exists(destination)) throw new IOException("Escolha arquivo novo.");
        var numbers=Numbers();
        if(numbers.Count>BundleMaxLists) throw new FormatException("Máximo de 64 listas por pacote.");
        var temp=Directory.CreateTempSubdirectory("lko-bundle-");
        var stage=destination+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            var manifest=new BundleManifest(1,[],PerformanceSettings.Load(folder));
            long total=0;
            using(var output=new FileStream(stage,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            using(var archive=new ZipArchive(output,ZipArchiveMode.Create))
            {
                foreach(var number in numbers)
                {
                    int slot=manifest.Lists.Count+1;
                    var name=CustomName(number); ValidateBundleName(name);
                    var snapshot=Path.Combine(temp.FullName,BundleEntryName(slot));
                    Backup(number,snapshot);
                    var size=new FileInfo(snapshot).Length;
                    total=checked(total+size);
                    if(total>BundleMaxBytes) throw new FormatException("Pacote excede 8 GiB.");
                    manifest.Lists.Add(new(slot,name,size,FileDigest(snapshot)));
                    archive.CreateEntryFromFile(snapshot,BundleEntryName(slot),CompressionLevel.Fastest);
                    File.Delete(snapshot);
                }
                var entry=archive.CreateEntry("manifest.json",CompressionLevel.Fastest);
                using var manifestStream=entry.Open();
                JsonSerializer.Serialize(manifestStream,manifest);
            }
            if(new FileInfo(stage).Length>BundleMaxBytes) throw new FormatException("Pacote excede 8 GiB.");
            File.Move(stage,destination);
        }
        finally
        {
            CleanupStage(stage);
            try{temp.Delete(true);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }

    // Validar tudo em diretório isolado antes de expor listas no catálogo ativo.
    // Não extrair caminhos do ZIP nem executar conteúdo. Arquivos próprios apenas.
    public LibraryRestoreResult RestoreAllAsNew(string backup)
    {
        var file=new FileInfo(backup);
        if(!file.Exists || file.Length is <=0 or >BundleMaxBytes || (file.Attributes&FileAttributes.ReparsePoint)!=0)
            throw new FormatException("Pacote inválido.");
        var staging=Directory.CreateDirectory(Path.Combine(folder,"bundle-"+Guid.NewGuid().ToString("N")));
        var isolated=new CatalogLibrary(staging.FullName,protector);
        var staged=new List<(string Db,string? Name)>();
        var published=new List<string>();
        try
        {
            using(var archive=ZipFile.OpenRead(backup))
            {
                if(archive.Entries.Count is <2 or >BundleMaxLists+1 ||
                    archive.Entries.Select(e=>e.FullName).Distinct(StringComparer.Ordinal).Count()!=archive.Entries.Count)
                    throw new FormatException("Entradas inválidas.");
                var entry=archive.GetEntry("manifest.json") ?? throw new FormatException("Manifesto ausente.");
                if(entry.Length is <=0 or >BundleManifestMax) throw new FormatException("Manifesto inválido.");
                BundleManifest manifest;
                using(var input=entry.Open())
                using(var memory=new MemoryStream())
                {
                    CopyBounded(input,memory,entry.Length);
                    memory.Position=0;
                    manifest=JsonSerializer.Deserialize<BundleManifest>(memory) ?? throw new FormatException("Manifesto inválido.");
                }
                if(manifest.Format!=1 || manifest.Preferences is null || manifest.Lists is null ||
                    manifest.Lists.Count is <1 or >BundleMaxLists || manifest.Lists.Count+1!=archive.Entries.Count)
                    throw new FormatException("Formato inválido.");
                long total=0;
                for(int i=0;i<manifest.Lists.Count;i++)
                {
                    var item=manifest.Lists[i];
                    if(item.Slot!=i+1 || item.Bytes is <=0 or >MaxBackupBytes ||
                        item.Sha256 is null || item.Sha256.Length!=64) throw new FormatException("Entrada inválida.");
                    ValidateBundleName(item.Name);
                    total=checked(total+item.Bytes);
                    if(total>BundleMaxBytes) throw new FormatException("Pacote excede 8 GiB.");
                    var dbEntry=archive.GetEntry(BundleEntryName(item.Slot)) ?? throw new FormatException("Lista ausente.");
                    if(dbEntry.Length!=item.Bytes) throw new FormatException("Tamanho divergente.");
                    var snapshot=Path.Combine(staging.FullName,"input-"+item.Slot+".lkobak");
                    using(var input=dbEntry.Open())
                    using(var output=new FileStream(snapshot,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                        CopyBounded(input,output,item.Bytes);
                    if(!string.Equals(FileDigest(snapshot),item.Sha256,StringComparison.OrdinalIgnoreCase))
                        throw new FormatException("Checksum divergente.");
                    int restored=isolated.RestoreAsNew(snapshot);
                    File.Delete(snapshot);
                    staged.Add((isolated.DatabasePath(restored),item.Name));
                }
                var result=new List<int>();
                int next=Numbers().Max();
                foreach(var item in staged)
                {
                    int number=checked(++next);
                    var target=DatabasePath(number);
                    var label=LabelPath(number);
                    // Não substituir DB, nome ou arquivos auxiliares de outra lista.
                    if(File.Exists(label) || File.Exists(target+"-wal") || File.Exists(target+"-shm"))
                        throw new IOException("Destino ocupado.");
                    File.Move(item.Db,target);
                    published.Add(target);
                    if(item.Name is not null)
                    {
                        using var output=new FileStream(label,FileMode.CreateNew,FileAccess.Write,FileShare.None);
                        published.Add(label);
                        using var writer=new StreamWriter(output);
                        writer.Write(item.Name);
                    }
                    result.Add(number);
                }
                return new(result.AsReadOnly(),manifest.Preferences.Normalized());
            }
        }
        catch
        {
            // Melhor esforço de reversão apenas dos arquivos criados nesta operação.
            foreach(var path in published.AsEnumerable().Reverse())
                try{File.Delete(path);}catch(IOException){}catch(UnauthorizedAccessException){}
            throw;
        }
        finally
        {
            try{staging.Delete(true);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }

    static void CopyBounded(Stream input,Stream output,long expected)
    {
        var buffer=new byte[81920];
        long total=0; int read;
        while((read=input.Read(buffer,0,buffer.Length))>0)
        {
            total+=read;
            if(total>expected) throw new FormatException("Entrada maior que o declarado.");
            output.Write(buffer,0,read);
        }
        if(total!=expected) throw new FormatException("Entrada truncada.");
    }
}
