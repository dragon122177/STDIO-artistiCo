using System.Text.Json;
using System.Text.Json.Serialization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace VCVH.Core.Services;

public sealed record ThemeButton
{
    public string? Normal {get;set;}
    public string? Hover {get;set;}
    public string? Selected {get;set;}
    public string? Backdrop {get;set;}
    public List<string> IdleFrames {get;set;}=new();
    public List<string> HoverFrames {get;set;}=new();
    public int IdleFps {get;set;}=8;
    public int HoverFps {get;set;}=12;
    public bool HoverLoop {get;set;}
    public bool ClickFeedback {get;set;}=true;
    public bool TrimIconOnImport {get;set;}=true;
    public double IconZoom {get;set;}=100;
    public bool PopOut {get;set;}
    public string FrameStyle {get;set;}="Inherit";
    public double Width {get;set;}=168;
    public double Height {get;set;}=70;
    public double IconWidth {get;set;}=56;
    public double IconHeight {get;set;}=56;
    public double OffsetX {get;set;}
    public double OffsetY {get;set;}
    public double FontSize {get;set;}=15;
    public double Radius {get;set;}=12;
    public double BorderWidth {get;set;}=2;
    public string TextPosition {get;set;}="Right";
    public string Fit {get;set;}="Fit";
    public string? Label {get;set;}
    public string? Background {get;set;}
    public string? Border {get;set;}
    public string? Foreground {get;set;}
}

