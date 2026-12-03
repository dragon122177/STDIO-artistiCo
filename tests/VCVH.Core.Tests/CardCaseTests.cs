using VCVH.Core.Data;
using VCVH.Core.Services;

namespace VCVH.Core.Tests;

public class CardCaseTests
{
    private static AccessoryTexture Detect(string name,int size,string bundle)
        =>CardCatalogExtractor.IdentifyAccessory("assets/resourcesassetbundle/images/deckcase/test",name,bundle,"test",size,size)!;
    [Fact]
    public void GroupsAllSevenTexturesIntoThreeOrientationsWithSharedOfficialId()
    {
        var textures=new[]{Detect("DeckCase012",256,"00000001"),
            Detect("DeckCase012_L",256,"00000002"),Detect("DeckCase012_L",512,"00000003"),
            Detect("DeckCase012_L_reverse",256,"00000004"),Detect("DeckCase012_L_reverse",512,"00000005"),
            Detect("DeckCase012_Open_L",256,"00000006"),Detect("DeckCase012_Open_L",512,"00000007")};
        var groups=CardCatalogExtractor.GroupAccessories(textures);
        Assert.Equal(3,groups.Count);
        Assert.All(groups,g=>{Assert.Equal("1080012",g.Id);Assert.Equal("Complete",g.Status);});
        var items=groups.Select(StandardModItem.Accessory).ToArray();
        StandardModZip.ValidateSelection(items);
        Assert.Equal(7,items.Sum(i=>i.Files.Count));
        var readme=StandardModZip.BuildReadme("Card case test",items);
        foreach(var t in textures)Assert.Contains(t.Bundle,readme);
    }
    [Fact]
    public void RejectsIncompleteOrAmbiguousOrientation()
    {
        var item=Detect("DeckCase012_Open_L",512,"00000001");
        var group=new AccessoryGroup(item.Category,item.Id,new[]{item});
        Assert.Equal("Partial",group.Status);
        Assert.Throws<InvalidDataException>(()=>AccessoryEditService.ValidateGroup(group));
        Assert.Null(CardCaseVariants.Identify("DeckCase012_Unknown", "00000002","test",512,512));
        Assert.Null(CardCaseVariants.Identify("DeckCase012","00000003","test",512,512));
    }
}
