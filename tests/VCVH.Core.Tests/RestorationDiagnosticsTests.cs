using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using VCVH.Core.Imaging;
namespace VCVH.Core.Tests;

public class RestorationDiagnosticsTests
{
    [Fact]
    public void MeasuresVisibleRgbAndProtectsTransparentPixels()
    {
        using var a=new Image<Rgba32>(3,1,new Rgba32(40,60,80,255));
        a[1,0]=new Rgba32(40,60,80,128);a[2,0]=new Rgba32(4,5,6,0);
        using var b=a.Clone();
        b[0,0]=new Rgba32(46,60,80,255);
        var r=RestorationDiagnostics.Measure(a,b);
        Assert.Equal(2L,r.VisiblePixels);Assert.Equal(1L,r.ChangedVisiblePixels);
        Assert.Equal(50d,r.ChangedPercent);Assert.Equal(1d,r.MeanVisibleRgbDifference);Assert.Equal(6,r.MaxVisibleRgbDifference);
        RestorationDiagnostics.VerifyProtection(r);
        b[2,0]=new Rgba32(1,2,3,0);
        Assert.Throws<InvalidDataException>(()=>RestorationDiagnostics.VerifyProtection(RestorationDiagnostics.Measure(a,b)));
        b[1,0]=new Rgba32(40,60,80,129);
        Assert.Equal(1L,RestorationDiagnostics.Measure(a,b).AlphaDifferences);
    }
    [Fact]
    public void CleanFlatArtIsAValidNoChange()
    {
        using var a=new Image<Rgba32>(32,32,new Rgba32(50,90,120,255));
        using var b=UnifiedImageRestoration.Render(a,RestorationProfile.Denoise);
        var r=RestorationDiagnostics.Measure(a,b);
        Assert.Equal(0L,r.ChangedVisiblePixels);RestorationDiagnostics.VerifyProtection(r);
    }
    [Fact]
    public void OrdinaryNoiseRestorationImprovesReference()
    {
        using var clean=new Image<Rgba32>(64,64,new Rgba32(60,110,150,255));
        using var noisy=clean.Clone();
        var rng=new Random(17);
        for(int y=0;y<64;y++)
        for(int x=0;x<64;x++)
        {
            int n=rng.Next(-8,9);noisy[x,y]=new Rgba32((byte)(60+n),(byte)(110+n),(byte)(150+n),255);
        }
        using var output=UnifiedImageRestoration.Render(noisy,RestorationProfile.Denoise);
        var report=RestorationDiagnostics.Measure(noisy,output);
        RestorationDiagnostics.VerifyProtection(report);
        Assert.True(report.ChangedVisiblePixels>0);
        Assert.True(ImageRestoration.Compare(clean,output).Psnr>ImageRestoration.Compare(clean,noisy).Psnr);
    }
}
