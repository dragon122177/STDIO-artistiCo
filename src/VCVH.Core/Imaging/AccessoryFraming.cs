using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace VCVH.Core.Imaging;

public enum AccessoryFit { Cover, Contain, Stretch }

public static class AccessoryFraming
{
    // Presentation aspect, not the dimensions of the native texture payload.
    public const int SleeveDisplayWidth=512;
    public const int SleeveDisplayHeight=748;

    public static Rectangle CropRectangle(int w,int h,int targetW,int targetH,double zoom=1,double panX=0,double panY=0)
    {
        if(w<=0||h<=0||targetW<=0||targetH<=0)throw new ArgumentOutOfRangeException(nameof(w));
        zoom=double.IsFinite(zoom)?Math.Clamp(zoom,1,4):1;
        panX=double.IsFinite(panX)?Math.Clamp(panX,-1,1):0;
        panY=double.IsFinite(panY)?Math.Clamp(panY,-1,1):0;
        double factor=Math.Min(w/(double)targetW,h/(double)targetH)/zoom;
        int cw=Math.Clamp((int)Math.Round(targetW*factor),1,w);
        int ch=Math.Clamp((int)Math.Round(targetH*factor),1,h);
        int x=(int)Math.Round((w-cw)*(panX+1)/2);
        int y=(int)Math.Round((h-ch)*(panY+1)/2);
        return new(x,y,cw,ch);
    }

    public static Image<Rgba32> Render(Image<Rgba32> source,int w,int h,AccessoryFit mode,double zoom=1,double panX=0,double panY=0)
    {
        if(mode==AccessoryFit.Cover)
        {
            var rect=CropRectangle(source.Width,source.Height,w,h,zoom,panX,panY);
            return source.Clone(ctx=>ctx.Crop(rect).Resize(new ResizeOptions
            { Size=new Size(w,h),Mode=ResizeMode.Stretch,Sampler=KnownResamplers.Lanczos3 }));
        }
        return source.Clone(ctx=>ctx.Resize(new ResizeOptions
        {
            Size=new Size(w,h),Mode=mode==AccessoryFit.Contain?ResizeMode.Pad:ResizeMode.Stretch,
            PadColor=Color.Transparent,Sampler=KnownResamplers.Lanczos3
        }));
    }

    // Frame is a separate, full-canvas RGBA overlay. Its aspect is independent of artwork fit.
    public static void ApplySleeveFrame(Image<Rgba32> artwork,Image<Rgba32> frame,float opacity=1f)
    {
        opacity=float.IsFinite(opacity)?Math.Clamp(opacity,0f,1f):1f;
        if(opacity==0)return;
        using var overlay=Render(frame,artwork.Width,artwork.Height,AccessoryFit.Stretch);
        artwork.Mutate(ctx=>ctx.DrawImage(overlay,new Point(0,0),opacity));
    }

    public static Image<Rgba32> SleevePresentation(Image<Rgba32> native,int width=SleeveDisplayWidth)
        =>native.Clone(ctx=>ctx.Resize(new ResizeOptions
        {
            Size=new Size(width,Math.Max(1,(int)Math.Round(width*(double)SleeveDisplayHeight/SleeveDisplayWidth))),
            Mode=ResizeMode.Stretch,Sampler=KnownResamplers.Lanczos3
        }));
}
