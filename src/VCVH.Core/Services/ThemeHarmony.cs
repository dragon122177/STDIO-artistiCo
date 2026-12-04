using System.Globalization;

namespace VCVH.Core.Services;

// Pure, deterministic palette generation. No rendering or background work.
public static class ThemeHarmony
{
    public static string[] Modes=>["Complementary","Split complementary","Analogous","Triadic","Monochrome"];
    public static bool ValidMode(string? mode)=>Modes.Contains(mode);
    private readonly record struct Rgb(double R,double G,double B)
    {
        public static Rgb Parse(string hex)
        {
            if(!PersonalTheme.ValidColor(hex))throw new ArgumentException("Use #RRGGBB.",nameof(hex));
            return new(int.Parse(hex.AsSpan(1,2),NumberStyles.HexNumber)/255d,int.Parse(hex.AsSpan(3,2),NumberStyles.HexNumber)/255d,int.Parse(hex.AsSpan(5,2),NumberStyles.HexNumber)/255d);
        }
        public string Hex()=> $"#{(int)Math.Round(Math.Clamp(R,0,1)*255):X2}{(int)Math.Round(Math.Clamp(G,0,1)*255):X2}{(int)Math.Round(Math.Clamp(B,0,1)*255):X2}";
        public double Hue
        {
            get
            {
                double max=Math.Max(R,Math.Max(G,B)),min=Math.Min(R,Math.Min(G,B)),d=max-min;
                if(d<1e-8)return 0;
                return ((max==R?(G-B)/d:max==G?(B-R)/d+2:(R-G)/d+4)*60+360)%360;
            }
        }
        public double Saturation
        {
            get{double hi=Math.Max(R,Math.Max(G,B)),lo=Math.Min(R,Math.Min(G,B));return hi-lo<1e-8?0:(hi-lo)/(1-Math.Abs(hi+lo-1));}
        }
        public double Luminance
        {
            get{static double L(double v)=>v<=.04045?v/12.92:Math.Pow((v+.055)/1.055,2.4);return .2126*L(R)+.7152*L(G)+.0722*L(B);}
        }
    }
    private static Rgb Hsl(double h,double s,double l)
    {
        h=((h%360)+360)%360;
        double c=(1-Math.Abs(2*l-1))*s,x=c*(1-Math.Abs(h/60%2-1)),m=l-c/2;
        var a=h switch{<60=>new Rgb(c,x,0),<120=>new Rgb(x,c,0),<180=>new Rgb(0,c,x),<240=>new Rgb(0,x,c),<300=>new Rgb(x,0,c),_=>new Rgb(c,0,x)};
        return new(a.R+m,a.G+m,a.B+m);
    }
    public static double Contrast(string first,string second)
    {
        double a=Rgb.Parse(first).Luminance,b=Rgb.Parse(second).Luminance;
        return (Math.Max(a,b)+.05)/(Math.Min(a,b)+.05);
    }
    public static Dictionary<string,string> Generate(string seed,string mode)
    {
        if(!ValidMode(mode))throw new ArgumentException("Unknown harmony mode.",nameof(mode));
        var rgb=Rgb.Parse(seed);double h=rgb.Hue,s=rgb.Saturation;
        // Neutral seeds remain neutral (no arbitrary red tint).
        double sat=s<.035?0:Math.Clamp(s,.30,.85);
        (double side,double other)=mode switch{"Complementary"=>(h+180,h+180),"Split complementary"=>(h+150,h+210),"Analogous"=>(h+30,h-30),"Triadic"=>(h+120,h+240),_=>(h,h)};
        string C(double hue,double saturation,double light)=>Hsl(hue,saturation,light).Hex();
        string text=C(h,sat*.18,.97),muted=C(h,sat*.22,.80);
        // Accent can also be the fill of an action button, so keep light text readable.
        string accent=seed.ToUpperInvariant();
        if(Contrast(text,accent)<4.5||Contrast(accent,C(h,sat*.45,.08))<3)
        {
            // Find the nearest lightness with both contrast constraints, with a
            // readable-text-first fallback if the two targets cannot coexist.
            double best=double.MaxValue;string chosen=C(h,sat,.35);
            for(int i=1;i<100;i++)
            {
                string candidate=C(h,sat,i/100d);
                if(Contrast(text,candidate)<4.5)continue;
                double score=Math.Abs(Rgb.Parse(candidate).Luminance-rgb.Luminance)+(Contrast(candidate,C(h,sat*.45,.08))<3?10:0);
                if(score<best){best=score;chosen=candidate;}
            }
            accent=chosen;
        }
        var colors=new Dictionary<string,string>
        {
            ["BgBrush"]=C(h,sat*.45,.08),["PanelBrush"]=C(h,sat*.48,.13),
            ["AccentBrush"]=accent,["TextBrush"]=text,["MutedBrush"]=muted,
            ["WarningBrush"]=C(40,.8,.72),["ControlBgBrush"]=C(h,sat*.38,.10),
            ["ControlBorderBrush"]=C(side,sat*.75,.55),["ButtonBgBrush"]=C(h,sat*.58,.18),
            ["SelectedBrush"]=C(side,sat*.54,.24),["TabSelectedBrush"]=C(other,sat*.55,.24),
            ["HoverBrush"]=C(h,sat*.62,.25),["AlternateBrush"]=C(h,sat*.42,.15),
            ["StatusBrush"]=C(h,sat*.45,.09),["TabIdleBrush"]=C(h,sat*.42,.12),
            ["SelectionHoverBrush"]=C(side,sat*.60,.28)
        };
        // Check the quantized RGB values, not unrounded HSL intermediates.
        foreach(string key in new[]{"BgBrush","PanelBrush","ControlBgBrush","ButtonBgBrush","SelectedBrush","TabSelectedBrush","HoverBrush","AlternateBrush","StatusBrush","TabIdleBrush","SelectionHoverBrush"})
        {
            var color=Rgb.Parse(colors[key]);
            while(Contrast(text,color.Hex())<4.5||Contrast(muted,color.Hex())<4.5)
                color=new(color.R*.96,color.G*.96,color.B*.96);
            colors[key]=color.Hex();
        }
        return colors;
    }
    public static void Regenerate(PersonalTheme theme)
    {
        theme.Colors=Generate(theme.HarmonySeed,theme.HarmonyMode);
    }
}
public sealed class ThemePalette
{
    public string Name {get;set;}="My palette";
    public bool AutoHarmony {get;set;}
    public string HarmonySeed {get;set;}="#F18BDA";
    public string HarmonyMode {get;set;}="Split complementary";
    public Dictionary<string,string> Colors {get;set;}=PersonalTheme.DefaultColors();
    public void Validate()
    {
        if(!PersonalTheme.ValidName(Name)||!PersonalTheme.ValidColor(HarmonySeed)||!ThemeHarmony.ValidMode(HarmonyMode)||Colors is null||
            Colors.Count!=PersonalTheme.DefaultColors().Count||Colors.Any(kv=>!PersonalTheme.DefaultColors().ContainsKey(kv.Key)||!PersonalTheme.ValidColor(kv.Value)))throw new InvalidDataException("Invalid palette.");
    }
    public static ThemePalette Capture(PersonalTheme theme,string name)=>new(){Name=name,AutoHarmony=theme.AutoHarmony,HarmonySeed=theme.HarmonySeed,HarmonyMode=theme.HarmonyMode,Colors=new(theme.Colors)};
    public void Apply(PersonalTheme theme)
    {
        Validate();theme.AutoHarmony=AutoHarmony;theme.HarmonySeed=HarmonySeed;theme.HarmonyMode=HarmonyMode;theme.Colors=new(Colors);
    }
}
