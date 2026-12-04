using System.Text.Json;
using System.Text.Json.Nodes;
using VCVH.Core.Services;
namespace VCVH.Core.Tests;
public class ThemeRecoveryTests
{
    [Theory]
    [InlineData("\"true\"",true)]
    [InlineData("\"false\"",false)]
    [InlineData("1",true)]
    [InlineData("0",false)]
    public void LegacySidebarRecoveryPreservesPresets(string value,bool expected)
    {
        var t=PersonalTheme.NeonIdol();t.Buttons["CardArtTab"].Normal=new string('a',64)+".png";
        var library=new PersonalThemeLibrary{Active=t.Name,Themes=new(){t},Palettes=new(){ThemePalette.Capture(t,"Palette")}};
        var json=JsonNode.Parse(JsonSerializer.Serialize(library))!;
        json["Themes"]![0]!["Sidebar"]=JsonNode.Parse(value);
        WithFile(json.ToJsonString(),(path,original)=>{
            var repaired=PersonalThemeLibrary.Load(path);Assert.Null(repaired.Active);Assert.NotNull(repaired.RecoveryNotice);
            Assert.Equal(expected,repaired.Themes.Single().Sidebar);Assert.Equal(t.Buttons["CardArtTab"].Normal,repaired.Themes.Single().Buttons["CardArtTab"].Normal);
            Assert.Single(repaired.Palettes);Assert.Null(PersonalThemeLibrary.Load(path).RecoveryNotice);AssertBackup(path,original);
        });
    }
    [Fact] public void InvalidPresetDoesNotBlockValidPreset()
    {
        var a=PersonalTheme.NeonIdol();var b=PersonalTheme.Create();
        var json=JsonNode.Parse(JsonSerializer.Serialize(new PersonalThemeLibrary{Active=a.Name,Themes=new(){a,b}}))!;
        json["Themes"]![0]!["Sidebar"]="unknown";
        WithFile(json.ToJsonString(),(path,original)=>{var result=PersonalThemeLibrary.Load(path);Assert.Null(result.Active);Assert.Equal(b.Name,result.Themes.Single().Name);AssertBackup(path,original);});
    }
    [Fact] public void MalformedJsonOpensClassicWithRecoverableOriginal()
    {
        WithFile("{\"Themes\":[",(path,original)=>{var result=PersonalThemeLibrary.Load(path);Assert.Null(result.Active);Assert.Single(result.Themes);AssertBackup(path,original);});
    }
    private static void WithFile(string text,Action<string,byte[]> check)
    {
        string dir=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);string path=Path.Combine(dir,"themes.json");
        try{File.WriteAllText(path,text);check(path,File.ReadAllBytes(path));}finally{Directory.Delete(dir,true);}
    }
    private static void AssertBackup(string path,byte[] original)=>Assert.Equal(original,File.ReadAllBytes(Directory.GetFiles(Path.GetDirectoryName(path)!,"themes.json.recovery-*.json").Single()));
}
