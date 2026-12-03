using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Advanced;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace VCVH.Core.Imaging;

public enum FrameTextureFit { Stretch, Cover, Contain, Tile }
public enum SubjectFit { ArtWindowCover, CanvasFit, CanvasStretch }

public enum FrameColorMode { Multiply, LuminanceTint }

public enum FrameBlendMode { Normal, Multiply, Overlay, Screen, SoftLight }

public sealed record FrameAppearanceSettings
{
    public FrameColorMode ColorMode { get; init; } = FrameColorMode.Multiply;
    public bool FilterEnabled { get; init; }
    public int Red { get; init; } = 100;
    public int Green { get; init; } = 100;
    public int Blue { get; init; } = 100;
    public int Mix { get; init; } = 100;
    public bool TextureEnabled { get; init; }
    public int TextureOpacity { get; init; } = 50;
    public int TextureScale { get; init; } = 100;
    public FrameBlendMode Blend { get; init; } = FrameBlendMode.Normal;
    public FrameTextureFit TextureFit { get; init; } = FrameTextureFit.Stretch;
    public bool TrimTexturePadding { get; init; } = true;
    public FrameAppearanceSettings Normalize() => this with
    {
        ColorMode = Enum.IsDefined(ColorMode) ? ColorMode : FrameColorMode.Multiply,
        Red = Math.Clamp(Red, 0, 200), Green = Math.Clamp(Green, 0, 200),
        Blue = Math.Clamp(Blue, 0, 200), Mix = Math.Clamp(Mix, 0, 100),
        TextureOpacity = Math.Clamp(TextureOpacity, 0, 100), TextureScale = Math.Clamp(TextureScale, 25, 200),
        Blend = Enum.IsDefined(Blend) ? Blend : FrameBlendMode.Normal,
        TextureFit = Enum.IsDefined(TextureFit) ? TextureFit : FrameTextureFit.Stretch
    };
}

public static class FrameAppearance
{
    // Mutates a private working copy of the frame, never the source file or finished canvas.
    // Exclude the actual composer art/lore rectangles even if a template has opaque pixels there.
    public static void Apply(Image<Rgba32> frame, Rectangle art, Rectangle lore,
        FrameAppearanceSettings? settings, Image<Rgba32>? texture = null)
    {
        if (settings is null) return;
        var s = settings.Normalize();
        bool filter = s.FilterEnabled && s.Mix > 0 && (s.Red != 100 || s.Green != 100 || s.Blue != 100);
        bool overlay = s.TextureEnabled && s.TextureOpacity > 0 && texture is not null;
        if (!filter && !overlay) return;
        using var cropped = overlay && s.TrimTexturePadding ? TrimPadding(texture!) : null;
        var input = cropped ?? texture;
        using var tiled = overlay ? ResizeTexture(input!, frame.Width, frame.Height, s) : null;
        int offsetX = tiled is null ? 0 : (frame.Width - tiled.Width) / 2;
        int offsetY = tiled is null ? 0 : (frame.Height - tiled.Height) / 2;
        for (int y = 0; y < frame.Height; y++)
        {
            var row = frame.DangerousGetPixelRowMemory(y).Span;
            for (int x = 0; x < frame.Width; x++)
            {
                var p = row[x];
                if (p.A == 0 || art.Contains(x,y) || lore.Contains(x,y)) continue;
                float mask = p.A / 255f;
                if (filter)
                {
                    float t = mask * s.Mix / 100f;
                    if (s.ColorMode == FrameColorMode.LuminanceTint)
                    {
                        // Derive each target from shared brightness, not the original channel.
                        // Retain shadow/highlight structure while allowing a previously absent hue.
                        float light = 0.2126f*p.R + 0.7152f*p.G + 0.0722f*p.B;
                        float peak = Math.Max(s.Red, Math.Max(s.Green,s.Blue));
                        float gain = Math.Max(100f,peak);
                        p.R = Mix(p.R, Math.Min(255f, light*s.Red/gain*1.25f), t);
                        p.G = Mix(p.G, Math.Min(255f, light*s.Green/gain*1.25f), t);
                        p.B = Mix(p.B, Math.Min(255f, light*s.Blue/gain*1.25f), t);
                    }
                    else
                    {
                        p.R = Mix(p.R, Math.Min(255, p.R * s.Red / 100f), t);
                        p.G = Mix(p.G, Math.Min(255, p.G * s.Green / 100f), t);
                        p.B = Mix(p.B, Math.Min(255, p.B * s.Blue / 100f), t);
                    }
                }
                if (tiled is not null)
                {
                    int sx = x - offsetX, sy = y - offsetY;
                    if (s.TextureFit == FrameTextureFit.Tile)
                    {
                        sx = x % tiled.Width; sy = y % tiled.Height;
                    }
                    if ((uint)sx >= (uint)tiled.Width || (uint)sy >= (uint)tiled.Height)
                    { row[x] = p; continue; }
                    var q = tiled[sx, sy];
                    float t = mask * (q.A / 255f) * s.TextureOpacity / 100f;
                    p.R = Mix(p.R, Blend(p.R,q.R,s.Blend), t);
                    p.G = Mix(p.G, Blend(p.G,q.G,s.Blend), t);
                    p.B = Mix(p.B, Blend(p.B,q.B,s.Blend), t);
                }
                // Preserve the exact original alpha, including semi-transparent edges.
                row[x] = p;
            }
        }
    }
    private static Image<Rgba32>? TrimPadding(Image<Rgba32> image)
    {
        int left=image.Width, right=-1, top=image.Height, bottom=-1;
        for(int y=0;y<image.Height;y++)
        {
            var row=image.DangerousGetPixelRowMemory(y).Span;
            for(int x=0;x<row.Length;x++)
                if(row[x].A>0) { left=Math.Min(left,x); right=Math.Max(right,x); top=Math.Min(top,y); bottom=Math.Max(bottom,y); }
        }
        if(right<left || bottom<top || (left==0 && top==0 && right==image.Width-1 && bottom==image.Height-1))
            return null;
        return image.Clone(ctx=>ctx.Crop(new Rectangle(left,top,right-left+1,bottom-top+1)));
    }

