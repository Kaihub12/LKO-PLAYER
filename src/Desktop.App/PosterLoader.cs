using System.IO;
using System.Net.Http;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Core.Domain;
using Infrastructure;
using System.Security.Cryptography;
using System.Text;

namespace Desktop.App;

static class PosterLoader
{
    const int MaxBytes = ArtworkThumbnail.MaxBytes;
    static readonly SemaphoreSlim EcoSlot = new(1,1);
    static volatile bool Economy, AllowHttp;
    static long _missing, _blocked, _network, _invalid, _loaded;
    public static string Diagnostics => $"Nesta sessão: {Interlocked.Read(ref _loaded)} downloads; {Interlocked.Read(ref _missing)} sem endereço; {Interlocked.Read(ref _blocked)} bloqueadas; {Interlocked.Read(ref _network)} falhas de rede; {Interlocked.Read(ref _invalid)} imagens inválidas. Contagem de tentativas, não de títulos únicos.";
    static readonly BoundedLruCache<ImageSource> Cache = new(new PerformanceMode(false).ArtworkCacheBytes);
    static readonly SemaphoreSlim Slots = new(3, 3);
    static readonly object CacheGate = new();
    static ArtworkDiskCache? Disk;
    public static long CacheBytes => Cache.Used;
    public static long? DiskBytes
    {
        get { try { return Disk?.Used; } catch (Exception) { return null; } }
    }
    public static void Configure(string folder, PerformanceMode mode)
    {
        lock (CacheGate)
        {
            Economy = mode.Economy;
            AllowHttp = mode.AllowHttpArtwork;
            Cache.Resize(mode.ArtworkCacheBytes);
            Disk ??= new ArtworkDiskCache(Path.Combine(folder, "artwork-cache"), mode.ArtworkDiskBytes);
            try { Disk.Resize(mode.ArtworkDiskBytes); } catch (Exception) { /* cache não é essencial */ }
        }
    }
    public static bool ClearCache(bool includeDisk)
    {
        lock (CacheGate)
        {
            Cache.Clear();
            if (!includeDisk) return true;
            try { Disk?.Clear(); return true; } catch (Exception) { return false; }
        }
    }
    static readonly HttpClient Http = new(new HttpClientHandler
    {
        AllowAutoRedirect = false, UseCookies = false, UseDefaultCredentials = false
    }) { Timeout = Timeout.InfiniteTimeSpan };

    public static async Task<ImageSource?> LoadAsync(string? address, CancellationToken token, int dimension = 340, bool allowNetwork = true)
    {
        bool allowHttp = AllowHttp;
        if (string.IsNullOrWhiteSpace(address)) { Interlocked.Increment(ref _missing); return null; }
        if (ArtworkAddress.Accept(address,allowHttp) is not { } url) { Interlocked.Increment(ref _blocked); return null; }
        if (dimension is < 1 or > 340) throw new ArgumentOutOfRangeException(nameof(dimension));
        // A chave do cache não contém o endereço nem parâmetros de acesso em texto.
        string key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url + "\n" + dimension)));
        token.ThrowIfCancellationRequested();
        if (Cache.TryGet(key, out var cached)) return cached;
        bool eco = Economy;
        if (eco) await EcoSlot.WaitAsync(token).ConfigureAwait(false);
        bool slot = false;
        try
        {
            await Slots.WaitAsync(token).ConfigureAwait(false);
            slot = true;
            if (Cache.TryGet(key, out cached)) return cached;
            var diskImage = ReadDisk(key, dimension);
            if (diskImage is not null)
            {
                token.ThrowIfCancellationRequested();
                Remember(key, diskImage, token, persist: false);
                return diskImage;
            }
            if (!allowNetwork) return null;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(12));
            using var response = await GetImage(new Uri(url),allowHttp,timeout.Token).ConfigureAwait(false);
            if (response is null || !response.IsSuccessStatusCode) { Interlocked.Increment(ref _network); return null; }
            if (response.Content.Headers.ContentLength > MaxBytes) { Interlocked.Increment(ref _invalid); return null; }
            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            using var data = new MemoryStream();
            var buffer = new byte[16384];
            int n;
            while ((n = await stream.ReadAsync(buffer.AsMemory(), timeout.Token).ConfigureAwait(false)) > 0)
            {
                if (data.Length + n > MaxBytes) { Interlocked.Increment(ref _invalid); return null; }
                data.Write(buffer, 0, n);
            }
            byte[]? png;
            try { png = ArtworkThumbnail.Decode(data.ToArray(),dimension); }
            catch (Exception) { Interlocked.Increment(ref _invalid); return null; }
            if (png is null) { Interlocked.Increment(ref _invalid); return null; }
            using var reduced = new MemoryStream(png,writable:false);
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = reduced;
            bitmap.EndInit();
            bitmap.Freeze();
            Interlocked.Increment(ref _loaded);
            token.ThrowIfCancellationRequested();
            Remember(key, bitmap, token, persist: true);
            return bitmap;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception) { Interlocked.Increment(ref _network); return null; } // Não exibir URL nem mensagens de transporte.
        finally { if (slot) Slots.Release(); if (eco) EcoSlot.Release(); }
    }

    static async Task<HttpResponseMessage?> GetImage(Uri address,bool allowHttp,CancellationToken token)
    {
        for (int hops=0; hops<=4; hops++)
        {
            if (ArtworkAddress.Accept(address.AbsoluteUri,allowHttp && AllowHttp) is null) return null;
            using var request = new HttpRequestMessage(HttpMethod.Get,address);
            request.Headers.Accept.ParseAdd("image/jpeg, image/png, image/webp, */*;q=0.1");
            var response = await Http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false);
            if ((int)response.StatusCode is not (301 or 302 or 303 or 307 or 308)) return response;
            var next = ArtworkAddress.Redirect(address,response.Headers.Location,allowHttp && AllowHttp);
            response.Dispose();
            if (next is null || hops == 4) return null;
            address = next;
        }
        return null;
    }

    static BitmapSource? ReadDisk(string key, int dimension)
    {
        try
        {
            if (Disk?.Read(key) is not { } bytes) return null;
            using var stream = new MemoryStream(bytes, writable: false);
            var decoder = new PngBitmapDecoder(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.OnDemand);
            var frame = decoder.Frames[0];
            if (frame.PixelWidth is <= 0 || frame.PixelHeight is <= 0 ||
                frame.PixelWidth > dimension || frame.PixelHeight > dimension)
                throw new InvalidDataException("Miniatura inválida.");
            stream.Position = 0;
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception)
        {
            try { Disk?.Delete(key); } catch (Exception) { }
            return null;
        }
    }

    static void Remember(string key, BitmapSource bitmap, CancellationToken token, bool persist)
    {
        byte[]? data = null;
        if (persist)
        {
            try
            {
                // Reencodificar somente os pixels reduzidos, sem copiar os metadados da fonte.
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap, null, null, null));
                using var stream = new MemoryStream();
                encoder.Save(stream);
                if (stream.Length <= ArtworkDiskCache.MaxEntryBytes) data = stream.ToArray();
            }
            catch (Exception) { }
        }
        lock (CacheGate)
        {
            token.ThrowIfCancellationRequested();
            var weight = Math.Max(4096L, (long)bitmap.PixelWidth * bitmap.PixelHeight *
                Math.Max(4, (bitmap.Format.BitsPerPixel + 7) / 8));
            Cache.Put(key, bitmap, weight);
            if (data is not null)
                try { Disk?.Put(key, data); } catch (Exception) { }
        }
    }
}
