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
}
