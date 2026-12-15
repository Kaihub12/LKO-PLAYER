using System.IO.Compression;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Reflection;

namespace Infrastructure;

public sealed record GithubRelease(Version Version,string Zip,string Checksum);

public static class GithubUpdate
{
    const string Repo="Kaihub12/LKO-PLAYER";
    const string Base="https://github.com/"+Repo+"/releases/download/";
    const long MaxZip=700L*1024*1024, MaxExpanded=2L*1024*1024*1024;
    public static Version CurrentVersion { get; }=typeof(GithubUpdate).Assembly.GetName().Version is { } v ? new(v.Major,v.Minor,v.Build) : new(0,0,0);
    static readonly HttpClient Http=new(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false,UseDefaultCredentials=false}){Timeout=Timeout.InfiniteTimeSpan};

    public static GithubRelease? SelectRelease(string json,Version current)
    {
        using var doc=JsonDocument.Parse(json);
        GithubRelease? best=null;
        foreach(var release in doc.RootElement.EnumerateArray())
        {
            if(release.GetProperty("draft").GetBoolean()) continue;
            var tag=release.GetProperty("tag_name").GetString() ?? "";
            if(!tag.StartsWith("v",StringComparison.Ordinal) || !Version.TryParse(tag[1..],out var version) ||
                version.Build<0 || version.Revision!=-1 || version<=current || (best is not null && version<=best.Version)) continue;
            var name=$"LKO-PLAYER-{version}-win-x64.zip";
            string zip=Base+tag+"/"+name, hash=zip+".sha256";
            var urls=release.GetProperty("assets").EnumerateArray()
                .Select(a=>a.GetProperty("browser_download_url").GetString()).ToHashSet(StringComparer.Ordinal);
            if(urls.Contains(zip) && urls.Contains(hash)) best=new(version,zip,hash);
        }
        return best;
    }

    public static async Task<GithubRelease?> FindAsync(CancellationToken ct)
    {
        using var response=await Get(new Uri("https://api.github.com/repos/"+Repo+"/releases?per_page=50"),ct);
        var json=await ReadSmall(response,2*1024*1024,ct);
        return SelectRelease(json,CurrentVersion);
    }

    static bool Trusted(Uri uri)=>uri.Scheme=="https" && uri.IsDefaultPort && uri.UserInfo.Length==0 &&
        (uri.Host is "github.com" or "api.github.com" or "release-assets.githubusercontent.com" or "objects.githubusercontent.com");

    static async Task<HttpResponseMessage> Get(Uri uri,CancellationToken ct)
    {
        for(int n=0;n<=5;n++)
        {
            if(!Trusted(uri)) throw new InvalidDataException("Destino de atualização inválido.");
            using var req=new HttpRequestMessage(HttpMethod.Get,uri);
            req.Headers.UserAgent.ParseAdd("LKO-PLAYER-Updater/1.0");
            var response=await Http.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,ct);
            if((int)response.StatusCode is 301 or 302 or 303 or 307 or 308)
            {
                var next=response.Headers.Location;
                response.Dispose();
                if(next is null || !Uri.TryCreate(uri,next,out var resolved)) throw new InvalidDataException();
                uri=resolved; continue;
            }
            if(!response.IsSuccessStatusCode) { response.Dispose(); throw new HttpRequestException("Falha no download oficial."); }
            return response;
        }
        throw new InvalidDataException("Redirecionamentos demais.");
    }

    static async Task<string> ReadSmall(HttpResponseMessage response,int max,CancellationToken ct)
    {
        using var data=new MemoryStream();
        await using var input=await response.Content.ReadAsStreamAsync(ct);
        var buffer=new byte[8192]; int n;
        while((n=await input.ReadAsync(buffer,ct))>0)
        {
            if(data.Length+n>max) throw new InvalidDataException();
            data.Write(buffer,0,n);
        }
        return System.Text.Encoding.UTF8.GetString(data.ToArray());
    }

    public static string SafePath(string root,string relative)
    {
        var name=relative.Replace('\\','/');
        if(name.Length==0 || name.StartsWith('/') || name.Contains(':') ||
            name.Split('/').Any(part=>part.Length==0 || part is "." or ".." || part.EndsWith('.') || part.EndsWith(' ')))
            throw new InvalidDataException("Caminho inválido.");
        var full=Path.GetFullPath(Path.Combine(root,name));
        if(!full.StartsWith(Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Caminho fora do pacote.");
        return full;
    }

    static void VerifyHash(string file,string expected)
    {
        if(expected.Length!=64 || !expected.All(Uri.IsHexDigit)) throw new InvalidDataException("SHA-256 inválido.");
        using var input=File.OpenRead(file);
        if(!Convert.ToHexString(SHA256.HashData(input)).Equals(expected,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("SHA-256 divergente.");
    }

    static string VerifyPackage(string folder,Version version)
    {
        var manifest=Path.Combine(folder,"package-manifest.json");
        if(new FileInfo(manifest).Length>4*1024*1024) throw new InvalidDataException();
        using var doc=JsonDocument.Parse(File.ReadAllText(manifest));
        var root=doc.RootElement;
        string commit=root.GetProperty("commit").GetString() ?? "";
        if(root.GetProperty("version").GetString()!=version.ToString() || commit.Length!=40 || !commit.All(Uri.IsHexDigit)) throw new InvalidDataException();
        var files=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var entry in root.GetProperty("files").EnumerateArray())
        {
            var path=SafePath(folder,entry.GetProperty("path").GetString() ?? "");
            if(!files.Add(path) || files.Count>20000) throw new InvalidDataException();
            if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0) throw new InvalidDataException();
            VerifyHash(path,entry.GetProperty("sha256").GetString() ?? "");
        }
        if(!files.Contains(Path.Combine(folder,"Desktop.App.exe")) ||
            Directory.EnumerateFileSystemEntries(folder,"*",SearchOption.AllDirectories).Any(p=>(File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0) ||
            Directory.EnumerateFiles(folder,"*",SearchOption.AllDirectories).Any(p=>p!=manifest && !files.Contains(p))) throw new InvalidDataException();
        return version+"-"+commit;
    }

    public static async Task<string> InstallAsync(GithubRelease release,CancellationToken ct)
    {
        var expected=Base+"v"+release.Version+"/LKO-PLAYER-"+release.Version+"-win-x64.zip";
        if(release.Version<=CurrentVersion || release.Zip!=expected || release.Checksum!=expected+".sha256") throw new InvalidDataException();
        var root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LKO Player");
        var versions=Path.Combine(root,"versions");
        Directory.CreateDirectory(versions);
        if((File.GetAttributes(root)&FileAttributes.ReparsePoint)!=0 || (File.GetAttributes(versions)&FileAttributes.ReparsePoint)!=0) throw new InvalidDataException();
        var work=Path.Combine(root,".update-"+Guid.NewGuid().ToString("N"));
        var stage=Path.Combine(work,"package");
        Directory.CreateDirectory(stage);
        try
        {
            using var hashResponse=await Get(new Uri(release.Checksum),ct);
            string hash=(await ReadSmall(hashResponse,4096,ct)).Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries).First();
            var zip=Path.Combine(work,"package.zip");
            using(var response=await Get(new Uri(release.Zip),ct))
            {
                if(response.Content.Headers.ContentLength>MaxZip) throw new InvalidDataException();
                await using var input=await response.Content.ReadAsStreamAsync(ct);
                await using var output=File.Create(zip);
                byte[] buffer=new byte[65536]; long total=0; int n;
                while((n=await input.ReadAsync(buffer,ct))>0)
                {
                    if((total+=n)>MaxZip) throw new InvalidDataException();
                    await output.WriteAsync(buffer.AsMemory(0,n),ct);
                }
            }
            VerifyHash(zip,hash);
            using(var archive=ZipFile.OpenRead(zip))
            {
                if(archive.Entries.Count>20000) throw new InvalidDataException();
                long total=0; var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach(var entry in archive.Entries)
                {
                    ct.ThrowIfCancellationRequested();
                    if(entry.Name.Length==0) continue;
                    if((entry.ExternalAttributes>>16 & 0xF000)==0xA000 || (entry.ExternalAttributes & 0x400)!=0) throw new InvalidDataException();
                    var path=SafePath(stage,entry.FullName);
                    if(!names.Add(path) || entry.Length<0 || (total+=entry.Length)>MaxExpanded) throw new InvalidDataException();
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    await using var input=entry.Open();
                    await using var output=new FileStream(path,FileMode.CreateNew);
                    byte[] buffer=new byte[65536]; long actual=0; int n;
                    while((n=await input.ReadAsync(buffer,ct))>0)
                    {
                        if((actual+=n)>entry.Length) throw new InvalidDataException();
                        await output.WriteAsync(buffer.AsMemory(0,n),ct);
                    }
                    if(actual!=entry.Length) throw new InvalidDataException();
                }
            }
            var key=VerifyPackage(stage,release.Version);
            var target=Path.Combine(versions,key);
            if(Directory.Exists(target))
            {
                if((File.GetAttributes(target)&FileAttributes.ReparsePoint)!=0 || VerifyPackage(target,release.Version)!=key) throw new InvalidDataException();
            }
            else Directory.Move(stage,target);
            var state=Path.Combine(root,"install-state.json");
            string previous="";
            if(File.Exists(state))
            {
                using var old=JsonDocument.Parse(File.ReadAllText(state));
                previous=old.RootElement.GetProperty("current").GetString() ?? "";
                if(!System.Text.RegularExpressions.Regex.IsMatch(previous,@"^\d+\.\d+\.\d+-[a-fA-F0-9]{40}$")) throw new InvalidDataException();
            }
            var exe=Path.Combine(target,"Desktop.App.exe");
            ct.ThrowIfCancellationRequested();
            if(previous!=key)
            {
                var temp=Path.Combine(work,"state.json");
                File.WriteAllText(temp,JsonSerializer.Serialize(new{current=key,previous}));
                File.Move(temp,state,true);
            }
            // Instalação por usuário; atalho .lnk via COM do Windows, sem scripts baixados.
            if(OperatingSystem.IsWindows())
            {
                try
                {
                    var type=Type.GetTypeFromProgID("WScript.Shell");
                    if(type is not null)
                    {
                        dynamic shell=Activator.CreateInstance(type)!;
                        dynamic shortcut=shell.CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),"LKO PLAYER.lnk"));
                        shortcut.TargetPath=exe; shortcut.WorkingDirectory=target; shortcut.Save();
                    }
                }
                catch(Exception) { /* versão instalada e caminho retornado continuam válidos */ }
            }
            return exe;
        }
        finally { try { Directory.Delete(work,true); } catch(Exception) {} }
    }
}
