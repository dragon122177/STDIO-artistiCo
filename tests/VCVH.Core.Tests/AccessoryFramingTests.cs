using VCVH.Core.Imaging;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace VCVH.Core.Tests;

public class AccessoryFramingTests
{
    [Fact]
    public void SleeveDisplayIsCardRatioWithoutChangingNativeTexture()
    {
        using var native=new Image<Rgba32>(512,1024,new Rgba32(90,50,10,255));
        using var preview=AccessoryFraming.SleevePresentation(native);
        Assert.Equal(new Size(512,748),preview.Size);
        Assert.Equal(new Size(512,1024),native.Size);
    }
    [Fact]
    public void IconCropIsCenteredAndZoomPanStayWithinSource()
    {
        Assert.Equal(new Rectangle(500,0,1000,1000),AccessoryFraming.CropRectangle(2000,1000,512,512));
        Assert.Equal(new Rectangle(1500,500,500,500),AccessoryFraming.CropRectangle(2000,1000,512,512,2,1,1));
    }
    [Fact]
    public void CoverFillsEntireSleeveAndContainPreservesTransparency()
    {
        using var input=new Image<Rgba32>(1024,512,new Rgba32(100,60,10,255));
        using var cover=AccessoryFraming.Render(input,512,748,AccessoryFit.Cover);
        using var contain=AccessoryFraming.Render(input,512,748,AccessoryFit.Contain);
        Assert.Equal(new Size(512,748),cover.Size);
        Assert.Equal((byte)255,cover[0,0].A);
        Assert.Equal((byte)255,cover[511,747].A);
        Assert.Equal((byte)0,contain[0,0].A);
    }
}
