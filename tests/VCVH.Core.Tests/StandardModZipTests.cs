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
}
