using System.Text.Json;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Formats.Png;
using VCVH.Core.Services;

namespace VCVH.Core.Tests;

public class CardCaseImportTests
{
    [Fact]
    public void ValidatesNativePngsAndRejectsWrongIdentityOrMissingFile()
    {
        string root=Path.Combine(Path.GetTempPath(),"case-import-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var file=new CardCaseExtractionFile("Normal","Small","Normal/normal_small_256.png","12345678","DeckCase012",256,256);
            var plan=new CardCaseExtractionPlan("Blitz","1080012",new[]{file});
            var options=new JsonSerializerOptions{PropertyNamingPolicy=JsonNamingPolicy.CamelCase};
            string meta=Path.Combine(root,"cardcase_info.json");
            string png=Path.Combine(root,file.RelativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(png)!);
            File.WriteAllText(meta,JsonSerializer.Serialize(new{formatVersion=1,name=plan.Name,id=plan.Id,files=plan.Files},options));
            using(var image=new Image<Rgba32>(256,256,new Rgba32(20,40,60,128)))image.Save(png,new PngEncoder());
            Assert.Equal(png,CardCaseImportService.Validate(plan,root)[file.Bundle]);
            CardCaseImportService.VerifyPixels(png,png);
            Assert.Throws<InvalidDataException>(()=>CardCaseImportService.Validate(plan with{Id="1080013"},root));
            using(var wrong=new Image<Rgba32>(512,512))wrong.Save(png,new PngEncoder());
            Assert.Contains("expected 256",Assert.Throws<InvalidDataException>(()=>CardCaseImportService.Validate(plan,root)).Message);
            File.Delete(png);
            Assert.Contains(file.RelativePath,Assert.Throws<FileNotFoundException>(()=>CardCaseImportService.Validate(plan,root)).Message);
        }
        finally{Directory.Delete(root,true);}
    }
}
