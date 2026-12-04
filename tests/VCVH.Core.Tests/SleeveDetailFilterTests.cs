using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using VCVH.Core.Imaging;

namespace VCVH.Core.Tests;

public class SleeveDetailFilterTests
{
    [Fact]
    public void PreservesDimensionsAlphaAndTransparentBlocksWithBoundedRgb()
    {
        using var image=new Image<Rgba32>(9,9);
        for(int y=0;y<image.Height;y++)
        for(int x=0;x<image.Width;x++)
            image[x,y]=x%4<2?new Rgba32(70,90,110,255):new Rgba32(150,170,190,255);
        image[4,0]=new Rgba32(12,34,56,0);
        image[5,1]=new Rgba32(40,60,80,127);
        using var before=image.Clone();
        SleeveDetailFilter.Apply(image);
        Assert.Equal(before.Size,image.Size);
        Assert.NotEqual(before[0,0],image[0,0]);
        for(int y=0;y<image.Height;y++)
        for(int x=0;x<image.Width;x++)
        {
            var a=before[x,y];var b=image[x,y];
            Assert.Equal(a.A,b.A);
            Assert.InRange(Math.Abs(a.R-b.R),0,2);
            Assert.InRange(Math.Abs(a.G-b.G),0,2);
            Assert.InRange(Math.Abs(a.B-b.B),0,2);
            if((x>=4&&x<8&&y<4)||x==8||y==8)Assert.Equal(a,b);
        }
    }

    [Fact]
    public void FlatColorsRemainExact()
    {
        using var image=new Image<Rgba32>(12,12,new Rgba32(110,80,50,255));
        SleeveDetailFilter.Apply(image);
        for(int y=0;y<12;y++)
        for(int x=0;x<12;x++)
            Assert.Equal(new Rgba32(110,80,50,255),image[x,y]);
    }
}
