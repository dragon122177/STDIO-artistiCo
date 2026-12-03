using VCVH.Core.Imaging;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace VCVH.Core.Tests;

public class CustomCompositionOptionsTests
{
    [Fact]
    public void LoreColorFillsRegionWithoutChangingOuterPixels()
    {
        using var standard = OverFrameAutoArtComposer.ComposeCustomBackgroundOnly();
        using var custom = OverFrameAutoArtComposer.ComposeCustomBackgroundOnly(custom:
            new CustomCompositionOptions(false, true, new Rgba32(18, 71, 129, 255), 1f));
        var rect = OverFrameAutoArtComposer.EffectLoreCream;
        Assert.Equal(new Rgba32(18,71,129,255), custom[rect.X+rect.Width/2, rect.Y+rect.Height/2]);
        Assert.Equal(standard[0,0],custom[0,0]);
        Assert.Equal(704,custom.Width);
        Assert.Equal(1024,custom.Height);
    }

    [Fact]
    public void LorePngOverridesColor()
    {
        using var png = new Image<Rgba32>(2, 2, new Rgba32(10,20,30,255));
        using var custom = OverFrameAutoArtComposer.ComposeCustomBackgroundOnly(custom:
            new CustomCompositionOptions(false,true,new Rgba32(255,0,0,255),1f,png));
        var rect = OverFrameAutoArtComposer.EffectLoreCream;
        Assert.Equal(new Rgba32(10,20,30,255), custom[rect.X+rect.Width/2,rect.Y+rect.Height/2]);
    }
}
