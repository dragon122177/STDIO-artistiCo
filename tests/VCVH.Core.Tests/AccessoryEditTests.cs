using VCVH.Core.Data;
using VCVH.Core.Services;

namespace VCVH.Core.Tests;

public class AccessoryEditTests
{
    private static AccessoryTexture Icon(int n,string bundle) => new("Profile icon","1234567","ProfileIcon1234567",bundle,"test",n,n);
    [Fact]
    public void RequiresThreeDistinctIconBundles()
    {
        var items=new[]{Icon(128,"12345678"),Icon(256,"23456789"),Icon(512,"34567890")};
        Assert.Equal(3,AccessoryEditService.ValidateGroup(new("Profile icon","1234567",items)).Length);
        Assert.Throws<InvalidDataException>(()=>AccessoryEditService.ValidateGroup(new("Profile icon","1234567",items.Take(2).ToArray())));
        Assert.Throws<InvalidDataException>(()=>AccessoryEditService.ValidateGroup(new("Profile icon","1234567",new[]{items[0],items[1],Icon(512,"12345678")})));
    }
    [Fact]
    public void RejectsInvalidBundleIdentifier()
    {
        Assert.Throws<InvalidDataException>(()=>AccessoryEditService.ValidateGroup(new("Sleeve TCG","12",new[]{new AccessoryTexture("Sleeve TCG","12","ProtectorIcon12","../other","test",512,512)})));
    }
}
