using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.PixelFormats;
using VCVH.Core.Imaging;

namespace VCVH.Core.Tests;

public class ImageReinterpretationTests
{
    [Fact]
    public void OutputIsFullSizeAndLosslessWithoutOverwritingInput()
    {
        string root = Path.Combine(Path.GetTempPath(),"vcvh-reinterpret-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string input = Path.Combine(root,"input.png");
            string output = Path.Combine(root,"output.png");
            using var image = new Image<Rgba32>(9,11);
            for(int y=0;y<image.Height;y++)
            for(int x=0;x<image.Width;x++)
                image[x,y] = x%4<2 ? new Rgba32(40,80,120,255) : new Rgba32(140,180,220,255);
            image[4,0] = new Rgba32(12,34,56,0);
            image[5,1] = new Rgba32(40,60,80,127);
            image.Save(input,new PngEncoder { ColorType = PngColorType.RgbWithAlpha });
            var before = File.ReadAllBytes(input);
            using var source = ImageReinterpretation.Load(input);
            using var disabled = ImageReinterpretation.Render(source,false);
            using var enabled = ImageReinterpretation.Render(source,true);
            Assert.Equal(source.Size,enabled.Size);
            Assert.NotEqual(source[0,0],enabled[0,0]);
            for(int y=0;y<source.Height;y++)
            for(int x=0;x<source.Width;x++)
            {
                Assert.Equal(source[x,y],disabled[x,y]);
                Assert.Equal(source[x,y].A,enabled[x,y].A);
                if(source[x,y].A!=255)Assert.Equal(source[x,y],enabled[x,y]);
            }
            ImageReinterpretation.SaveNewPng(enabled,output);
            using var reopened = SafeImage.Load<Rgba32>(output);
            Assert.Equal(enabled.Size,reopened.Size);
            for(int y=0;y<enabled.Height;y++)
            for(int x=0;x<enabled.Width;x++)Assert.Equal(enabled[x,y],reopened[x,y]);
            Assert.Throws<IOException>(()=>ImageReinterpretation.SaveNewPng(enabled,input));
            Assert.Throws<IOException>(()=>ImageReinterpretation.SaveNewPng(enabled,output));
            Assert.Equal(before,File.ReadAllBytes(input));
        }
        finally { Directory.Delete(root,true); }
    }
    [Fact]
    public void RejectsSixteenBitPngRatherThanReducingPrecision()
    {
        string path=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".png");
        try
        {
            using var image=new Image<Rgba64>(4,4,new Rgba64(12345,23456,34567,45678));
            image.Save(path,new PngEncoder { ColorType=PngColorType.RgbWithAlpha,BitDepth=PngBitDepth.Bit16 });
            Assert.Throws<InvalidDataException>(()=>ImageReinterpretation.Load(path));
        }
        finally { File.Delete(path); }
    }
}
