using VCVH.Core.Data;

namespace VCVH.Core.Tests;

public class WallpaperDiscoveryTests
{
    [Theory]
    [InlineData("assets/resourcesassetbundle/wallpaper/wallpaper0076/tcg/texture.png","0076","TCG")]
    [InlineData("Assets/ResourcesAssetBundle/Wallpaper/Wallpaper2001/OCG/a.asset","2001","OCG")]
    public void DetectsExactWallpaperFamily(string path,string id,string region)
    {
        var identity=CardCatalogExtractor.WallpaperIdentity(path);
        Assert.True(identity.HasValue);
        Assert.Equal((id,region),identity!.Value);
    }
    [Theory]
    [InlineData("assets/resourcesassetbundle/wallpaper/common/effect.png")]
    [InlineData("assets/resourcesassetbundle/images/protector/tcg/wallpaper0076.png")]
    [InlineData("assets/resourcesassetbundle/wallpaper/wallpaper0076/unknown/a.png")]
    [InlineData("assets/resourcesassetbundle/wallpaper/wallpaper0076tcg/a.png")]
    [InlineData("ShopBGBase02")]
    public void ExcludesBackgroundAndSharedOrUnknownFamilies(string path)
        => Assert.Null(CardCatalogExtractor.WallpaperIdentity(path));

    [Fact]
    public void CacheRequiresMatchingFileIdentityAndStamp()
    {
        const string path="abc12345";
        var row=new WallpaperTexture("0076","TCG","monster",path,path,512,1024,true);
        var cached=new WallpaperCacheEntry(50,100,new[]{row});
        Assert.True(CardCatalogExtractor.CacheMatches(cached,path,50,100));
        Assert.False(CardCatalogExtractor.CacheMatches(cached,path,51,100));
        Assert.False(CardCatalogExtractor.CacheMatches(cached,path,50,101));
        Assert.False(CardCatalogExtractor.CacheMatches(cached,"def12345",50,100));
        Assert.False(CardCatalogExtractor.CacheMatches(cached with { Rows=new[]{row with { Region="unknown" }} },path,50,100));
        Assert.True(CardCatalogExtractor.CacheMatches(cached with { Rows=Array.Empty<WallpaperTexture>() },path,50,100));
    }
}