// Layout in device-independent pixels. Reserve the full normal and hover
// bounds outside the frame, so nearby navigation items never need to overlap.
public readonly record struct ThemePopOutLayout(double Left,double Top,double Right,double Bottom,
    double ImageX,double ImageY,double HoverY,double HoverWidth,double HoverHeight)
{
    public static ThemePopOutLayout Calculate(ThemeButton b,bool enabled)
    {
        if(!enabled)return default;
        double x=(b.TextPosition=="Right"?6:(b.Width-b.IconWidth)/2)+b.OffsetX;
        double y=-Math.Max(10,b.IconHeight*.24)+b.OffsetY;
        double hw=b.IconWidth*1.08,hh=b.IconHeight*1.08,hy=y-6;
        double left=Math.Ceiling(Math.Max(0,-x));
        double top=Math.Ceiling(Math.Max(0,-hy));
        double right=Math.Ceiling(Math.Max(0,x+hw-b.Width));
        double bottom=Math.Ceiling(Math.Max(0,Math.Max(y+b.IconHeight,hy+hh)-b.Height));
        return new(left,top,right,bottom,x+left,y+top,hy+top,hw,hh);
    }
}
public sealed class PersonalTheme
{
    public string Name {get;set;}="My theme";
    public bool Sidebar {get;set;}=true;
    public bool DecorativeChrome {get;set;}
    public bool StageChrome {get;set;}
    public bool AnimateIcons {get;set;}=true;
    public bool ReinterpretNewImages {get;set;}
    public bool AutoHarmony {get;set;}
    public string HarmonySeed {get;set;}="#F18BDA";
    public string HarmonyMode {get;set;}="Split complementary";
    public string? HeaderImage {get;set;}
    public double HeaderArtWidth {get;set;}=280;
    public double HeaderArtHeight {get;set;}=60;
    public bool UseLegacyBackground {get;set;}=true;
    public string? BackgroundImage {get;set;}
    public double Dim {get;set;}=.42;
    public Dictionary<string,string> Colors {get;set;}=DefaultColors();
    public Dictionary<string,ThemeButton> Buttons {get;set;}=new();
    public static string[] ButtonIds=>["CardArtTab","OverFrameTab","CutinTab","AccessoriesTab","BackgroundTab","WallpapersTab","CardSymbolsTab","DatabaseTab","ToolsTab","ImportExportTab","OptionsTab","AboutTab"];
    public static Dictionary<string,string> DefaultColors()=>new()
    {
        ["BgBrush"]="#1A1F24",
        ["PanelBrush"]="#242B33",
        ["AccentBrush"]="#2F9E6B",
        ["TextBrush"]="#E8EEF2",
        ["MutedBrush"]="#B7C2CC",
        ["WarningBrush"]="#E8A85C",
        ["ControlBgBrush"]="#1A222A",
        ["ControlBorderBrush"]="#3A4652",
        ["ButtonBgBrush"]="#2C3540",
        ["SelectedBrush"]="#2F4A3A",
        ["TabSelectedBrush"]="#2C3540",
        ["HoverBrush"]="#2A333C",
        ["AlternateBrush"]="#1F272F",
        ["StatusBrush"]="#15191E",
        ["TabIdleBrush"]="#1F252B",
        ["SelectionHoverBrush"]="#365544"
    };
    public static PersonalTheme Create()=>new(){Buttons=ButtonIds.ToDictionary(id=>id,_=>new ThemeButton())};
    public static PersonalTheme NeonIdol()
    {
        var t=Create();t.Name="Neon Idol";t.DecorativeChrome=true;
        t.Colors=new()
        {
            ["BgBrush"]="#151125",["PanelBrush"]="#241B38",["AccentBrush"]="#F18BDA",
            ["TextBrush"]="#FFF4FF",["MutedBrush"]="#CEBEDF",["WarningBrush"]="#FFD089",
            ["ControlBgBrush"]="#1B152C",["ControlBorderBrush"]="#7958A1",["ButtonBgBrush"]="#342044",
            ["SelectedBrush"]="#563269",["TabSelectedBrush"]="#5B305F",["HoverBrush"]="#4C2F62",
            ["AlternateBrush"]="#2C2040",["StatusBrush"]="#1A132B",["TabIdleBrush"]="#251932",
            ["SelectionHoverBrush"]="#604079"
        };
        foreach(var b in t.Buttons.Values){b.Width=174;b.Height=55;b.IconWidth=38;b.IconHeight=42;b.Radius=9;b.FontSize=14;b.BorderWidth=1.5;}
        t.Buttons["OverFrameTab"].Border="#9A91FF";
        t.Buttons["WallpapersTab"].Border="#77DFFF";
        t.Buttons["BackgroundTab"].Border="#77DFFF";
        t.Buttons["OptionsTab"].Border="#77DFFF";
        t.Buttons["ImportExportTab"].Border="#BEA0FF";
        return t;
    }
    public static string[] FrameStyles=>["Inherit","Clean","Idol","Circuit","Star","Stage","Stage Ribbon","Stage Circuit","Stage Crown"];
    public static bool IsStageFrame(string style)=>style is "Stage" or "Stage Ribbon" or "Stage Circuit" or "Stage Crown";
    public void ApplyFrameStyle(string style)
    {
        if(!FrameStyles.Contains(style))throw new ArgumentException("Unknown frame style.",nameof(style));
        foreach(var b in Buttons.Values)b.FrameStyle=style;
    }
    public static PersonalTheme StagePop()
    {
        var t=NeonIdol();t.Name="Stage Pop";t.StageChrome=true;
        t.Colors["BgBrush"]="#120E24";t.Colors["PanelBrush"]="#211936";
        t.Colors["AccentBrush"]="#FF89DD";t.Colors["ControlBorderBrush"]="#7BDFFF";
        t.Colors["ButtonBgBrush"]="#3A214D";t.Colors["HoverBrush"]="#533163";t.Colors["TabSelectedBrush"]="#643762";
        foreach(var b in t.Buttons.Values)
        {
            b.FrameStyle="Stage";b.Width=204;b.Height=60;b.IconWidth=42;b.IconHeight=42;
            b.FontSize=16;b.BorderWidth=1.8;b.Radius=8;b.Border=null;
        }
        return t;
    }
    // A shared color role, not a baked-in accent. Explicit per-button overrides win.
    public string StageAccentFor(string id)
        =>Buttons[id].Border??Colors[id is "WallpapersTab" or "BackgroundTab" or "OptionsTab" or "OverFrameTab" or "ImportExportTab" ? "ControlBorderBrush":"AccentBrush"];
    public PersonalTheme Clone()=>JsonSerializer.Deserialize<PersonalTheme>(JsonSerializer.Serialize(this))!;
    public static bool ValidColor(string? s)=>s is not null&&Regex.IsMatch(s,@"\A#[0-9a-fA-F]{6}\z");
    public static bool ValidSequence(List<string>? frames)=>frames is not null&&frames.Count<=24&&(frames.Count==0||frames.Count>=2)&&frames.All(s=>s is not null&&ValidAsset(s));
    public static bool ValidAsset(string? s)=>s is null||Regex.IsMatch(s,@"\A[0-9a-f]{64}\.png\z");
    public static bool ValidName(string? s)=>!string.IsNullOrWhiteSpace(s)&&s.Length<=64&&!s.Any(char.IsControl);
    public void Validate()
    {
        static bool Range(double n,double a,double b)=>double.IsFinite(n)&&n>=a&&n<=b;
        if(!ValidName(Name)||!ValidColor(HarmonySeed)||!ThemeHarmony.ValidMode(HarmonyMode)||!Range(Dim,0,1)||!Range(HeaderArtWidth,80,400)||!Range(HeaderArtHeight,32,100)||!ValidAsset(BackgroundImage)||!ValidAsset(HeaderImage)||Colors is null||Buttons is null||
            Colors.Count!=DefaultColors().Count||Colors.Any(x=>!DefaultColors().ContainsKey(x.Key)||!ValidColor(x.Value))||
            Buttons.Count!=ButtonIds.Length||Buttons.Keys.Any(k=>!ButtonIds.Contains(k)))
            throw new InvalidDataException("Invalid theme settings.");
        foreach(var b in Buttons.Values)
        {
            if(b is null||!ValidAsset(b.Normal)||!ValidAsset(b.Hover)||!ValidAsset(b.Selected)||!ValidAsset(b.Backdrop)||
                !ValidSequence(b.IdleFrames)||!ValidSequence(b.HoverFrames)||b.IdleFps is <4 or >10||b.HoverFps is <4 or >15||!Range(b.IconZoom,40,150)||
                !Range(b.Width,72,320)||!Range(b.Height,32,200)||!Range(b.IconWidth,12,240)||!Range(b.IconHeight,12,180)||
                !Range(b.OffsetX,-150,150)||!Range(b.OffsetY,-100,100)||!Range(b.FontSize,10,36)||
                !Range(b.Radius,0,40)||!Range(b.BorderWidth,0,8)||
                !FrameStyles.Contains(b.FrameStyle)||
                b.TextPosition is not ("Right" or "Below" or "Overlay" or "Hidden")||b.Fit is not ("Fit" or "Fill" or "Stretch")||
                (b.Label is not null&&(b.Label.Length>64||b.Label.Any(char.IsControl)))||
                (b.Background is not null&&!ValidColor(b.Background))||(b.Border is not null&&!ValidColor(b.Border))||
                (b.Foreground is not null&&!ValidColor(b.Foreground)))throw new InvalidDataException("Invalid navigation button settings.");
        }
        // Settings must remain reachable even with hidden text and missing assets.
        var options=Buttons["OptionsTab"];
        if(options.TextPosition=="Hidden"&&options.Normal is null)throw new InvalidDataException("Options must have a visible label or image.");
    }
}
public sealed class PersonalThemeLibrary
{
    [JsonIgnore] public string? RecoveryNotice {get;private set;}
    public string? Active {get;set;}
    public List<PersonalTheme> Themes {get;set;}=new();
    public List<ThemePalette> Palettes {get;set;}=new();
    public void Validate()
    {
        if(Themes is null||Themes.Count>32||Themes.Any(t=>t is null)||
            Themes.Select(t=>t.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=Themes.Count||
            (Active is not null&&!Themes.Any(t=>t.Name==Active)))throw new InvalidDataException("Invalid theme library.");
        foreach(var t in Themes)t.Validate();
        if(Palettes is null||Palettes.Count>64||Palettes.Any(p=>p is null)||Palettes.Select(p=>p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=Palettes.Count)throw new InvalidDataException("Invalid palette library.");
        foreach(var palette in Palettes)palette.Validate();
    }
    private sealed class CompatibleBoolean : JsonConverter<bool>
    {
        public override bool Read(ref Utf8JsonReader reader,Type typeToConvert,JsonSerializerOptions options)
        {
            if(reader.TokenType==JsonTokenType.True)return true;
            if(reader.TokenType==JsonTokenType.False)return false;
            if(reader.TokenType==JsonTokenType.String)
            {
                var value=reader.GetString()?.Trim();
                if(bool.TryParse(value,out bool parsed))return parsed;
                if(value=="1")return true;
                if(value=="0")return false;
            }
            if(reader.TokenType==JsonTokenType.Number&&reader.TryGetInt32(out int n)&&(n==0||n==1))return n==1;
            throw new JsonException("Expected true, false, 1 or 0.");
        }
        public override void Write(Utf8JsonWriter writer,bool value,JsonSerializerOptions options)=>writer.WriteBooleanValue(value);
    }
    private static readonly JsonSerializerOptions CompatibilityOptions=new(){Converters={new CompatibleBoolean()}};
    public static PersonalThemeLibrary Load(string path)
    {
        if(!File.Exists(path))return new();
        if(new FileInfo(path).Length>4*1024*1024)throw new InvalidDataException("Theme library too large.");
        byte[] original=File.ReadAllBytes(path);
        if(original.Length>4*1024*1024)throw new InvalidDataException("Theme library too large.");
        try
        {
            var result=JsonSerializer.Deserialize<PersonalThemeLibrary>(original)??throw new InvalidDataException("Invalid theme library.");
            result.Validate();return result;
        }
        catch(Exception ex) when(ex is JsonException or InvalidDataException)
        {
            // Preserve exact original bytes before changing anything. Never silently discard
            // an unrecognised value, corrupt preset, or malformed document.
            var recovered=new PersonalThemeLibrary();
            int skipped=0;
            try
            {
                using var document=JsonDocument.Parse(original);
                if(document.RootElement.ValueKind==JsonValueKind.Object)
                {
                    if(document.RootElement.TryGetProperty("Themes",out var themes)&&themes.ValueKind==JsonValueKind.Array)
                    {
                        foreach(var item in themes.EnumerateArray())
                        {
                            try
                            {
                                var t=item.Deserialize<PersonalTheme>(CompatibilityOptions)??throw new InvalidDataException("Null theme.");
                                t.Validate();
                                if(recovered.Themes.Count>=32||recovered.Themes.Any(x=>x.Name.Equals(t.Name,StringComparison.OrdinalIgnoreCase)))throw new InvalidDataException("Duplicate or excess theme.");
                                recovered.Themes.Add(t);
                            }
                            catch(Exception e) when(e is JsonException or InvalidDataException){skipped++;}
                        }
                    }
                    if(document.RootElement.TryGetProperty("Palettes",out var palettes)&&palettes.ValueKind==JsonValueKind.Array)
                    {
                        foreach(var item in palettes.EnumerateArray())
                        {
                            try
                            {
                                var p=item.Deserialize<ThemePalette>(CompatibilityOptions)??throw new InvalidDataException("Null palette.");
                                p.Validate();
                                if(recovered.Palettes.Count>=64||recovered.Palettes.Any(x=>x.Name.Equals(p.Name,StringComparison.OrdinalIgnoreCase)))throw new InvalidDataException("Duplicate or excess palette.");
                                recovered.Palettes.Add(p);
                            }
                            catch(Exception e) when(e is JsonException or InvalidDataException){skipped++;}
                        }
                    }
                }
            }
            catch(JsonException){skipped++;}
            if(recovered.Themes.Count==0)recovered.Themes.Add(PersonalTheme.NeonIdol());
            // Always reopen in classic mode after recovery, allowing explicit activation.
            recovered.Active=null;
            string backup=path+".recovery-"+Convert.ToHexString(SHA256.HashData(original)).ToLowerInvariant()+".json";
            if(!File.Exists(backup))
            {
                using var output=new FileStream(backup,FileMode.CreateNew,FileAccess.Write,FileShare.None);
                output.Write(original);output.Flush(true);
            }
            if(!File.ReadAllBytes(backup).AsSpan().SequenceEqual(original))throw new IOException("Cannot verify original theme recovery copy.");
            // Do not overwrite changes made by another process while recovering.
            if(!File.ReadAllBytes(path).AsSpan().SequenceEqual(original))throw new IOException("Theme library changed during recovery.");
            recovered.Save(path);
            recovered.RecoveryNotice=$"Theme settings recovered. {skipped} invalid preset(s) skipped; original preserved at {backup}. Classic appearance is active.";
            return recovered;
        }
    }
    public void Save(string path)
    {
        Validate();Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{File.WriteAllText(temp,JsonSerializer.Serialize(this,new JsonSerializerOptions{WriteIndented=true}));File.Move(temp,path,true);}
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
}
