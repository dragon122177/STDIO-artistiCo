using VCVH.Core.Data;

namespace VCVH.Core.Tests;

public class ResourceIndexStorageTests
{
    [Fact]
    public void LegacyFallbackRequiresSameSchemaAndPortableLocation()
    {
        string root=Path.Combine(Path.GetTempPath(),"portable");
        string legacy=Path.Combine(Path.GetTempPath(),"legacy");
        Assert.Equal(Path.Combine(legacy,"CardCatalogCache","v1-key.json"),
            ResourceIndexStorage.LegacyPath(Path.Combine(root,"cache","CardCatalogCache","v1-key.json"),root,legacy));
        Assert.Null(ResourceIndexStorage.LegacyPath(Path.Combine(root,"cache","AccessoryCache","v3-key.json"),root,legacy));
        Assert.Null(ResourceIndexStorage.LegacyPath(Path.Combine(root,"outside","v1-key.json"),root,legacy));
    }
    [Fact]
    public void EmptyClassificationIsAValidCacheHit()
    {
        var a=new AccessoryCacheEntry(10,20,Array.Empty<AccessoryTexture>());
        Assert.True(CardCatalogExtractor.AccessoryCacheMatches(a,"bundle",10,20));
        Assert.False(CardCatalogExtractor.AccessoryCacheMatches(a,"bundle",11,20));
        Assert.False(CardCatalogExtractor.AccessoryCacheMatches(a,"bundle",10,21));
        Assert.False(CardCatalogExtractor.AccessoryCacheMatches(null,"bundle",10,20));
        Assert.True(CardBundleIndex.Matches(new CardBundleIndexEntry(10,20,Array.Empty<int>()),10,20));
    }
}
