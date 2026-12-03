using VCVH.Core.Imaging;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace VCVH.Core.Tests;

public class InstalledArtworkRecoveryTests
{
    [Fact]
    public void RecoversOnlyArtworkWindowAndNormalizesFoilAlpha()
    {
        using var canvas = new Image<Rgba32>(704,1024,new Rgba32(250,0,0,255));
        var rect = OverFrameAutoArtComposer.ArtWindow;
        canvas[rect.X,rect.Y] = new Rgba32(10,20,30,4);
        var result = InstalledArtworkRecovery.Recover(canvas,CardFrameStyle.Effect);
        using var source = result.Source;
        using var mask = result.Mask;
        Assert.Equal(rect.Width,source.Width);
        Assert.Equal(rect.Height,source.Height);
        Assert.Equal(new Rgba32(10,20,30,255),source[0,0]);
        Assert.Equal((byte)255,mask[0,0].PackedValue);
        Assert.Equal((byte)4,canvas[rect.X,rect.Y].A);
    }
}
