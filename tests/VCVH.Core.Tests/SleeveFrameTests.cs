using VCVH.Core.Imaging;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Formats.Png;

namespace VCVH.Core.Tests;

public class SleeveFrameTests
{
    [Fact]
    public void OverlayStretchesEntireFrameAndLeavesTransparentCenter()
    {
        using var art=new Image<Rgba32>(8,16,new Rgba32(20,40,60,255));
        using var frame=new Image<Rgba32>(4,4);
        for(int y=0;y<4;y++)for(int x=0;x<4;x++)
            if(x==0||x==3||y==0||y==3)frame[x,y]=new Rgba32(200,100,50,255);
        AccessoryFraming.ApplySleeveFrame(art,frame);
        Assert.Equal(new Size(8,16),art.Size);
        // Lanczos resampling mixes nearby transparent pixels at the frame edges.
        // Check strong corner coverage rather than insisting on an exact source RGB.
        foreach(var corner in new[]{art[0,0],art[7,15]})
        {
            Assert.InRange(corner.R,(byte)180,(byte)220);
            Assert.InRange(corner.G,(byte)85,(byte)115);
            Assert.Equal((byte)255,corner.A);
        }
        Assert.True(art[4,8].R<80);
    }
    [Fact]
    public void TransparentFrameAndZeroOpacityPreserveArtwork()
    {
        using var art=new Image<Rgba32>(2,3,new Rgba32(40,50,60,200));
        using var frame=new Image<Rgba32>(2,3);
        AccessoryFraming.ApplySleeveFrame(art,frame);
        Assert.Equal(new Rgba32(40,50,60,200),art[0,0]);
        frame[0,0]=new Rgba32(255,0,0,255);
        AccessoryFraming.ApplySleeveFrame(art,frame,0);
        Assert.Equal(new Rgba32(40,50,60,200),art[0,0]);
    }
    [Fact]
    public void LibraryImportsWithoutOverwriting()
    {
        string root=Path.Combine(Path.GetTempPath(),"vcvh-frame-test-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string source=Path.Combine(root,"gold.png");
            using(var image=new Image<Rgba32>(4,6))image.Save(source,new PngEncoder());
            var library=new SleeveFrameLibrary(Path.Combine(root,"library"));
            string first=library.Import(source),second=library.Import(source);
            Assert.NotEqual(first,second);
            Assert.Equal(2,library.List().Length);
        }
        finally{Directory.Delete(root,true);}
    }
}
