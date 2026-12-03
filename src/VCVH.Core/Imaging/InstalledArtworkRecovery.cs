using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace VCVH.Core.Imaging;

public static class InstalledArtworkRecovery
{
    // Only recover pixels within the illustration opening. A finished canvas is not a layered project.
    public static (Image<Rgba32> Source, Image<L8> Mask) Recover(Image<Rgba32> canvas, CardFrameStyle style)
    {
        if (canvas.Width != 704 || canvas.Height != 1024)
            throw new InvalidDataException("The installed image is not a 704 × 1024 composition.");
        var rect = OverFrameAutoArtComposer.ResolveCustomBackgroundArtWindow(style);
        var source = canvas.Clone(ctx => ctx.Crop(rect));
        var mask = new Image<L8>(source.Width, source.Height);
        try
        {
            for (int y = 0; y < source.Height; y++)
            for (int x = 0; x < source.Width; x++)
            {
                var pixel = source[x, y];
                // Native foil pixels are artwork, not transparent holes.
                if (pixel.A != 0) { pixel.A = 255; mask[x,y] = new L8(255); }
                source[x,y] = pixel;
            }
            return (source, mask);
        }
        catch { source.Dispose(); mask.Dispose(); throw; }
    }
}
