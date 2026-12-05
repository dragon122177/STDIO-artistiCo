using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace VCVH.Core.Imaging;

/// <summary>Opt-in illustration enhancement with a bounded local super-resolution model.
/// Output geometry and alpha belong to the prepared canvas, never to the network.
/// This is visual restoration, not a provenance detector.</summary>
public static class NeuralImageRestoration
{
    public static Image<Rgba32> Prepare(Image<Rgba32> source, int maxSide)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.Frames.Count != 1 || (long)source.Width * source.Height > ImageReinterpretation.MaxPixels || maxSide < 0)
            throw new ArgumentException("Unsupported canvas.");
        if (maxSide == 0 || Math.Max(source.Width, source.Height) <= maxSide) return source.Clone();
        return source.Clone(c => c.Resize(new ResizeOptions
        {
            Size = new Size(maxSide, maxSide), Mode = ResizeMode.Max, Sampler = KnownResamplers.Lanczos3
        }));
    }

    public static Image<Rgba32> Render(Image<Rgba32> prepared, ArtUpscaleService engine, double strength, CancellationToken cancellationToken = default)
        => Render(prepared, engine.UpscaleRgbToTarget, strength, cancellationToken);

    // Injectable inference allows deterministic alpha, canvas and tile regression tests without model downloads.
    public static Image<Rgba32> Render(Image<Rgba32> prepared, Func<Image<Rgba32>,int,int,Image<Rgba32>> infer, double strength, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(prepared);
        ArgumentNullException.ThrowIfNull(infer);
        if (prepared.Frames.Count != 1 || (long)prepared.Width * prepared.Height > ImageReinterpretation.MaxPixels ||
            !double.IsFinite(strength) || strength < 0 || strength > 1)
            throw new ArgumentException("Invalid restoration parameters.");
        cancellationToken.ThrowIfCancellationRequested();
        var output = prepared.Clone();
        if (strength == 0) return output;
        const int tile = 256, halo = 16;
        try
        {
            for (int top = 0; top < prepared.Height; top += tile)
            for (int left = 0; left < prepared.Width; left += tile)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int right = Math.Min(left + tile, prepared.Width), bottom = Math.Min(top + tile, prepared.Height);
                int x0 = Math.Max(0, left - halo), y0 = Math.Max(0, top - halo);
                int w = Math.Min(prepared.Width, right + halo) - x0, h = Math.Min(prepared.Height, bottom + halo) - y0;
                bool visible = false;
                for (int y = top; y < bottom && !visible; y++)
                for (int x = left; x < right; x++)
                    if (prepared[x,y].A == 255) { visible = true; break; }
                if (!visible) continue;
                using var input = prepared.Clone(c => c.Crop(new Rectangle(x0,y0,w,h)));
                // Do not expose hidden RGB of transparent pixels to inference.
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    var p = input[x,y];
                    input[x,y] = p.A == 255 ? p : new Rgba32(0,0,0,255);
                }
                using var candidate = infer(input,w,h);
                cancellationToken.ThrowIfCancellationRequested();
                if (candidate.Width != w || candidate.Height != h || candidate.Frames.Count != 1)
                    throw new InvalidDataException("Unexpected neural output dimensions.");
                for (int y = top; y < bottom; y++)
                for (int x = left; x < right; x++)
                {
                    var p = prepared[x,y];
                    if (p.A != 255) continue;
                    // Keep a conservative guard around transparent artwork edges.
                    bool opaque = true;
                    for (int dy = -2; dy <= 2 && opaque; dy++)
                    for (int dx = -2; dx <= 2; dx++)
                        if (prepared[Math.Clamp(x+dx,0,prepared.Width-1),Math.Clamp(y+dy,0,prepared.Height-1)].A != 255)
                        { opaque = false; break; }
                    if (!opaque) continue;
                    var q = candidate[x-x0,y-y0];
                    byte Blend(byte a, byte b) => (byte)Math.Clamp((int)Math.Round(a+(b-a)*strength),0,255);
                    output[x,y] = new Rgba32(Blend(p.R,q.R),Blend(p.G,q.G),Blend(p.B,q.B),p.A);
                }
            }
            return output;
        }
        catch { output.Dispose(); throw; }
    }
}
