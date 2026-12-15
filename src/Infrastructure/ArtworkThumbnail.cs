using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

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
        return null;
    }

    public static byte[]? Decode(byte[] bytes,int dimension)
    {
        if (dimension is < 1 or > 340) throw new ArgumentOutOfRangeException(nameof(dimension));
        if (bytes.Length > MaxBytes || Format(bytes) is null) return null;
        using var source = new MemoryStream(bytes,writable:false);
        var options = new DecoderOptions { MaxFrames = 1, SkipMetadata = true };
        var info = Image.Identify(options,source);
        if (info.Width <= 0 || info.Height <= 0 || info.Width > MaxDimension ||
            info.Height > MaxDimension || (long)info.Width*info.Height > MaxPixels) return null;
        source.Position = 0;
        using var image = Image.Load<Rgba32>(options,source);
        if (image.Width > dimension || image.Height > dimension)
            image.Mutate(x=>x.Resize(new ResizeOptions { Size = new Size(dimension,dimension), Mode = ResizeMode.Max }));
        var pixels = new Rgba32[checked(image.Width*image.Height)];
        image.CopyPixelDataTo(pixels);
        using var clean = Image.LoadPixelData<Rgba32>(pixels,image.Width,image.Height);
        using var result = new MemoryStream();
        clean.SaveAsPng(result);
        return result.ToArray();
    }
}
