using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace VCVH.Core.Imaging;

/// <summary>Explicit geometry preparation for standalone Tools. Restoration follows on this canvas.</summary>
public static class RestorationCanvas
{
    public const int MaxCustomSide=8192;
    public static Size Resolve(Size source,int width,int height,bool keepAspect)
    {
        if(source.Width<=0||source.Height<=0||width<=0||height<=0||width>MaxCustomSide||height>MaxCustomSide)
            throw new ArgumentOutOfRangeException(nameof(width),"Custom dimensions must be between 1 and 8192 pixels.");
        if(keepAspect)
        {
            double scale=Math.Min(width/(double)source.Width,height/(double)source.Height);
            width=Math.Clamp((int)Math.Round(source.Width*scale),1,width);
            height=Math.Clamp((int)Math.Round(source.Height*scale),1,height);
        }
        if((long)width*height>ImageReinterpretation.MaxPixels)
            throw new ArgumentException("Prepared image exceeds the 32 megapixel limit.");
        return new Size(width,height);
    }
    public static Image<Rgba32> Prepare(Image<Rgba32> source,int width,int height,bool keepAspect)
    {
        ArgumentNullException.ThrowIfNull(source);
        if(source.Frames.Count!=1||(long)source.Width*source.Height>ImageReinterpretation.MaxPixels)
            throw new InvalidDataException("Unsupported source canvas.");
        var size=Resolve(source.Size,width,height,keepAspect);
        return size==source.Size ? source.Clone() : source.Clone(c=>c.Resize(new ResizeOptions
        {
            Size=size,Mode=ResizeMode.Stretch,Sampler=KnownResamplers.Lanczos3
        }));
    }
}
