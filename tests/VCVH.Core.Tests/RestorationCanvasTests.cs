using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using VCVH.Core.Imaging;
namespace VCVH.Core.Tests;
public class RestorationCanvasTests
{
    [Theory]
    [InlineData(800,400,256,256,true,256,128)]
    [InlineData(800,400,256,256,false,256,256)]
    [InlineData(400,800,300,200,true,100,200)]
    [InlineData(8,4,16,16,true,16,8)]
    public void ResolvesExplicitCanvas(int sw,int sh,int w,int h,bool keep,int ew,int eh)
    {
        Assert.Equal(new Size(ew,eh),RestorationCanvas.Resolve(new Size(sw,sh),w,h,keep));
    }
    [Fact]
    public void RejectsOversizedAndInvalidCanvas()
    {
        Assert.ThrowsAny<ArgumentException>(()=>RestorationCanvas.Resolve(new Size(100,100),8192,8192,false));
        Assert.ThrowsAny<ArgumentException>(()=>RestorationCanvas.Resolve(new Size(100,100),0,128,true));
    }
    [Fact]
    public void RestorationProtectsAlphaOfResizedCanvas()
    {
        using var original=new Image<Rgba32>(48,24,new Rgba32(50,90,120,255));
        for(int y=0;y<24;y++)for(int x=0;x<12;x++)original[x,y]=new Rgba32(0,0,0,(byte)(x*20));
        using var prepared=RestorationCanvas.Prepare(original,24,24,true);
        Assert.Equal(new Size(24,12),prepared.Size);
        Assert.Equal(new Size(48,24),original.Size);
        using var restored=UnifiedImageRestoration.Render(prepared,RestorationProfile.Denoise);
        RestorationDiagnostics.VerifyProtection(RestorationDiagnostics.Measure(prepared,restored));
        Assert.Equal(prepared.Size,restored.Size);
    }
}
