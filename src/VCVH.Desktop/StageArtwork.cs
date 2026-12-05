using System.Windows;
using System.Windows.Media;

namespace VCVH.Desktop;
internal static class StageArtwork
{
    private static Color ColorOf(string s)=>(Color)ColorConverter.ConvertFromString(s);
    private static SolidColorBrush Solid(Color c)=>new(c);
    private static SolidColorBrush Alpha(Color c,byte a)=>new(Color.FromArgb(a,c.R,c.G,c.B));
    private static Color Mix(Color a,Color b,double t)=>Color.FromRgb((byte)(a.R+(b.R-a.R)*t),(byte)(a.G+(b.G-a.G)*t),(byte)(a.B+(b.B-a.B)*t));
    private static void Shape(DrawingContext d,string path,Brush? fill,Brush? stroke=null,double thickness=1)
        =>d.DrawGeometry(fill,stroke is null?null:new Pen(stroke,thickness),Geometry.Parse(path));
    public static DrawingImage Frame(string background,string accent,int state,double stroke=1.8,string variant="Stage")
    {
        var a=ColorOf(accent);var b=ColorOf(background);var pale=Mix(a,Colors.White,.64);
        var drawing=new DrawingGroup();
        using(var d=drawing.Open())
        {
            d.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,220,64));
            const string outline="M 8,15 L 19,5 192,5 214,27 214,38 194,58 16,58 5,46 5,20 Z";
            if(stroke>0){Shape(d,outline,null,Alpha(a,(byte)(state==0?28:65)),Math.Min(8,stroke+6));
            Shape(d,outline,null,Alpha(a,(byte)(state==0?100:150)),Math.Min(6,stroke+2));}
            var gradient=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(.4,1)};
            gradient.GradientStops.Add(new GradientStop(Mix(b,a,state==0?.18:.32),0));
            gradient.GradientStops.Add(new GradientStop(b,.48));
            gradient.GradientStops.Add(new GradientStop(Mix(b,Colors.Black,.32),1));
            Shape(d,outline,gradient,stroke>0?Solid(a):null,stroke);
            Shape(d,"M 13,21 L 24,10 189,10 208,29 208,36 191,53 20,53 11,43 Z",null,Alpha(pale,115),.9);
            Shape(d,"M 9,17 L 19,7 67,7 M 155,7 L 191,7 211,27 M 212,39 L 194,57 153,57 M 16,56 L 7,46",null,Solid(pale),2);
            Shape(d,"M 16,15 L 24,11 49,11 44,15 Z M 160,52 L 167,48 187,48 181,52 Z",Alpha(pale,180));
            Shape(d,"M 151,56 L 157,50 162,50 156,56 Z M 162,56 L 168,50 173,50 167,56 Z M 173,56 L 179,50 184,50 178,56 Z",Solid(a));
            Shape(d,"M 194,8 L 196,14 202,16 196,18 194,24 192,18 186,16 192,14 Z M 207,43 L 208,47 212,48 208,49 207,53 206,49 202,48 206,47 Z",Solid(pale));
            Shape(d,"M 4,24 L 9,21 9,31 4,35 Z M 210,29 L 217,32 210,35 Z",Solid(a));
            if(variant=="Stage Ribbon")
            {
                Shape(d,"M 16,6 L 4,3 7,15 17,12 Z M 16,6 L 30,0 28,13 17,12 Z M 16,12 L 10,25 18,20 24,24 19,12 Z",Solid(Mix(a,b,.3)),Solid(pale),1);
                Shape(d,"M 188,53 L 201,48 216,50 208,57 216,62 195,60 Z",Alpha(a,185),Solid(pale),.8);
            }
            else if(variant=="Stage Circuit")
            {
                Shape(d,"M 8,18 H 30 L 40,8 H 64 M 152,55 H 173 L 185,43 H 211 M 7,36 H 15 V 48 H 32",null,Solid(pale),1.4);
                foreach(var q in new[]{new Point(30,18),new Point(64,8),new Point(185,43),new Point(32,48)})d.DrawEllipse(Solid(a),new Pen(Solid(pale),.6),q,2.4,2.4);
            }
            else if(variant=="Stage Crown")
            {
                Shape(d,"M 91,8 L 86,0 97,4 104,0 111,4 122,0 117,8 Z M 92,10 H 116 V 12 H 92 Z",Solid(Mix(a,Colors.White,.35)),Solid(pale),.7);
                Shape(d,"M 13,21 Q 24,7 41,11 M 179,53 Q 198,56 208,42",null,Solid(pale),1.6);
            }
            if(state==2)Shape(d,"M 12,24 L 18,28 12,32 Z M 200,29 L 205,32 200,35 Z",Solid(pale));
        }
        drawing.Freeze();var img=new DrawingImage(drawing);img.Freeze();return img;
    }
    // Shared chrome brushes are separate from the original solid palette brushes,
    // so existing code which expects a SolidColorBrush keeps working.
    public static void ApplyChrome(ResourceDictionary resources,VCVH.Core.Services.PersonalTheme? theme)
    {
        var colors=theme?.Colors??VCVH.Core.Services.PersonalTheme.DefaultColors();
        bool stage=theme?.StageChrome==true&&theme.DecorativeChrome;
        Color panel=ColorOf(colors["PanelBrush"]),bg=ColorOf(colors["BgBrush"]),a=ColorOf(colors["AccentBrush"]),b=ColorOf(colors["ControlBorderBrush"]);
        Brush Frozen(Brush brush){brush.Freeze();return brush;}
        Brush Grad(Color first,Color second,double angle)=>Frozen(new LinearGradientBrush(first,second,angle));
        resources["StageChromeVisibility"]=stage?Visibility.Visible:Visibility.Collapsed;
        resources["ThemeSurfaceBrush"]=stage?Grad(Mix(panel,a,.06),panel,90):Frozen(Solid(panel));
        resources["ThemeRailBrush"]=stage?Grad(Mix(bg,panel,.5),bg,90):Brushes.Transparent;
        resources["ThemePanelOutlineBrush"]=stage?Grad(Mix(a,Colors.White,.16),b,28):Frozen(Solid(b));
        resources["ThemeRailStroke"]=new Thickness(stage?1:0);
        resources["StageHeaderArtwork"]=stage?Header(a,b):null;
    }
    private static DrawingImage Header(Color a,Color b)
    {
        var dgroup=new DrawingGroup();
        using(var d=dgroup.Open())
        {
            d.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,300,60));
            Shape(d,"M 0,56 L 44,12 65,12 24,56 Z M 20,56 L 76,0 93,0 39,56 Z M 234,60 L 285,9 298,9 247,60 Z",Alpha(a,35));
            Shape(d,"M 0,58 H 120 L 135,43 H 204 L 218,29 H 297 M 58,3 H 143 L 154,14 H 205",null,Alpha(b,180),1.5);
            double[] heights=[9,21,14,31,42,24,36,17,28,12,20,32,46,24,12];
            for(int i=0;i<heights.Length;i++){var h=heights[i];var brush=Alpha(Mix(a,b,i/14d),165);d.DrawRectangle(brush,null,new Rect(92+i*9,52-h,5,h));}
            Shape(d,"M 42,10 L 45,19 54,22 45,25 42,34 39,25 30,22 39,19 Z M 266,0 L 269,9 278,12 269,15 266,24 263,15 254,12 263,9 Z M 235,17 L 237,22 242,24 237,26 235,31 233,26 228,24 233,22 Z",Solid(Mix(a,Colors.White,.55)));
            Shape(d,"M 8,8 L 24,13 26,24 10,20 Z M 26,13 L 43,8 40,20 27,24 Z M 25,24 L 18,39 29,33 38,39 30,24 Z",Alpha(b,150),Solid(Mix(b,Colors.White,.3)),.8);
        }
        dgroup.Freeze();var image=new DrawingImage(dgroup);image.Freeze();return image;
    }
    public static DrawingImage Icon(string id,string accent)
    {
        string path=id switch
        {
            "CardArtTab"=>"M9,7 L25,4 29,29 13,32 Z M4,12 L9,7 13,32 8,34 Z M15,12 L23,11 25,24 17,25 Z",
            "OverFrameTab"=>"M7,7 H29 V29 H7 Z M3,3 H16 M3,3 V16 M33,33 H20 M33,33 V20 M18,10 L20,16 26,18 20,20 18,26 16,20 10,18 16,16 Z",
            "CutinTab"=>"M5,8 H31 V28 H5 Z M14,12 L25,18 14,24 Z",
            "AccessoriesTab"=>"M4,11 L18,4 32,11 18,18 Z M4,11 V25 L18,32 32,25 V11 M18,18 V32",
            "BackgroundTab"=>"M4,6 H32 V30 H4 Z M6,25 L15,15 22,22 28,14 32,20",
            "WallpapersTab"=>"M4,10 H28 V32 H4 Z M8,6 H32 V28 M6,27 L13,18 19,23 26,15",
            "CardSymbolsTab"=>"M18,3 L22,12 32,13 25,21 27,31 18,26 9,31 11,21 4,13 14,12 Z",
            "DatabaseTab"=>"M5,10 A13,6 0 1 0 31,10 A13,6 0 1 0 5,10 M5,10 V26 A13,6 0 0 0 31,26 V10 M5,18 A13,6 0 0 0 31,18",
            "ToolsTab"=>"M6,30 L22,14 M18,9 L23,4 30,6 25,11 30,16 32,12 32,20 25,22 11,34 Z",
            "ImportExportTab"=>"M5,12 H29 L23,6 M29,12 L23,18 M31,24 H7 L13,18 M7,24 L13,30",
            "OptionsTab"=>"M18,3 L21,8 27,7 28,13 33,16 30,22 31,28 25,29 21,34 16,31 10,32 8,26 3,22 6,16 5,10 11,9 15,4 Z M18,12 A6,6 0 1 0 18,24 A6,6 0 1 0 18,12",
            _=>"M18,4 A14,14 0 1 0 18,32 A14,14 0 1 0 18,4 M18,15 V26 M18,9 V11"
        };
        var a=ColorOf(accent);var drawing=new DrawingGroup();
        using(var d=drawing.Open())
        {
            d.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,36,36));
            Shape(d,path,Alpha(a,45),Alpha(a,65),4);
            Shape(d,path,Alpha(a,65),Solid(Mix(a,Colors.White,.48)),1.5);
        }
        drawing.Freeze();var img=new DrawingImage(drawing);img.Freeze();return img;
    }
}
