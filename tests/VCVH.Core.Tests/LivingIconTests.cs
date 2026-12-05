using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using VCVH.Core.Imaging;
using VCVH.Core.Services;

namespace VCVH.Core.Tests;
public class LivingIconTests
{
    [Fact] public void VisibleBoundsAndNormalizeKeepAlpha()
    {
        using var image=new Image<Rgba32>(100,200);
        image[20,40]=new Rgba32(255,0,0,1);image[59,119]=new Rgba32(0,255,0,255);
        Assert.Equal(new Rectangle(20,40,40,80),ThemeIconPreparation.VisibleBounds(image));
        ThemeIconPreparation.Normalize(image,512,512,true);
        Assert.Equal(40,image.Width);Assert.Equal(80,image.Height);Assert.Equal(1,image[0,0].A);Assert.Equal(255,image[39,79].A);
    }
    [Fact] public void SequenceAndZoomRoundTrip()
    {
        var t=PersonalTheme.StagePop();var b=t.Buttons["CardArtTab"];b.IdleFrames=[new string('a',64)+".png",new string('b',64)+".png"];b.HoverFrames=new(b.IdleFrames);b.IconZoom=130;b.HoverLoop=true;
        t.Validate();var copy=t.Clone();Assert.Equal(b.IdleFrames,copy.Buttons["CardArtTab"].IdleFrames);Assert.Equal(130,copy.Buttons["CardArtTab"].IconZoom);Assert.True(copy.Buttons["CardArtTab"].HoverLoop);
        b.HoverFrames=["../bad.png","../bad.png"];Assert.Throws<InvalidDataException>(t.Validate);
        b.HoverFrames=new();b.IdleFps=50;Assert.Throws<InvalidDataException>(t.Validate);
    }
}
