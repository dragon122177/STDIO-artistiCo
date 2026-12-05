using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace VCVH.Core.Imaging;

public enum RestorationProfile { Fast, Denoise, HighFidelity, LocalAi }

/// <summary>Shared entry point for visual enhancement on already framed canvases.
/// The editor fast path intentionally preserves the established detail algorithm.
/// More expensive restoration is opt-in in Tools, not an automatic chain.</summary>
public static class UnifiedImageRestoration
{
    public static void ApplyFast(Image<Rgba32> canvas)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        if (canvas.Frames.Count != 1 || (long)canvas.Width * canvas.Height > ImageReinterpretation.MaxPixels)
            throw new InvalidDataException("Unsupported restoration canvas.");
        SleeveDetailFilter.Apply(canvas);
    }

    public static Image<Rgba32> Render(Image<Rgba32> canvas, RestorationProfile profile,
        ArtUpscaleService? neural = null, double strength = .5, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Image<Rgba32> result = profile switch
        {
            RestorationProfile.Fast => ImageRestoration.Render(canvas, ImageRestorationMode.Detail),
            RestorationProfile.Denoise => ImageRestoration.Render(canvas, ImageRestorationMode.Denoise, cancellationToken),
            RestorationProfile.HighFidelity => ImageRestoration.Render(canvas, ImageRestorationMode.HighFidelity, cancellationToken),
            RestorationProfile.LocalAi => NeuralImageRestoration.Render(canvas,
                neural ?? throw new ArgumentNullException(nameof(neural)), strength, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(profile))
        };
        if (cancellationToken.IsCancellationRequested)
        {
            result.Dispose();
            cancellationToken.ThrowIfCancellationRequested();
        }
        return result;
    }
}
