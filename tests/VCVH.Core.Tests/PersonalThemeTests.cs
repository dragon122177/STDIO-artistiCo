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
    [Fact] public void RejectInvalidThemeInputs()
    {
        var t=PersonalTheme.Create();t.Buttons["CardArtTab"].Normal="../outside.png";Assert.Throws<InvalidDataException>(t.Validate);
        t=PersonalTheme.Create();t.Buttons["CardArtTab"].Width=double.NaN;Assert.Throws<InvalidDataException>(t.Validate);
        t=PersonalTheme.Create();t.Colors["BgBrush"]="garbage";Assert.Throws<InvalidDataException>(t.Validate);
    }
}
