using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using VCVH.Core.Imaging;
namespace VCVH.Core.Tests;

public class NeuralImageRestorationTests
{
    [Fact]
    public void Prepare_DownsizesWithoutChangingAspectOrOriginal()
    {
        using var original = new Image<Rgba32>(800,400);
        using var prepared = NeuralImageRestoration.Prepare(original,256);
        Assert.Equal(new Size(256,128),prepared.Size);
        Assert.Equal(new Size(800,400),original.Size);
    }
    [Fact]
    public void Render_PreservesAlphaAndProtectedEdgesAcrossTiles()
    {
        using var original=new Image<Rgba32>(300,30,new Rgba32(40,50,60,255));
        original[2,2]=new Rgba32(9,8,7,0);
        original[3,3]=new Rgba32(10,20,30,128);
        int calls=0;
        using var result=NeuralImageRestoration.Render(original,(input,w,h)=>{
            calls++;
            Assert.True(w<=288 && h<=288);
            return new Image<Rgba32>(w,h,new Rgba32(80,90,100,255));
        },.5);
        Assert.Equal(2,calls);
        Assert.Equal(original.Size,result.Size);
        Assert.Equal(original[2,2],result[2,2]);
        Assert.Equal(original[3,3],result[3,3]);
        Assert.Equal(original[4,4],result[4,4]);
        Assert.Equal(new Rgba32(60,70,80,255),result[255,15]);
        Assert.Equal(result[255,15],result[256,15]);
        for(int y=0;y<original.Height;y++)
        for(int x=0;x<original.Width;x++)
            Assert.Equal(original[x,y].A,result[x,y].A);
    }
    [Fact]
    public void Render_ZeroStrengthDoesNotInvokeInference()
    {
        using var image=new Image<Rgba32>(20,20,new Rgba32(1,2,3,128));
        using var result=NeuralImageRestoration.Render(image,(_,_,_)=>throw new Exception(),0);
        Assert.Equal(image[0,0],result[0,0]);
    }
}
