using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Formats.Png;
using VCVH.Core.Imaging;
using VCVH.Core.Services;

namespace VCVH.Core.Tests;

public class CardCaseReinterpretationTests
{
    [Theory]
    [InlineData(256)]
    [InlineData(512)]
    public void ProcessesEachNativeSizeWithoutAlteringFramedAlphaOrInput(int size)
    {
        string root=Path.Combine(Path.GetTempPath(),"vcvh-case-filter-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string input=Path.Combine(root,"source.png"),output=Path.Combine(root,"filtered.png");
            using var image=new Image<Rgba32>(512,512);
            for(int y=0;y<512;y++)
            for(int x=0;x<512;x++)
                image[x,y]=new Rgba32((byte)(x%16<6?70:150),90,110,(byte)(y<16?0:y<32?127:255));
            image.Save(input,new PngEncoder{ColorType=PngColorType.RgbWithAlpha});
            byte[] bytes=File.ReadAllBytes(input);
            using var source=ImageReinterpretation.Load(input);
            using var baseline=size==512?source.Clone():AccessoryFraming.Render(source,size,size,AccessoryFit.Stretch);
            CardCaseImportService.PrepareReinterpreted(input,size,size,output);
            using var result=ImageReinterpretation.Load(output);
            Assert.Equal(baseline.Size,result.Size);
            int changed=0;
            for(int y=0;y<size;y++)
            for(int x=0;x<size;x++)
            {
                var a=baseline[x,y];var b=result[x,y];
                Assert.Equal(a.A,b.A);
                if(a.A!=255)Assert.Equal(a,b);
                Assert.InRange(Math.Abs(a.R-b.R),0,2);
                Assert.InRange(Math.Abs(a.G-b.G),0,2);
                Assert.InRange(Math.Abs(a.B-b.B),0,2);
                if(a!=b)changed++;
            }
            Assert.True(changed>0);
            Assert.Equal(bytes,File.ReadAllBytes(input));
        }
        finally{Directory.Delete(root,true);}
    }
}
