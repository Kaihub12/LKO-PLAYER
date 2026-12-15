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
    const int MaxBytes = 2 * 1024 * 1024;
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
        if (ArtworkAddress.Accept(address) is not { } url) return null;
        if (dimension is < 1 or > 340) throw new ArgumentOutOfRangeException(nameof(dimension));
        // A chave do cache não contém o endereço nem parâmetros de acesso em texto.
        string key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url + "\n" + dimension)));
        token.ThrowIfCancellationRequested();
        if (Cache.TryGet(key, out var cached)) return cached;
        await Slots.WaitAsync(token).ConfigureAwait(false);
        try
        {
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
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > MaxBytes) return null;
            var type = response.Content.Headers.ContentType?.MediaType;
            if (type is not ("image/jpeg" or "image/png")) return null;
            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            using var data = new MemoryStream();
            var buffer = new byte[16384];
            int n;
            while ((n = await stream.ReadAsync(buffer.AsMemory(), timeout.Token).ConfigureAwait(false)) > 0)
            {
                if (data.Length + n > MaxBytes) return null;
                data.Write(buffer, 0, n);
            }
            data.Position = 0;
            BitmapDecoder decoder = type == "image/jpeg"
                ? new JpegBitmapDecoder(data, BitmapCreateOptions.DelayCreation, BitmapCacheOption.OnDemand)
                : new PngBitmapDecoder(data, BitmapCreateOptions.DelayCreation, BitmapCacheOption.OnDemand);
            var frame = decoder.Frames[0];
            if (frame.PixelWidth <= 0 || frame.PixelHeight <= 0 || frame.PixelWidth > 4096 || frame.PixelHeight > 4096)
                return null;
            data.Position = 0;
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = data;
            if (frame.PixelWidth >= frame.PixelHeight) bitmap.DecodePixelWidth = dimension;
            else bitmap.DecodePixelHeight = dimension;
            bitmap.EndInit();
            bitmap.Freeze();
            token.ThrowIfCancellationRequested();
            Remember(key, bitmap, token, persist: true);
            return bitmap;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception) { return null; } // Não exibir URL nem mensagens de transporte.
        finally { Slots.Release(); }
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
