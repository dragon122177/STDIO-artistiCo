using VCVH.Core.Imaging;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace VCVH.Core.Tests;

public class FrameAppearanceTests
{
    [Fact]
    public void MaskPreservesAlphaAndExcludesArtAndLore()
    {
        using var frame = new Image<Rgba32>(5,1,new Rgba32(100,100,100,255));
        frame[0,0]=new Rgba32(9,8,7,0);
        frame[1,0]=new Rgba32(100,100,100,128);
        using var texture = new Image<Rgba32>(1,1,new Rgba32(240,0,0,255));
        FrameAppearance.Apply(frame,new Rectangle(2,0,1,1),new Rectangle(3,0,1,1),
            new FrameAppearanceSettings { FilterEnabled=true, Red=200,Green=50,Blue=50,
                TextureEnabled=true,TextureOpacity=100 },texture);
        Assert.Equal(new Rgba32(9,8,7,0),frame[0,0]);
        Assert.Equal((byte)128,frame[1,0].A);
        Assert.InRange(frame[1,0].R,(byte)100,(byte)239);
        Assert.Equal(new Rgba32(100,100,100,255),frame[2,0]);
        Assert.Equal(new Rgba32(100,100,100,255),frame[3,0]);
        Assert.Equal(new Rgba32(240,0,0,255),frame[4,0]);
    }

    [Fact]
    public void TransparentTextureAndZeroMixDoNotChangeFrame()
    {
        using var frame = new Image<Rgba32>(2,2,new Rgba32(42,66,88,120));
        using var texture = new Image<Rgba32>(1,1,new Rgba32(255,0,0,0));
        FrameAppearance.Apply(frame,Rectangle.Empty,Rectangle.Empty,
            new FrameAppearanceSettings { FilterEnabled=true, Red=200,Mix=0, TextureEnabled=true,TextureOpacity=100 },texture);
        Assert.Equal(new Rgba32(42,66,88,120),frame[0,0]);
    }

    [Fact]
    public void CompositionKeepsArtAndLoreExactlyUnchanged()
    {
        using var background = new Image<Rgba32>(100,100,new Rgba32(45,90,135,255));
        using var overlay = new Image<Rgba32>(2,2,new Rgba32(240,20,20,255));
        var options = new CustomCompositionOptions(false,false,default,1f);
        using var original = OverFrameAutoArtComposer.ComposeCustomBackgroundOnly(background:background,custom:options);
        using var styled = OverFrameAutoArtComposer.ComposeCustomBackgroundOnly(background:background,custom:options with
        {
            FrameAppearance = new FrameAppearanceSettings { TextureEnabled=true,TextureOpacity=100 },
            FrameTexture = overlay
        });
        var art = OverFrameAutoArtComposer.ArtWindow;
        var lore = OverFrameAutoArtComposer.EffectLoreCream;
        int changes = 0;
        for(int y=0;y<original.Height;y++)
        for(int x=0;x<original.Width;x++)
        {
            var a=original[x,y]; var b=styled[x,y];
            Assert.Equal(a.A,b.A);
            if(art.Contains(x,y)||lore.Contains(x,y)||a.A==0) Assert.Equal(a,b);
            else if(!a.Equals(b)) changes++;
        }
        Assert.True(changes>0);
    }
}
