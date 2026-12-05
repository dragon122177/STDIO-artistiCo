using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using VCVH.Core.Imaging;
namespace VCVH.Core.Tests;
public class ImageRestorationTests
{
    [Theory]
    [InlineData(ImageRestorationMode.Denoise)]
    [InlineData(ImageRestorationMode.HighFidelity)]
    public void ControlledNoiseImprovesReferenceMetrics(ImageRestorationMode mode)
    {
        using var clean=new Image<Rgba32>(64,64);
        for(int y=0;y<64;y++)for(int x=0;x<64;x++)clean[x,y]=x<32?new Rgba32(65,95,125,255):new Rgba32(180,150,110,255);
        using var noisy=clean.Clone();var rng=new Random(29);
        for(int y=0;y<64;y++)for(int x=0;x<64;x++){var p=noisy[x,y];int n=rng.Next(-9,10);noisy[x,y]=new Rgba32((byte)(p.R+n),(byte)(p.G+n),(byte)(p.B+n),255);}
        using var result=ImageRestoration.Render(noisy,mode);var a=ImageRestoration.Compare(clean,noisy);var b=ImageRestoration.Compare(clean,result);
        Assert.True(b.Psnr>a.Psnr);Assert.True(b.Ssim>a.Ssim);Assert.Equal(0L,b.AlphaDifferences);Assert.Equal(clean.Size,result.Size);
        for(int y=0;y<64;y++){Assert.True(result[31,y].R<90);Assert.True(result[32,y].R>155);}
    }
    [Theory]
    [InlineData(ImageRestorationMode.Denoise)]
    [InlineData(ImageRestorationMode.HighFidelity)]
    public void TransparentAndFlatArtRemainExact(ImageRestorationMode mode)
    {
        using var input=new Image<Rgba32>(16,16,new Rgba32(60,90,110,255));
        input[7,7]=new Rgba32(12,34,56,0);input[8,8]=new Rgba32(120,130,140,128);
        using var output=ImageRestoration.Render(input,mode);
        for(int y=0;y<16;y++)for(int x=0;x<16;x++)Assert.Equal(input[x,y],output[x,y]);
        var q=ImageRestoration.Compare(input,output);Assert.Equal(0L,q.AlphaDifferences);Assert.True(double.IsPositiveInfinity(q.Psnr));Assert.Equal(1d,q.Ssim,8);
    }
}
