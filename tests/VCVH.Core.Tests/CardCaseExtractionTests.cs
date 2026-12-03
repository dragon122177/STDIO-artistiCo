using VCVH.Core.Data;
using VCVH.Core.Services;

namespace VCVH.Core.Tests;

public class CardCaseExtractionTests
{
    private static AccessoryGroup[] Catalog(int index=12)
    {
        var names=new[]{("DeckCase",256),("DeckCase_L",256),("DeckCase_L",512),
            ("DeckCase_L_reverse",256),("DeckCase_L_reverse",512),("DeckCase_Open_L",256),("DeckCase_Open_L",512)};
        return CardCatalogExtractor.GroupAccessories(names.Select((x,i)=>
            CardCaseVariants.Identify(x.Item1.Replace("DeckCase",$"DeckCase{index:000}"),(i+1).ToString("x8"),"test",x.Item2,x.Item2)!)).ToArray();
    }
    [Fact]
    public void PlansAllSevenNativeFilesRegardlessOfSelectedOrientation()
    {
        var groups=Catalog();
        var selected=groups.Single(x=>x.Category==CardCaseVariants.Open) with {DisplayName="Blitz"};
        var plan=CardCaseExtractionService.Plan(selected,groups);
        Assert.Equal("CardCase_blitz_1080012",CardCaseExtractionService.FolderName(plan));
        Assert.Equal(new[]{"Normal/normal_small_256.png","Normal/normal_medium_256.png","Normal/normal_large_512.png",
            "Reverse/reverse_medium_256.png","Reverse/reverse_large_512.png","Open/open_medium_256.png","Open/open_large_512.png"},
            plan.Files.Select(f=>f.RelativePath));
        var readme=CardCaseExtractionService.BuildReadme(plan);
        foreach(var f in plan.Files){Assert.Contains(f.RelativePath,readme);Assert.Contains(f.Bundle,readme);}
    }
    [Fact]
    public void RejectsIncompleteSetBeforeExport()
    {
        var groups=Catalog();
        var partial=groups.Where(x=>x.Category!=CardCaseVariants.Open).ToArray();
        Assert.Contains("Open",Assert.Throws<InvalidDataException>(()=>CardCaseExtractionService.Plan(partial[0],partial)).Message);
        var normal=groups.Single(x=>x.Category==CardCaseVariants.Normal);
        var missing=groups.Select(g=>g.Category==normal.Category?g with{Textures=g.Textures.Where(t=>CardCaseVariants.Slot(g.Category,t.Name,t.Width,t.Height)!="Small").ToArray()}:g).ToArray();
        Assert.Contains("Normal/Small",Assert.Throws<InvalidDataException>(()=>CardCaseExtractionService.Plan(missing[0],missing)).Message);
    }
}
