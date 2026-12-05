using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.PixelFormats;

namespace VCVH.Core.Imaging;

/// <summary>Standalone decoded RGBA8 editing, without game assets or resizing.</summary>
public static class ImageReinterpretation
{
    public const long MaxPixels = 32_000_000;
    public static Image<Rgba32> Load(string path)
    {
        if (!ImagePreparation.SupportedExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
            throw new InvalidDataException("Choose a PNG, JPEG, BMP or WebP image.");
        // Read the actual PNG signature and IHDR bit depth, not just the extension.
        // Do not silently quantize a high-bit-depth source to RGBA8.
        using (var input = File.OpenRead(path))
        {
            Span<byte> header = stackalloc byte[25];
            if (input.Length >= header.Length)
            {
                input.ReadExactly(header);
                if (header[..8].SequenceEqual(new byte[] {137,80,78,71,13,10,26,10}) && header[24] == 16)
                    throw new InvalidDataException("16-bit PNG is not supported by the RGBA8 filter; no conversion was made.");
            }
        }
        var info = SafeImage.Identify(path);
        if (info.Width <= 0 || info.Height <= 0 || (long)info.Width * info.Height > MaxPixels)
            throw new InvalidDataException("Image exceeds the 32 megapixel editing limit.");
        var image = SafeImage.Load<Rgba32>(path);
        if (image.Frames.Count != 1 || image.Width != info.Width || image.Height != info.Height)
        {
            image.Dispose();
            throw new InvalidDataException("Only single-frame images with unchanged dimensions are supported.");
        }
        return image;
    }

    public static Image<Rgba32> Render(Image<Rgba32> source, bool enabled)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.Frames.Count != 1 || (long)source.Width * source.Height > MaxPixels)
            throw new InvalidDataException("Unsupported image dimensions or frame count.");
        var copy = source.Clone();
        try
        {
            if (enabled) UnifiedImageRestoration.ApplyFast(copy);
            return copy;
        }
        catch { copy.Dispose(); throw; }
    }

    public static void SaveNewPng(Image<Rgba32> image, string path)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (!string.Equals(Path.GetExtension(path), ".png", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The output must be PNG.");
        string full = Path.GetFullPath(path);
        if (File.Exists(full)) throw new IOException("Choose a new filename; existing files are not overwritten.");
        string temp = full + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                image.Save(stream, new PngEncoder { ColorType = PngColorType.RgbWithAlpha, BitDepth = PngBitDepth.Bit8 });
            // Verify the actual lossless round-trip (including invisible RGB) before publishing.
            using (var decoded = SafeImage.Load<Rgba32>(temp))
            {
                if (decoded.Size != image.Size || decoded.Frames.Count != 1)
                    throw new IOException("PNG dimension verification failed.");
                for (int y=0;y<image.Height;y++)
                for (int x=0;x<image.Width;x++)
                    if (decoded[x,y] != image[x,y])
                        throw new IOException("PNG pixel verification failed.");
            }
            File.Move(temp, full, false);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
