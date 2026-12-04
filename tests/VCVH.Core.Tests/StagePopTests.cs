using VCVH.Core.Services;
namespace VCVH.Core.Tests;
public class StagePopTests
{
    [Fact] public void StageIsOptionalAndRoundTrips()
    {
        var t=PersonalTheme.StagePop();t.Validate();
        Assert.All(t.Buttons.Values,b=>{Assert.Equal("Stage",b.FrameStyle);Assert.Null(b.Normal);});
        Assert.Equal("Stage",t.Clone().Buttons["OptionsTab"].FrameStyle);
        Assert.All(PersonalTheme.NeonIdol().Buttons.Values,b=>Assert.Equal("Inherit",b.FrameStyle));
    }
}
