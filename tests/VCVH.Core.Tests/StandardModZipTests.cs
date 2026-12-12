using VCVH.Core.Services;
using VCVH.Core.Models;

namespace VCVH.Core.Tests;

public class StandardModZipTests
{
    [Fact]
    public void ReadmeAlwaysListsEveryBundleAfterCustomDescription()
    {
        var items=new[]{
            new StandardModItem("Card","42","Blitz",new[]{new StandardModFile("aabbccdd",null,512,512)}),
            new StandardModItem("Sleeve TCG","99","Blitz sleeve",new[]{new StandardModFile("ccddeeff","ProtectorIcon99",512,1024)}),
            new StandardModItem("Profile icon","100","Blitz icon",new[]{new StandardModFile("11111111","ProfileIcon100",128,128),new StandardModFile("22222222","ProfileIcon100",256,256),new StandardModFile("33333333","ProfileIcon100",512,512)})
        };
        StandardModZip.ValidateSelection(items);
        var readme=StandardModZip.BuildReadme("My custom description",items,"Extra notes");
        Assert.StartsWith("My custom description",readme);
        Assert.Contains("Blitz sleeve | ID: 99",readme);
        foreach(var f in items.SelectMany(x=>x.Files))Assert.Contains(f.Bundle,readme);
        Assert.Contains("Total bundles: 5",readme);
        Assert.Contains("VCVH mods",readme);
    }
    [Theory]
    [InlineData(StandardZipMode.WithoutManifest,1)]
    [InlineData(StandardZipMode.WithManifest,1)]
    [InlineData(StandardZipMode.Both,2)]
    public void OutputVariantsHaveDistinctPredictableNames(StandardZipMode mode,int count)
    {
        var paths=StandardModZip.OutputPaths(Path.Combine(Path.GetTempPath(),"Blitz.zip"),mode);
        Assert.Equal(count,paths.Length);
        Assert.Equal("Blitz.zip",Path.GetFileName(paths[0]));
        if(count==2)Assert.Equal("Blitz-with-manifest.zip",Path.GetFileName(paths[1]));
    }

    [Fact]
    public void WallpaperLayersShareTheStandardQueueWithoutOverwritingEachOther()
    {
        var first=new VCVH.Core.Data.WallpaperTexture("0152","TCG","WallPaper0152_1","c9b10bbf","unused",1480,1172,true);
        var second=new VCVH.Core.Data.WallpaperTexture("0152","TCG","WallPaper0152_2","50b85a05","unused",960,960,true);
        var a=StandardModItem.Wallpaper(first,"Whisker Blitzclique");
        var b=StandardModItem.Wallpaper(second,"Whisker Blitzclique");
        Assert.NotEqual(a.Id,b.Id);
        var card=new StandardModItem("Card","42","Card",new[]{new StandardModFile("aabbccdd",null,0,0)});
        StandardModZip.ValidateSelection(new[]{a,b,card});
        var readme=StandardModZip.BuildReadme("Pack",new[]{a,b,card});
        Assert.Contains("Whisker Blitzclique",readme);
        Assert.Contains(first.Bundle,readme);Assert.Contains(second.Bundle,readme);
        Assert.Throws<InvalidDataException>(()=>StandardModZip.ValidateSelection(new[]{a,a}));
        Assert.Throws<InvalidDataException>(()=>StandardModItem.Wallpaper(first with {Editable=false}));
        Assert.Throws<InvalidDataException>(()=>StandardModZip.ValidateSelection(new[]{a with {Id="0152/TCG/aaaaaaaa"}}));
    }

    [Fact]
    public void RejectsOverframeAndDuplicateBundle()
    {
        Assert.Throws<InvalidDataException>(()=>StandardModItem.Card(new CardRecord{IsOverframe=true}));
        var item=new StandardModItem("Card","42","Blitz",new[]{new StandardModFile("aabbccdd",null,0,0)});
        Assert.Throws<InvalidDataException>(()=>StandardModZip.ValidateSelection(new[]{item,item}));
    }

    [Theory]
    [InlineData(StandardZipMode.WithoutManifest)]
    [InlineData(StandardZipMode.WithManifest)]
    [InlineData(StandardZipMode.Both)]
    public void VFrameOnlyZipKeepsExactPayloadAndSingleReadme(StandardZipMode mode)
    {
        var root=Path.Combine(Path.GetTempPath(),"vcvh-mixed-test-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root,"cards","42"));
        try
        {
            var canvas=Path.Combine(root,"cards","42","applied.png");
            using(var img=new SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.Rgba32>(704,1024))
            using(var output=File.Create(canvas))
                img.Save(output,new SixLabors.ImageSharp.Formats.Png.PngEncoder());
            var manifest=new OverFrameBundleManifest();
            manifest.Cards.Add(new(){CardId=42,Name="Final art",Bundle="abcdef12",ArtId=123,OverframeBaseId=123,AppliedPng="cards/42/applied.png"});
            var frame=Path.Combine(root,"art.vframe");
            VFramePackage.Write(frame,manifest,root);
            var files=StandardModZip.Export(root,Array.Empty<StandardModItem>(),Path.Combine(root,"pack.zip"),"Custom message","My notes",mode:mode,vframePath:frame);
            Assert.Equal(mode==StandardZipMode.Both?2:1,files.Count);
            foreach(var file in files)
            {
                using var zip=System.IO.Compression.ZipFile.OpenRead(file);
                Assert.Single(zip.Entries.Where(x=>x.FullName=="README.txt"));
                var entry=Assert.Single(zip.Entries.Where(x=>x.FullName==StandardModZip.VFrameEntry));
                using var stream=entry.Open();using var bytes=new MemoryStream();stream.CopyTo(bytes);
                Assert.Equal(File.ReadAllBytes(frame),bytes.ToArray());
                using var text=new StreamReader(zip.GetEntry("README.txt")!.Open());
                var readme=text.ReadToEnd();
                Assert.StartsWith("Custom message",readme);
                Assert.Contains("My notes",readme);
                Assert.Contains("Final art",readme);
                Assert.Contains("Overframes.vframe",readme);
                Assert.DoesNotContain("Merge the included 0000",readme);
                Assert.Equal(mode==StandardZipMode.WithManifest||file.EndsWith("-with-manifest.zip"),zip.GetEntry("manifest.json") is not null);
            }
        }
        finally{Directory.Delete(root,true);}
    }

    [Fact]
    public void MixedReadmeAndQueueRejectDuplicateTargets()
    {
        var standard=new StandardModItem("Card","7","Normal",new[]{new StandardModFile("aabbccdd",null,0,0)});
        var frame=StandardModItem.Overframe(42,"Final art","abcdef12");
        StandardModZip.ValidateMixedSelection(new[]{standard,frame});
        var readme=StandardModZip.BuildReadme("My collection",new[]{standard,frame},"My message");
        Assert.Contains("Normal",readme);Assert.Contains("Final art",readme);
        Assert.Contains("0000",readme);Assert.Contains("Overframes.vframe",readme);
        Assert.Contains("Total resources: 2",readme);
        Assert.Throws<InvalidDataException>(()=>StandardModZip.ValidateMixedSelection(new[]{standard,StandardModItem.Overframe(42,"Duplicate","aabbccdd")}));
        Assert.Throws<InvalidDataException>(()=>StandardModZip.ValidateMixedSelection(new[]{frame,frame}));
    }

}
