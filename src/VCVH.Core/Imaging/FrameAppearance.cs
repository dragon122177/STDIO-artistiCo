using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Advanced;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace VCVH.Core.Imaging;

public enum FrameBlendMode { Normal, Multiply, Overlay, Screen, SoftLight }

public sealed record FrameAppearanceSettings
{
    public bool FilterEnabled { get; init; }
    public int Red { get; init; } = 100;
    public int Green { get; init; } = 100;
    public int Blue { get; init; } = 100;
    public int Mix { get; init; } = 100;
    public bool TextureEnabled { get; init; }
    public int TextureOpacity { get; init; } = 50;
    public int TextureScale { get; init; } = 100;
    public FrameBlendMode Blend { get; init; } = FrameBlendMode.Normal;
    public FrameAppearanceSettings Normalize() => this with
    {
        Red = Math.Clamp(Red, 0, 200), Green = Math.Clamp(Green, 0, 200),
        Blue = Math.Clamp(Blue, 0, 200), Mix = Math.Clamp(Mix, 0, 100),
        TextureOpacity = Math.Clamp(TextureOpacity, 0, 100), TextureScale = Math.Clamp(TextureScale, 25, 200),
        Blend = Enum.IsDefined(Blend) ? Blend : FrameBlendMode.Normal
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
        using var tiled = overlay ? texture!.Clone(ctx => ctx.Resize(new ResizeOptions
        {
            Size = new Size(Math.Max(1, frame.Width * s.TextureScale / 100),
                            Math.Max(1, frame.Height * s.TextureScale / 100)),
            Mode = ResizeMode.Stretch, Sampler = KnownResamplers.Lanczos3
        })) : null;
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
                    p.R = Mix(p.R, Math.Min(255, p.R * s.Red / 100f), t);
                    p.G = Mix(p.G, Math.Min(255, p.G * s.Green / 100f), t);
                    p.B = Mix(p.B, Math.Min(255, p.B * s.Blue / 100f), t);
                }
                if (tiled is not null)
                {
                    var q = tiled[x % tiled.Width, y % tiled.Height];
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
