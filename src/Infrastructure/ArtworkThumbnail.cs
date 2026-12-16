using SkiaSharp;

namespace Infrastructure;

public static class ArtworkThumbnail
{
    public const int MaxBytes = 4 * 1024 * 1024;
    public const int MaxDimension = 4096;
    public const long MaxPixels = 8_388_608;

    public static string? Format(ReadOnlySpan<byte> data)
    {
        if (data.Length >= 3 && data[0] == 255 && data[1] == 216 && data[2] == 255) return "JPEG";
        if (data.Length >= 8 && data[..8].SequenceEqual(new byte[]{137,80,78,71,13,10,26,10})) return "PNG";
        if (data.Length >= 12 && data[..4].SequenceEqual("RIFF"u8) && data.Slice(8,4).SequenceEqual("WEBP"u8)) return "WEBP";
        if (data.Length >= 6 && (data[..6].SequenceEqual("GIF89a"u8) || data[..6].SequenceEqual("GIF87a"u8))) return "GIF";
        return null;
    }

    public static byte[]? Decode(byte[] bytes,int dimension)
    {
        if (dimension is < 1 or > 340) throw new ArgumentOutOfRangeException(nameof(dimension));
        if (bytes.Length > MaxBytes || Format(bytes) is not { } format) return null;
        using var source = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(source);
        if (codec is null || !string.Equals(codec.EncodedFormat.ToString(),format,StringComparison.OrdinalIgnoreCase))
            return null;
        var info = codec.Info;
        if (info.Width <= 0 || info.Height <= 0 || info.Width > MaxDimension ||
            info.Height > MaxDimension || (long)info.Width*info.Height > MaxPixels) return null;
        // Primeiro quadro, pixels RGBA; rejeitar decodificação parcial.
        var pixelInfo = new SKImageInfo(info.Width,info.Height,SKColorType.Rgba8888,SKAlphaType.Premul);
        using var bitmap = new SKBitmap(pixelInfo);
        if (bitmap.GetPixels() == IntPtr.Zero ||
            codec.GetPixels(pixelInfo,bitmap.GetPixels()) != SKCodecResult.Success) return null;
        double ratio = Math.Min(1d,dimension/(double)Math.Max(info.Width,info.Height));
        int width = Math.Max(1,(int)Math.Round(info.Width*ratio));
        int height = Math.Max(1,(int)Math.Round(info.Height*ratio));
        using var reduced = new SKBitmap(width,height,SKColorType.Rgba8888,SKAlphaType.Premul);
        if (!bitmap.ScalePixels(reduced,new SKSamplingOptions(SKFilterMode.Linear,SKMipmapMode.Linear))) return null;
        // O PNG vem de pixels novos, não carrega os metadados originais.
        using var png = reduced.Encode(SKEncodedImageFormat.Png,100);
        return png?.ToArray();
    }
}