    private static Image<Rgba32> ResizeTexture(Image<Rgba32> texture, int w, int h, FrameAppearanceSettings s)
    {
        var zoom=s.TextureScale/100f;
        int tw,th;
        if(s.TextureFit==FrameTextureFit.Stretch)
        { tw=w; th=h; } // exact full coverage; scale applies to the other modes
        else if(s.TextureFit==FrameTextureFit.Tile)
        { tw=Math.Max(1,(int)MathF.Round(w*zoom)); th=Math.Max(1,(int)MathF.Round(h*zoom)); }
        else
        {
            float sx=w/(float)texture.Width, sy=h/(float)texture.Height;
            float ratio=s.TextureFit==FrameTextureFit.Cover?Math.Max(sx,sy)*Math.Max(1f,zoom):Math.Min(sx,sy)*zoom;
            tw=Math.Clamp((int)MathF.Round(texture.Width*ratio),1,4096);
            th=Math.Clamp((int)MathF.Round(texture.Height*ratio),1,4096);
            if(s.TextureFit==FrameTextureFit.Cover) { tw=Math.Max(w,tw); th=Math.Max(h,th); }
        }
        return texture.Clone(ctx=>ctx.Resize(new ResizeOptions
        { Size=new Size(tw,th), Mode=ResizeMode.Stretch, Sampler=KnownResamplers.Lanczos3 }));
    }

    private static byte Mix(byte original, float other, float t) =>
        (byte)Math.Clamp((int)MathF.Round(original + (other-original)*t), 0, 255);

    private static float Blend(byte a, byte b, FrameBlendMode mode)
    {
        float x = a/255f, y = b/255f;
        return 255f * (mode switch
        {
            FrameBlendMode.Multiply => x*y,
            FrameBlendMode.Screen => 1-(1-x)*(1-y),
            FrameBlendMode.Overlay => x <= 0.5f ? 2*x*y : 1-2*(1-x)*(1-y),
            FrameBlendMode.SoftLight => y <= 0.5f ? x-(1-2*y)*x*(1-x)
                : x+(2*y-1)*(MathF.Sqrt(x)-x),
            _ => y
        });
    }
}
