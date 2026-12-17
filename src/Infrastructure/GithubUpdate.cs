using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace Infrastructure;

public sealed record GithubRelease(Version Version,string Zip,string Checksum);
public sealed record GithubReleaseStatus(GithubRelease? LatestPackage,Version? IncompleteRelease)
{
    public GithubRelease? UpdateFor(Version current) =>
        LatestPackage is { } release && release.Version>current ? release : null;
}
public sealed record UpdateDownloadProgress(long BytesReceived,long? TotalBytes,bool IsVerifying=false);

public static partial class GithubUpdate
{
    const string Repo="Kaihub12/LKO-PLAYER";
    const string Base="https://github.com/"+Repo+"/releases/download/";
    const long MaxZip=700L*1024*1024, MaxExpanded=2L*1024*1024*1024;
    public static Version CurrentVersion { get; }=typeof(GithubUpdate).Assembly.GetName().Version is { } v ? new(v.Major,v.Minor,v.Build) : new(0,0,0);
    static readonly HttpClient Http=new(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false,UseDefaultCredentials=false}){Timeout=Timeout.InfiniteTimeSpan};

    public static GithubRelease? SelectRelease(string json,Version current) =>
        InspectReleases(json).UpdateFor(current);

    public static GithubReleaseStatus InspectReleases(string json)
    {
        using var doc=JsonDocument.Parse(json);
        GithubRelease? best=null;
        Version? incomplete=null;
        foreach(var release in doc.RootElement.EnumerateArray())
        {
            if(release.GetProperty("draft").GetBoolean()) continue;
            var tag=release.GetProperty("tag_name").GetString() ?? "";
            if(!tag.StartsWith("v",StringComparison.Ordinal) || !Version.TryParse(tag[1..],out var version) ||
                tag!="v"+version || version.Build<0 || version.Revision!=-1 || (best is not null && version<=best.Version)) continue;
            var name=$"LKO-PLAYER-{version}-win-x64.zip";
            string zip=Base+tag+"/"+name, hash=zip+".sha256";
            var urls=release.GetProperty("assets").EnumerateArray().Where(IsAvailableAsset)
                .Select(a=>a.GetProperty("browser_download_url").GetString()).ToHashSet(StringComparer.Ordinal);
            if(urls.Contains(zip) && urls.Contains(hash)) best=new(version,zip,hash);
            else if(incomplete is null || version>incomplete) incomplete=version;
        }
        return new(best,(best is null || incomplete>best.Version) ? incomplete : null);
    }

    static bool IsAvailableAsset(JsonElement asset) =>
        (!asset.TryGetProperty("state",out var state) || state.GetString()=="uploaded") &&
        (!asset.TryGetProperty("size",out var size) || (size.ValueKind==JsonValueKind.Number && size.TryGetInt64(out var bytes) && bytes>0));

    public static async Task<GithubReleaseStatus> CheckPublishedAsync(CancellationToken ct)
    {
        using var response=await Get(new Uri("https://api.github.com/repos/"+Repo+"/releases?per_page=50"),ct);
        var json=await ReadSmall(response,2*1024*1024,ct);
        return InspectReleases(json);
    }

    public static async Task<GithubRelease?> FindAsync(CancellationToken ct) =>
        (await CheckPublishedAsync(ct)).UpdateFor(CurrentVersion);

    static bool Trusted(Uri uri)=>uri.Scheme=="https" && uri.IsDefaultPort && uri.UserInfo.Length==0 &&
        (uri.Host is "github.com" or "api.github.com" or "release-assets.githubusercontent.com" or "objects.githubusercontent.com");

    static Task<HttpResponseMessage> Get(Uri uri,CancellationToken ct) =>
        GetOfficialResponseAsync(uri,Http,Task.Delay,ct);

    // Só repete GET de origem permitida antes de ler o corpo. Um redirecionamento
    // não renova a tentativa, e nenhuma verificação de integridade é repetida.
    internal static async Task<HttpResponseMessage> GetOfficialResponseAsync(Uri uri,HttpClient client,
        Func<TimeSpan,CancellationToken,Task> wait,CancellationToken ct)
    {
        int redirects=0;
        bool retried=false;
        while(true)
        {
            ct.ThrowIfCancellationRequested();
            if(!Trusted(uri)) throw new InvalidDataException("Destino de atualização inválido.");
            using var req=new HttpRequestMessage(HttpMethod.Get,uri);
            req.Headers.UserAgent.ParseAdd("LKO-PLAYER-Updater/1.0");
            var response=await client.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,ct);
            if((int)response.StatusCode is 301 or 302 or 303 or 307 or 308)
            {
                var next=response.Headers.Location;
                response.Dispose();
                if(++redirects>5) throw new InvalidDataException("Redirecionamentos demais.");
                if(next is null || !Uri.TryCreate(uri,next,out var resolved)) throw new InvalidDataException();
                uri=resolved; continue;
            }
            if(!retried && ShortRetryDelay(response) is { } delay)
            {
                response.Dispose();
                retried=true;
                await wait(delay,ct);
                continue;
            }
            if(!response.IsSuccessStatusCode) { response.Dispose(); throw new HttpRequestException("Falha no download oficial."); }
            return response;
        }
    }

    static TimeSpan? ShortRetryDelay(HttpResponseMessage response)
    {
        int status=(int)response.StatusCode;
        if(status is not (429 or 502 or 503 or 504)) return null;
        var hint=response.Headers.RetryAfter;
        // Não insista em limitação sem prazo ou com cabeçalho ilegível.
        if(hint is null && (status==429 || response.Headers.Contains("Retry-After"))) return null;
        TimeSpan delay=hint?.Delta ?? (hint?.Date-DateTimeOffset.UtcNow) ?? TimeSpan.FromSeconds(1);
        if(delay>TimeSpan.FromSeconds(15)) return null;
        return delay<TimeSpan.FromSeconds(1) ? TimeSpan.FromSeconds(1) : delay;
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

    static void VerifyHash(string file,string expected,CancellationToken ct)
    {
        if(expected.Length!=64 || !expected.All(Uri.IsHexDigit)) throw new InvalidDataException("SHA-256 inválido.");
        using var input=File.OpenRead(file);
        if(!PackageHash(input,ct).Equals(expected,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("SHA-256 divergente.");
    }

    internal static string PackageHash(Stream input, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = System.Buffers.ArrayPool<byte>.Shared.Rent(64 * 1024);
        try
        {
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                int count = input.Read(buffer, 0, 64 * 1024);
                if (count == 0) break;
                hash.AppendData(buffer, 0, count);
            }
            ct.ThrowIfCancellationRequested();
            return Convert.ToHexString(hash.GetHashAndReset());
        }
        finally { System.Buffers.ArrayPool<byte>.Shared.Return(buffer); }
    }

    internal static string VerifyPackage(string folder,Version version, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var manifest=Path.Combine(folder,"package-manifest.json");
        RejectLink(folder);
        RejectLink(manifest);
        // Uma única inspeção, com cancelamento antes de acessar cada entrada.
        var remaining=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var path in EnumerateUnlinkedFiles(folder,ct))
        {
            if(path==manifest) continue;
            if(!remaining.Add(path) || remaining.Count>20000) throw new InvalidDataException();
        }
        if(new FileInfo(manifest).Length>4*1024*1024) throw new InvalidDataException();
        ct.ThrowIfCancellationRequested();
        using var doc=JsonDocument.Parse(File.ReadAllText(manifest));
        var root=doc.RootElement;
        string commit=root.GetProperty("commit").GetString() ?? "";
        if(root.GetProperty("version").GetString()!=version.ToString() || commit.Length!=40 || !commit.All(Uri.IsHexDigit)) throw new InvalidDataException();
        bool hasExecutable=false;
        foreach(var entry in root.GetProperty("files").EnumerateArray())
        {
            ct.ThrowIfCancellationRequested();
            var path=SafePath(folder,entry.GetProperty("path").GetString() ?? "");
            if(!remaining.Remove(path)) throw new InvalidDataException();
            RejectLink(path);
            VerifyHash(path,entry.GetProperty("sha256").GetString() ?? "",ct);
            hasExecutable|=path.Equals(Path.Combine(folder,"Desktop.App.exe"),StringComparison.OrdinalIgnoreCase);
        }
        ct.ThrowIfCancellationRequested();
        if(!hasExecutable || remaining.Count!=0) throw new InvalidDataException();
        return version+"-"+commit;
    }

    static void ValidateDownloadLength(long? totalBytes)
    {
        if(totalBytes is <=0 or >MaxZip) throw new InvalidDataException("Tamanho do ZIP inválido.");
    }

    internal static async Task CopyPackageAsync(Stream input,Stream output,long? totalBytes,
        IProgress<UpdateDownloadProgress>? progress,CancellationToken ct)
    {
        ValidateDownloadLength(totalBytes);
        ct.ThrowIfCancellationRequested();
        var buffer=System.Buffers.ArrayPool<byte>.Shared.Rent(64*1024);
        try
        {
            long received=0, lastReport=0;
            progress?.Report(new(0,totalBytes));
            int count;
            while((count=await input.ReadAsync(buffer.AsMemory(0,64*1024),ct))>0)
            {
                received+=count;
                if(received>(totalBytes ?? MaxZip)) throw new InvalidDataException("Tamanho do ZIP excedido.");
                await output.WriteAsync(buffer.AsMemory(0,count),ct);
                if(received-lastReport>=1024*1024)
                {
                    progress?.Report(new(received,totalBytes));
                    lastReport=received;
                }
            }
            ct.ThrowIfCancellationRequested();
            if(received==0 || (totalBytes.HasValue && received!=totalBytes.Value))
                throw new InvalidDataException("Download do ZIP incompleto.");
            if(received!=lastReport) progress?.Report(new(received,totalBytes));
        }
        finally { System.Buffers.ArrayPool<byte>.Shared.Return(buffer); }
    }

    public static async Task<PreparedUpdate> PrepareAsync(GithubRelease release,CancellationToken ct, IProgress<UpdateDownloadProgress>? downloadProgress = null)
    {
        var expected=Base+"v"+release.Version+"/LKO-PLAYER-"+release.Version+"-win-x64.zip";
        if(release.Version<=CurrentVersion || release.Zip!=expected || release.Checksum!=expected+".sha256") throw new InvalidDataException();
        var root=InstallRoot;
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
            string commit = await VerifyOriginAsync(release.Version,hash,ct);
            var zip=Path.Combine(work,"package.zip");
            using(var response=await Get(new Uri(release.Zip),ct))
            {
                var length=response.Content.Headers.ContentLength;
                ValidateDownloadLength(length);
                await using var input=await response.Content.ReadAsStreamAsync(ct);
                await using var output=File.Create(zip);
                await CopyPackageAsync(input,output,length,downloadProgress,ct);
            }
            downloadProgress?.Report(new(0,null,IsVerifying:true));
            ct.ThrowIfCancellationRequested();
            VerifyHash(zip,hash,ct);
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
            var key=VerifyPackage(stage,release.Version,ct);
            if (key != release.Version+"-"+commit) throw new InvalidDataException();
            var digest = ManifestDigest(stage);
            var target = Path.Combine(versions,key);
            if (Directory.Exists(target))
            {
                if (VerifyPackage(target,release.Version,ct)!=key || ManifestDigest(target)!=digest)
                    throw new InvalidDataException();
            }
            else Directory.Move(stage,target);
            return new PreparedUpdate(key,digest,Path.Combine(target,"Desktop.App.exe"));
        }
        finally { try { Directory.Delete(work,true); } catch(Exception) {} }
    }
}
