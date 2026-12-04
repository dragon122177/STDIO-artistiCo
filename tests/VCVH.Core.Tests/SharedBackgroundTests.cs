using VCVH.Core.Assets;

namespace VCVH.Core.Tests;

public class SharedBackgroundTests
{
    [Theory]
    [InlineData("ShopBGBase02",true)]
    [InlineData("ShopBGBase01",false)]
    [InlineData("shopbgbase02",false)]
    [InlineData("ShopBGBase02_copy",false)]
    public void TargetRequiresExactName(string name,bool expected)
        =>Assert.Equal(expected,SharedBackgroundReader.IsTarget(name));

    [Fact]
    public void DiagnosticDoesNotClaimAnimationPlayback()
    {
        var info=new BackgroundTextureInfo("ShopBGBase02","CAB-test",12,1920,1080);
        var result=new BackgroundInspection(info,Array.Empty<byte>(),Array.Empty<BackgroundTextureInfo>(),
            new Dictionary<string,int>{{"VideoPlayer",1}},new[]{"AnimationClip: ShopBG"});
        Assert.Contains("VideoPlayer: 1",result.Report());
        Assert.Contains("do not prove playback",result.Report());
        Assert.Contains("Monster wallpapers are separate",result.Report());
    }
}
