using VCVH.Core.Data;

namespace VCVH.Core.Tests;
public class WallpaperGroupingTests
{
    [Fact]
    public void KeepsRegionsSeparateAndDoesNotPairAmbiguousLayers()
    {
        WallpaperTexture T(string region,string name,string bundle)=>new("0017",region,name,bundle,bundle,512,512,true);
        var groups=WallpaperGrouping.Group(new[]{T("TCG","Wallpaper0017_1","12345678"),T("TCG","Wallpaper0017_2","23456789"),
            T("TCG","WallpaperIcon0017","34567890"),T("OCG","Wallpaper0017_1","45678901")},new Dictionary<string,string>{{"0017","Dark Magician"}});
        var group=Assert.Single(groups);
        Assert.Equal("Dark Magician",group.Name);Assert.Equal("1130017",WallpaperGrouping.ItemId(group.Id));
        var tcg=group.Variants.Single(v=>v.Region=="TCG");
        Assert.Equal("23456789",WallpaperGrouping.Pair(tcg)!.Value.Back.Bundle);
        Assert.Null(WallpaperGrouping.Pair(group.Variants.Single(v=>v.Region=="OCG")));
        Assert.Null(WallpaperGrouping.Pair(tcg with {Layers=tcg.Layers.Append(T("TCG","Other_1","56789012")).ToArray()}));
    }
}
