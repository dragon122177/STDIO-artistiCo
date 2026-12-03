using VCVH.Core.Imaging;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace VCVH.Core.Tests;

public class LayerFitTests
{
    [Fact]
    public void StretchTextureRemovesTransparentExteriorPaddingAndCoversAllEdges()
    {
        using var frame = new Image<Rgba32>(8,12,new Rgba32(0,0,100,255));
        using var texture = new Image<Rgba32>(4,8);
        for(int y=2;y<6;y++) for(int x=0;x<4;x++) texture[x,y]=new Rgba32(210,10,20,255);
        FrameAppearance.Apply(frame,Rectangle.Empty,Rectangle.Empty,
            new FrameAppearanceSettings { TextureEnabled=true, TextureOpacity=100,
                TextureFit=FrameTextureFit.Stretch,TrimTexturePadding=true },texture);
        Assert.Equal(new Rgba32(210,10,20,255),frame[0,0]);
        Assert.Equal(new Rgba32(210,10,20,255),frame[7,11]);
    }

    [Fact]
    public void SubjectStretchFillsCanvasAndDragUsesSamePlacement()
    {
        using var source = new Image<Rgba32>(100,150,new Rgba32(123,45,67,255));
        using var mask = new Image<L8>(100,150,new L8(255));
        var options = new CustomCompositionOptions(false,false,default,1f,SubjectFit:SubjectFit.CanvasStretch);
        using var composed = OverFrameAutoArtComposer.Compose(source,mask,
            composeMode:OverFrameComposeMode.CustomArtOnly,custom:options);
        using var drag = OverFrameAutoArtComposer.RenderSubjectDragLayer(source,mask,
            composeMode:OverFrameComposeMode.CustomArtOnly,custom:options);
        Assert.Equal(new Rgba32(123,45,67,OverFrameAutoArtComposer.FoilMaskAlpha),composed[350,20]);
        Assert.Equal(composed[350,20],drag[350,20]);
        Assert.Equal(composed[350,400],drag[350,400]);
    }
}
