using VCVH.Core.Services;
namespace VCVH.Core.Tests;
public class ThemeHarmonyTests
{
    [Theory]
    [InlineData("#FF00AA")]
    [InlineData("#00FF00")]
    [InlineData("#000000")]
    [InlineData("#FFFFFF")]
    [InlineData("#0000FF")]
    [InlineData("#777777")]
    public void AllHarmoniesAreValidAndReadable(string seed)
    {
        foreach(var mode in ThemeHarmony.Modes)
        {
            var theme=PersonalTheme.Create();theme.HarmonySeed=seed;theme.HarmonyMode=mode;ThemeHarmony.Regenerate(theme);theme.Validate();
            foreach(string key in new[]{"PanelBrush","ButtonBgBrush","AccentBrush","SelectedBrush","HoverBrush"})
                Assert.True(ThemeHarmony.Contrast(theme.Colors["TextBrush"],theme.Colors[key])>=4.5,key);
            Assert.Equal(theme.Colors["AccentBrush"],ThemeHarmony.Generate(seed,mode)["AccentBrush"]);
        }
    }
    [Fact] public void PalettesDoNotChangeArtworkOrGeometry()
    {
        var theme=PersonalTheme.NeonIdol();var b=theme.Buttons["CardArtTab"];b.Width=210;b.Normal=new string('a',64)+".png";b.PopOut=true;b.FrameStyle="Star";
        var other=PersonalTheme.Create();other.AutoHarmony=true;other.HarmonySeed="#0088FF";ThemeHarmony.Regenerate(other);
        var palette=ThemePalette.Capture(other,"Blue");palette.Apply(theme);
        Assert.Equal(other.Colors["AccentBrush"],theme.Colors["AccentBrush"]);Assert.Equal(210,b.Width);Assert.True(b.PopOut);Assert.Equal("Star",b.FrameStyle);Assert.NotNull(b.Normal);
        theme.Colors["AccentBrush"]="#000000";Assert.NotEqual(theme.Colors["AccentBrush"],palette.Colors["AccentBrush"]);
    }
    [Fact] public void OldLibraryAndPaletteRoundTrip()
    {
        string dir=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);string path=Path.Combine(dir,"themes.json");
        try{File.WriteAllText(path,"{\"Active\":null,\"Themes\":[]}");var lib=PersonalThemeLibrary.Load(path);Assert.Empty(lib.Palettes);
        lib.Palettes.Add(ThemePalette.Capture(PersonalTheme.Create(),"Classic"));lib.Save(path);Assert.Single(PersonalThemeLibrary.Load(path).Palettes);}
        finally{Directory.Delete(dir,true);}
    }
}
