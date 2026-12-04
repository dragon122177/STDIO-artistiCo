using VCVH.Core.Services;
namespace VCVH.Core.Tests;
public class PersonalThemeTests
{
    [Fact] public void ThemesRoundTripAndCloneIndependently()
    {
        var theme=PersonalTheme.Create();theme.Name="Chibi";theme.Buttons["CardArtTab"].Width=200;theme.Buttons["CardArtTab"].Hover=new string('a',64)+".png";theme.Colors["AccentBrush"]="#FF44CC";
        theme.Validate();var copy=theme.Clone();copy.Buttons["CardArtTab"].Width=120;Assert.Equal(200,theme.Buttons["CardArtTab"].Width);
        string folder=Path.Combine(Path.GetTempPath(),"theme-test-"+Guid.NewGuid().ToString("N")),file=Path.Combine(folder,"themes.json");
        try{new PersonalThemeLibrary{Active=theme.Name,Themes=new(){theme}}.Save(file);var loaded=PersonalThemeLibrary.Load(file);Assert.Equal("Chibi",loaded.Active);Assert.Equal("#FF44CC",loaded.Themes[0].Colors["AccentBrush"]);Assert.Equal(theme.Buttons["CardArtTab"].Hover,loaded.Themes[0].Buttons["CardArtTab"].Hover);}
        finally{if(Directory.Exists(folder))Directory.Delete(folder,true);}
    }
    [Fact] public void PopOutReservesBothImageStatesAndPersists()
    {
        var t=PersonalTheme.Create();var b=t.Buttons["CardArtTab"];b.PopOut=true;b.Width=100;b.Height=45;b.IconWidth=140;b.IconHeight=160;b.OffsetX=-50;b.OffsetY=-20;
        var g=ThemePopOutLayout.Calculate(b,true);
        Assert.True(g.ImageX>=0&&g.ImageY>=0&&g.HoverY>=0);
        Assert.True(g.ImageX+g.HoverWidth<=b.Width+g.Left+g.Right);
        Assert.True(g.HoverY+g.HoverHeight<=b.Height+g.Top+g.Bottom);
        Assert.True(g.ImageY+b.IconHeight<=b.Height+g.Top+g.Bottom);
        Assert.True(g.Top>0);Assert.True(t.Clone().Buttons["CardArtTab"].PopOut);
        Assert.Equal(default(ThemePopOutLayout),ThemePopOutLayout.Calculate(b,false));
        Assert.False(PersonalTheme.Create().Buttons["CardArtTab"].PopOut);
    }
    [Fact] public void NeonStarterAndClassicAreIndependent()
    {
        var t=PersonalTheme.NeonIdol();t.Validate();Assert.True(t.DecorativeChrome);Assert.False(PersonalTheme.Create().DecorativeChrome);
        Assert.All(t.Buttons.Values,b=>Assert.Null(b.Normal));
        t.Buttons["CardArtTab"].FrameStyle="Circuit";Assert.Equal("Circuit",t.Clone().Buttons["CardArtTab"].FrameStyle);
        t.Buttons["CardArtTab"].FrameStyle="unknown";Assert.Throws<InvalidDataException>(t.Validate);
    }
    [Fact] public void RejectInvalidThemeInputs()
    {
        var t=PersonalTheme.Create();t.Buttons["CardArtTab"].Normal="../outside.png";Assert.Throws<InvalidDataException>(t.Validate);
        t=PersonalTheme.Create();t.Buttons["CardArtTab"].Width=double.NaN;Assert.Throws<InvalidDataException>(t.Validate);
        t=PersonalTheme.Create();t.Colors["BgBrush"]="garbage";Assert.Throws<InvalidDataException>(t.Validate);
    }
}
