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
    [Fact]
    public void RejectsOverframeAndDuplicateBundle()
    {
        Assert.Throws<InvalidDataException>(()=>StandardModItem.Card(new CardRecord{IsOverframe=true}));
        var item=new StandardModItem("Card","42","Blitz",new[]{new StandardModFile("aabbccdd",null,0,0)});
        Assert.Throws<InvalidDataException>(()=>StandardModZip.ValidateSelection(new[]{item,item}));
    }
}
