using VCVH.Core.Data;

namespace VCVH.Core.Tests;

public class AccessoryDiscoveryTests
{
    [Theory]
    [InlineData("assets/resourcesassetbundle/protector/tcg/a","ProtectorIcon123","Sleeve TCG","123")]
    [InlineData("assets/resourcesassetbundle/protector/ocg/a","ProtectorIcon456","Sleeve OCG","456")]
    [InlineData("assets/resourcesassetbundle/protector/common/a","ProtectorIcon789","Sleeve common","789")]
    [InlineData("assets/resourcesassetbundle/images/profileicon/a","ProfileIcon1234567","Profile icon","1234567")]
    public void MatchesFamilyAndInternalIdentity(string path,string name,string category,string id)
    {
        var result=CardCatalogExtractor.IdentifyAccessory(path,name,"12345678","test",512,512);
        Assert.NotNull(result);
        Assert.Equal(category,result.Category);
        Assert.Equal(id,result.Id);
    }

    [Theory]
    [InlineData(64)]
    [InlineData(128)]
    [InlineData(512)]
    public void IdentifiesCoinTexture(int size)
    {
        var result=CardCatalogExtractor.IdentifyAccessory("assets/resourcesassetbundle/images/cointoss/example","CoinTossIcon_1090001","12345678","test",size,size);
        Assert.NotNull(result);
        Assert.Equal(CoinVariants.Category,result.Category);
        Assert.Equal("1090001",result.Id);
    }
    [Fact]
    public void RejectsUnrelatedAndNonNativeCoinTextures()
    {
        Assert.Null(CardCatalogExtractor.IdentifyAccessory("assets/images/cointoss/a.fbx","CoinTossIcon_1090001","12345678","test",512,512));
        Assert.Null(CardCatalogExtractor.IdentifyAccessory("assets/images/cointoss/a","CoinTossIcon_1090001","12345678","test",256,256));
        Assert.Null(CardCatalogExtractor.IdentifyAccessory("assets/images/cointoss/a","CoinTossIcon_1090001","12345678","test",64,128));
        Assert.Null(CardCatalogExtractor.IdentifyAccessory("assets/images/other/a","CoinTossIcon_1090001","12345678","test",512,512));
        Assert.Null(CardCatalogExtractor.IdentifyAccessory("assets/images/cointoss/a","CoinTossIcon_shadow","12345678","test",512,512));
    }
    [Fact]
    public void DoesNotClassifyUnrelatedImages()
    {
        Assert.Null(CardCatalogExtractor.IdentifyAccessory("card/images/illust/common/1","ProtectorIcon123","a","b",512,512));
        Assert.Null(CardCatalogExtractor.IdentifyAccessory("assets/images/profileicon/a","Unrelated1234567","a","b",512,512));
    }

    [Fact]
    public void GroupsIconResolutionsWithoutGuessingMissingVariants()
    {
        var items=new[]{128,256,512}.Select(n=>new AccessoryTexture("Profile icon","1234567","ProfileIcon1234567",n.ToString(),"test",n,n)).ToArray();
        Assert.Equal("3 sizes",Assert.Single(CardCatalogExtractor.GroupAccessories(items)).Status);
        Assert.Equal("Partial",Assert.Single(CardCatalogExtractor.GroupAccessories(items.Take(1))).Status);
    }
}
