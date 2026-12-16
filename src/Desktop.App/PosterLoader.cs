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
    static long _missing, _blocked, _network, _invalid, _loaded, _suppressed, _retry, _pipeline, _memoryHits, _diskHits, _cacheReadErrors, _cacheOnlyMisses, _decodeErrors;
    public static void RecordPipelineFailure() => Interlocked.Increment(ref _pipeline);
    sealed record Failure(DateTimeOffset Until);
    static readonly BoundedLruCache<Failure> Failures = new(128 * 1024);
    public static void ClearFailures() => Failures.Clear();
    static void RememberFailure(string key,int? status,bool invalid=false) =>
        Failures.Put(key,new(DateTimeOffset.UtcNow+ArtworkRetryPolicy.FailureLifetime(status,invalid)),128);
    static bool RecentFailure(string key) => Failures.TryGet(key,out var failure) && failure is not null && failure.Until>DateTimeOffset.UtcNow;
    public static string Diagnostics => $"Nesta sessão: {Interlocked.Read(ref _loaded)} downloads; {Interlocked.Read(ref _missing)} sem endereço; {Interlocked.Read(ref _blocked)} bloqueadas; {Interlocked.Read(ref _network)} falhas de rede; {Interlocked.Read(ref _invalid)} imagens inválidas; {Interlocked.Read(ref _suppressed)} consultas repetidas evitadas; {Interlocked.Read(ref _retry)} novas tentativas; {Interlocked.Read(ref _pipeline)} falhas de processamento/interface. Cache: {Interlocked.Read(ref _memoryHits)} RAM, {Interlocked.Read(ref _diskHits)} disco, {Interlocked.Read(ref _cacheOnlyMisses)} ausências sem rede, {Interlocked.Read(ref _cacheReadErrors)} falhas de leitura; {Interlocked.Read(ref _decodeErrors)} falhas de decodificação WPF. Contagem de tentativas, não de títulos únicos.";
    static readonly BoundedLruCache<ImageSource> Cache = new(new PerformanceMode(false).ArtworkCacheBytes);
    static readonly SemaphoreSlim Slots = new(3, 3);
    static readonly SemaphoreSlim DiskSlots = new(2, 2);
    static readonly string UserAgent = "LKO-PLAYER/" + typeof(PosterLoader).Assembly.GetName().Version?.ToString(3);
    // Faixas fixas: a mesma chave não faz dois downloads simultâneos, sem dicionário crescente.
    static readonly SemaphoreSlim[] KeySlots = Enumerable.Range(0,64).Select(_=>new SemaphoreSlim(1,1)).ToArray();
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
            ClearFailures();
            if (!includeDisk) return true;
            try { Disk?.Clear(); return true; } catch (Exception) { return false; }
        }
    }
    static readonly HttpClient Http = new(new HttpClientHandler
    {
        AllowAutoRedirect = false, UseCookies = false, UseDefaultCredentials = false,
        AutomaticDecompression = System.Net.DecompressionMethods.GZip | System.Net.DecompressionMethods.Deflate | System.Net.DecompressionMethods.Brotli
    }) { Timeout = Timeout.InfiniteTimeSpan };

    public static async Task<ImageSource?> LoadAsync(string? address, CancellationToken token, string identity, int dimension = 340, bool allowNetwork = true, HttpClient? transport = null)
    {
        bool allowHttp = AllowHttp;
        if (string.IsNullOrWhiteSpace(address)) { Interlocked.Increment(ref _missing); return null; }
        if (ArtworkAddress.Accept(address,allowHttp) is not { } url) { Interlocked.Increment(ref _blocked); return null; }
        if (dimension is < 1 or > 340) throw new ArgumentOutOfRangeException(nameof(dimension));
        // A chave do cache não contém o endereço nem parâmetros de acesso em texto.
        string key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url + "\n" + dimension + "\n" + identity)));
        token.ThrowIfCancellationRequested();
        if (Cache.TryGet(key, out var cached)) { Interlocked.Increment(ref _memoryHits); return cached; }
        // Miniatura já gravada não espera o download de outra chave na mesma faixa.
        await DiskSlots.WaitAsync(token).ConfigureAwait(false);
        BitmapSource? stored;
        try { stored = ReadDisk(key, dimension); }
        finally { DiskSlots.Release(); }
        if (stored is not null) { Interlocked.Increment(ref _diskHits); Remember(key, stored, token, null); return stored; }
        if (!allowNetwork) { Interlocked.Increment(ref _cacheOnlyMisses); return null; }
        var keySlot = KeySlots[Convert.ToInt32(key[..2],16) % KeySlots.Length];
        await keySlot.WaitAsync(token).ConfigureAwait(false);
        bool slot = false, ecoSlot = false;
        try
        {
            if (Cache.TryGet(key,out cached)) { Interlocked.Increment(ref _memoryHits); return cached; }
            // Um download lento não deve bloquear miniaturas que já estão no disco.
            await DiskSlots.WaitAsync(token).ConfigureAwait(false);
            BitmapSource? diskImage;
            try { diskImage = ReadDisk(key, dimension); }
            finally { DiskSlots.Release(); }
            if (diskImage is not null)
            {
                token.ThrowIfCancellationRequested();
                Interlocked.Increment(ref _diskHits);
                Remember(key, diskImage, token, null);
                return diskImage;
            }
            if (!allowNetwork) return null;
            if (RecentFailure(key)) { Interlocked.Increment(ref _suppressed); return null; }
            if (Economy) { await EcoSlot.WaitAsync(token).ConfigureAwait(false); ecoSlot = true; }
            await Slots.WaitAsync(token).ConfigureAwait(false);
            slot = true;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(12));
            using var response = await GetImageWithRetry(transport ?? Http,new Uri(url),allowHttp,timeout.Token).ConfigureAwait(false);
            if (response is null || !response.IsSuccessStatusCode) { Interlocked.Increment(ref _network); RememberFailure(key,response is null ? null : (int)response.StatusCode); return null; }
            if (response.Content.Headers.ContentLength > MaxBytes) { Interlocked.Increment(ref _invalid); RememberFailure(key,null,true); return null; }
            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            using var data = new MemoryStream();
            var buffer = new byte[16384];
            int n;
            while ((n = await stream.ReadAsync(buffer.AsMemory(), timeout.Token).ConfigureAwait(false)) > 0)
            {
                if (data.Length + n > MaxBytes) { Interlocked.Increment(ref _invalid); RememberFailure(key,null,true); return null; }
                data.Write(buffer, 0, n);
            }
            byte[]? png;
            try { png = ArtworkThumbnail.Decode(data.ToArray(),dimension); }
            catch (Exception) { Interlocked.Increment(ref _invalid); RememberFailure(key,null,true); return null; }
            if (png is null) { Interlocked.Increment(ref _invalid); RememberFailure(key,null,true); return null; }
            BitmapSource bitmap;
            try { bitmap = DecodePng(png,dimension); }
            catch (Exception)
            {
                Interlocked.Increment(ref _decodeErrors);
                RememberFailure(key,null,true);
                return null;
            }
            Interlocked.Increment(ref _loaded);
            token.ThrowIfCancellationRequested();
            Remember(key, bitmap, token, png);
            return bitmap;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception) { Interlocked.Increment(ref _network); if (!token.IsCancellationRequested) RememberFailure(key,null); return null; } // Não exibir URL nem mensagens de transporte.
        finally { if (slot) Slots.Release(); if (ecoSlot) EcoSlot.Release(); keySlot.Release(); }
    }

    static async Task<HttpResponseMessage?> GetImageWithRetry(HttpClient transport,Uri address,bool allowHttp,CancellationToken token)
    {
        var response = await GetImage(transport,address,allowHttp,token).ConfigureAwait(false);
        if (response is null) return null;
        var retryAfter = response.Headers.RetryAfter;
        var delay = ArtworkRetryPolicy.RetryDelay((int)response.StatusCode,
            retryAfter?.Delta ?? (retryAfter?.Date is { } date ? date-DateTimeOffset.UtcNow : null));
        if (delay is null) return response;
        response.Dispose();
        await Task.Delay(delay.Value,token).ConfigureAwait(false);
        Interlocked.Increment(ref _retry);
        return await GetImage(transport,address,allowHttp,token).ConfigureAwait(false);
    }

    static async Task<HttpResponseMessage?> GetImage(HttpClient transport,Uri address,bool allowHttp,CancellationToken token)
    {
        for (int hops=0; hops<=4; hops++)
        {
            if (ArtworkAddress.Accept(address.AbsoluteUri,allowHttp && AllowHttp) is null) return null;
            using var request = new HttpRequestMessage(HttpMethod.Get,address);
            request.Headers.Accept.ParseAdd("image/jpeg, image/png, image/webp, image/gif, image/*;q=0.8, */*;q=0.1");
            request.Headers.UserAgent.ParseAdd(UserAgent);
            var response = await transport.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false);
            if ((int)response.StatusCode is not (301 or 302 or 303 or 307 or 308)) return response;
            var next = ArtworkAddress.Redirect(address,response.Headers.Location,allowHttp && AllowHttp);
            response.Dispose();
            if (next is null || hops == 4) return null;
            address = next;
        }
        return null;
    }

    static BitmapSource DecodePng(byte[] bytes,int dimension)
    {
        // Validar as dimensões antes de decodificar e materializar os pixels uma única vez.
        if (bytes.Length < 24 || ArtworkThumbnail.Format(bytes) != "PNG")
            throw new InvalidDataException("Miniatura inválida.");
        int width = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16,4));
        int height = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20,4));
        if (width <= 0 || height <= 0 || width > dimension || height > dimension)
            throw new InvalidDataException("Dimensões da miniatura inválidas.");
        using var stream = new MemoryStream(bytes,writable:false);
        var decoder = new PngBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
        var frame = decoder.Frames[0];
        if (frame.PixelWidth != width || frame.PixelHeight != height)
            throw new InvalidDataException("Dimensões inconsistentes.");
        frame.Freeze();
        return frame;
    }

    static BitmapSource? ReadDisk(string key, int dimension)
    {
        try
        {
            return Disk?.Read(key) is { } bytes ? DecodePng(bytes,dimension) : null;
        }
        catch (Exception)
        {
            Interlocked.Increment(ref _cacheReadErrors);
            try { Disk?.Delete(key); } catch (Exception) { }
            return null;
        }
    }

    // O PNG já foi gerado de pixels novos pelo decoder, sem metadados da fonte.
    static void Remember(string key, BitmapSource bitmap, CancellationToken token, byte[]? data)
    {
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
