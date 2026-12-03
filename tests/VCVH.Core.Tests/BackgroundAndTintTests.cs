using VCVH.Core.Imaging;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace VCVH.Core.Tests;

public class BackgroundAndTintTests
{
    [Fact]
    public void BackgroundCoversOpeningEvenAtOldLowScaleAndWithTransparentPixels()
    {
        using var source = new Image<Rgba32>(101,73,new Rgba32(10,20,30,0));
        using var canvas = OverFrameAutoArtComposer.ComposeCustomBackgroundOnly(
            background:source,backgroundScale:0.5f,backgroundOffsetX:9999,backgroundOffsetY:-9999);
        var art = OverFrameAutoArtComposer.ArtWindow;
        for(int y=art.Top;y<art.Bottom;y++)
        for(int x=art.Left;x<art.Right;x++)
            Assert.Equal(new Rgba32(255,255,255,OverFrameAutoArtComposer.FoilMaskAlpha),canvas[x,y]);
    }
    [Fact]
    public void TintCanIntroduceRedIntoGreenFrameAndPreserveAlpha()
    {
        using var frame = new Image<Rgba32>(1,1,new Rgba32(0,160,0,255));
        FrameAppearance.Apply(frame,Rectangle.Empty,Rectangle.Empty,
            new FrameAppearanceSettings { FilterEnabled=true,ColorMode=FrameColorMode.LuminanceTint,
                Red=200,Green=15,Blue=15 });
        Assert.True(frame[0,0].R>100);
        Assert.True(frame[0,0].G<30);
        Assert.Equal((byte)255,frame[0,0].A);
    }
}
