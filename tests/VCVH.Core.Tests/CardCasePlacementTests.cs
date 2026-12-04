using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using VCVH.Core.Imaging;

namespace VCVH.Core.Tests;

public class CardCasePlacementTests
{
    [Fact]
    public void PlaceMovesFullArtworkWithinNativeCanvas()
    {
        using var source=new Image<Rgba32>(8,8,new Rgba32(210,80,40,255));
        var rect=AccessoryFraming.PlacementRectangle(8,8,16,16,0.5,1,1);
        Assert.Equal(new Rectangle(8,8,8,8),rect);
        using var result=AccessoryFraming.Render(source,16,16,AccessoryFit.Place,0.5,1,1);
        Assert.Equal(16,result.Width);Assert.Equal(16,result.Height);
        Assert.Equal((byte)0,result[0,0].A);
        Assert.Equal(source[0,0],result[8,8]);
        Assert.Equal(source[7,7],result[15,15]);
        Assert.Equal(8,source.Width);
    }
    [Fact]
    public void PlacementCanZoomBeyondCanvasWithoutChangingOutputSize()
    {
        using var source=new Image<Rgba32>(8,8,new Rgba32(120,60,20,127));
        using var result=AccessoryFraming.Render(source,8,8,AccessoryFit.Place,1.5,-1,1);
        Assert.Equal(8,result.Width);Assert.Equal(8,result.Height);
        Assert.Equal((byte)127,result[4,4].A);
    }
}
