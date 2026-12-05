using VCVH.Core.Services;
namespace VCVH.Core.Tests;
public class StagePopTests
{
    [Fact] public void StageUsesLivePaletteAndKeepsOverrides()
    {
        var t=PersonalTheme.StagePop();Assert.True(t.StageChrome);Assert.All(t.Buttons.Values,b=>Assert.Null(b.Border));
        t.Colors["AccentBrush"]="#FF0000";t.Colors["ControlBorderBrush"]="#00FF00";
        Assert.Equal("#FF0000",t.StageAccentFor("CardArtTab"));Assert.Equal("#00FF00",t.StageAccentFor("OptionsTab"));
        t.HarmonySeed="#1122FF";ThemeHarmony.Regenerate(t);Assert.Equal(t.Colors["AccentBrush"],t.StageAccentFor("CardArtTab"));
        t.Buttons["CardArtTab"].Border="#FFFFFF";Assert.Equal("#FFFFFF",t.StageAccentFor("CardArtTab"));
        Assert.True(t.Clone().StageChrome);Assert.False(PersonalTheme.NeonIdol().StageChrome);
    }
    [Fact] public void StageIsOptionalAndRoundTrips()
    {
        var t=PersonalTheme.StagePop();t.Validate();
        Assert.All(t.Buttons.Values,b=>{Assert.Equal("Stage",b.FrameStyle);Assert.Null(b.Normal);});
        Assert.Equal("Stage",t.Clone().Buttons["OptionsTab"].FrameStyle);
        Assert.All(PersonalTheme.NeonIdol().Buttons.Values,b=>Assert.Equal("Inherit",b.FrameStyle));
    }
}
