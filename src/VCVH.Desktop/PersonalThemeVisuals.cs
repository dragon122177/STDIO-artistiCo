using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VCVH.Core.Services;
using VCVH.Core.Imaging;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using SixLabors.ImageSharp.Formats.Png;

namespace VCVH.Desktop;

public sealed class PersonalThemeVisuals
{
    internal static string Root=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"VCVH","Appearance");
    internal static string LibraryPath=>Path.Combine(Root,"themes.json");
    internal static string Assets=>Path.Combine(Root,"theme-assets");
    private readonly Dictionary<string,BitmapSource> _images=new(StringComparer.Ordinal);
    public static Brush BrushOf(string hex)=>new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    public BitmapSource? Read(string? asset)
    {
        if(asset is null)return null;
        if(!PersonalTheme.ValidAsset(asset))throw new InvalidDataException("Invalid theme image reference.");
        if(_images.TryGetValue(asset,out var existing))return existing;
        string path=Path.Combine(Assets,asset);
        if(!File.Exists(path))return null;
        var info=SafeImage.Identify(path);
        if(info.Width>2560||info.Height>1440||(long)info.Width*info.Height>3_686_400)throw new InvalidDataException("Theme image exceeds size limit.");
        var bmp=new BitmapImage();bmp.BeginInit();bmp.CacheOption=BitmapCacheOption.OnLoad;
        using(var stream=File.OpenRead(path)){bmp.StreamSource=stream;bmp.EndInit();}
        bmp.Freeze();_images.Add(asset,bmp);return bmp;
    }
    public static string ImportImage(string source,bool background,bool trim=false,bool reinterpret=false)
    {
        var info=SafeImage.Identify(source);
        if(info.Width<=0||info.Height<=0||(long)info.Width*info.Height>32_000_000)throw new InvalidDataException("Choose an image up to 32 megapixels.");
        using var image=reinterpret?ImageReinterpretation.Load(source):SafeImage.Load<Rgba32>(source);
        if(image.Frames.Count!=1)throw new InvalidDataException("Use a static image.");
        int w=background?2560:512,h=background?1440:512;
        ThemeIconPreparation.Normalize(image,w,h,trim&&!background);
        return reinterpret?StoreReinterpreted(image):StorePng(image);
    }
    private static string StorePng(SixLabors.ImageSharp.Image<Rgba32> image)
    {
        Directory.CreateDirectory(Assets);
        string temp=Path.Combine(Assets,Guid.NewGuid().ToString("N")+".tmp");
        try
        {
            using(var stream=new FileStream(temp,FileMode.CreateNew))image.Save(stream,new PngEncoder());
            string name=InstalledModIntegrity.Hash(temp).ToLowerInvariant()+".png",dest=Path.Combine(Assets,name);
            if(!File.Exists(dest))File.Move(temp,dest,false);
            return name;
        }
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
    public static List<string> ImportSequence(string[] files,bool reinterpret=false)
    {
        if(files.Length is <2 or >24)throw new InvalidDataException("Select 2–24 PNG frames.");
        var result=new List<string>();int width=0,height=0;
        // Zero-padded names give explicit, deterministic playback order.
        foreach(string file in files.OrderBy(x=>Path.GetFileName(x),StringComparer.OrdinalIgnoreCase))
        {
            if(!Path.GetExtension(file).Equals(".png",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Use static PNG frames.");
            var info=SafeImage.Identify(file);
            if(info.Width<=0||info.Height<=0||(long)info.Width*info.Height>16_000_000)throw new InvalidDataException("Frames must be up to 16 megapixels.");
            if(width==0){width=info.Width;height=info.Height;}
            if(info.Width!=width||info.Height!=height)throw new InvalidDataException("All frames must share the same canvas dimensions.");
            using var image=reinterpret?ImageReinterpretation.Load(file):SafeImage.Load<Rgba32>(file);
            if(image.Frames.Count!=1)throw new InvalidDataException("Use separate static PNG frames, not APNG.");
            ThemeIconPreparation.Normalize(image,256,256,false);
            result.Add(reinterpret?StoreReinterpreted(image):StorePng(image));
        }
        return result;
    }
    // Use precisely the existing sleeve/card-box filter. This stage never resizes
    // or crops. Verify the encoded PNG before publishing a content-addressed file.
    private static string StoreReinterpreted(SixLabors.ImageSharp.Image<Rgba32> image)
    {
        UnifiedImageRestoration.ApplyFast(image);
        Directory.CreateDirectory(Assets);
        string temp=Path.Combine(Assets,Guid.NewGuid().ToString("N")+".png");
        try
        {
            ImageReinterpretation.SaveNewPng(image,temp);
            string name=InstalledModIntegrity.Hash(temp).ToLowerInvariant()+".png",dest=Path.Combine(Assets,name);
            if(!File.Exists(dest))File.Move(temp,dest,false);
            else if(!string.Equals(InstalledModIntegrity.Hash(dest),name[..64],StringComparison.OrdinalIgnoreCase))throw new IOException("Existing theme image hash mismatch.");
            return name;
        }
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
    public static bool HasClassicBackground=>File.Exists(Path.Combine(Root,"background.png"));
    public static (PersonalTheme Theme,int Processed) ReinterpretTheme(PersonalTheme source,IProgress<int>? progress=null)
    {
        var assets=ThemeImageReinterpretation.Assets(source);int done=0;
        // Check all inputs before starting. Missing/corrupt files abort the
        // operation; the saved library and original images stay untouched.
        foreach(string asset in assets)
        {
            string path=Path.Combine(Assets,asset);
            if(!File.Exists(path))throw new FileNotFoundException("Theme image missing.",path);
            if(!string.Equals(InstalledModIntegrity.Hash(path),asset[..64],StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Theme image hash mismatch: "+asset);
        }
        string legacy=Path.Combine(Root,"background.png");
        bool includeLegacy=source.UseLegacyBackground&&File.Exists(legacy);
        var result=ThemeImageReinterpretation.Rewrite(source,asset=>{
            using var image=ImageReinterpretation.Load(Path.Combine(Assets,asset));
            if(image.Width>2560||image.Height>1440)throw new InvalidDataException("Saved theme image exceeds size limit.");
            string next=StoreReinterpreted(image);progress?.Report(++done);return next;
        });
        if(includeLegacy)
        {
            using var image=ImageReinterpretation.Load(legacy);
            if(image.Width>2560||image.Height>1440)throw new InvalidDataException("Classic background exceeds size limit.");
            result.BackgroundImage=StoreReinterpreted(image);result.UseLegacyBackground=false;progress?.Report(++done);
        }
        result.Validate();return(result,done);
    }
    public sealed class Visual
    {
        public double Width {get;init;} public double Height {get;init;} public double IconWidth {get;init;} public double IconHeight {get;init;}
        public double OffsetX {get;init;} public double OffsetY {get;init;} public double FontSize {get;init;}
        public CornerRadius Radius {get;init;} public Thickness BorderWidth {get;init;}
        public Brush? Background {get;init;} public Brush? Border {get;init;} public Brush? Foreground {get;init;}
        public Brush? HoverBackground {get;init;} public Brush? SelectedBackground {get;init;} public Brush? Accent {get;init;}
        public BitmapSource? Normal {get;init;} public BitmapSource? Hover {get;init;} public BitmapSource? Selected {get;init;} public BitmapSource? Backdrop {get;init;}
        public Stretch Stretch {get;init;} public string Position {get;init;}="Right"; public string Label {get;init;}=""; public string Glyph {get;init;}="✦";
        public Visibility GlyphVisible {get;init;}
        public bool PopOut {get;init;}
        public string[] IdleFrames {get;init;}=[]; public string[] HoverFrames {get;init;}=[];
        public int IdleFps {get;init;}=8; public int HoverFps {get;init;}=12;
        public bool HoverLoop {get;init;} public bool ClickFeedback {get;init;}
        public bool HasSelectedArt {get;init;}
        public string FrameStyle {get;init;}="Clean";
        public ImageSource? StageNormal {get;init;} public ImageSource? StageHover {get;init;} public ImageSource? StageSelected {get;init;}
        public ImageSource? VectorIcon {get;init;} public Visibility VectorVisible {get;init;}
        public Brush? Shine {get;init;}
        public Brush? SoftBorder {get;init;}
        public Thickness FrameMargin {get;init;}
        public double OuterWidth {get;init;} public double OuterHeight {get;init;}
        public double PopX {get;init;} public double PopY {get;init;} public double PopHoverY {get;init;}
        public double PopHoverWidth {get;init;} public double PopHoverHeight {get;init;}
    }
    private static Color ParseColor(string hex)=>(Color)ColorConverter.ConvertFromString(hex);
    private static Brush Gradient(string hex)
    {
        var color=ParseColor(hex);
        byte Lift(byte v)=>(byte)Math.Min(255,v+20);
        var brush=new LinearGradientBrush(Color.FromRgb(Lift(color.R),Lift(color.G),Lift(color.B)),color,90);
        brush.Freeze();return brush;
    }
    public Visual For(PersonalTheme theme,string id,string defaultLabel)
    {
        var b=theme.Buttons[id] with {};Brush C(string key)=>BrushOf(theme.Colors[key]);
        double scale=Math.Min(b.IconZoom/100,Math.Min(240/b.IconWidth,180/b.IconHeight));b.IconWidth*=scale;b.IconHeight*=scale;
        var normal=Read(b.Normal??b.IdleFrames.FirstOrDefault()??b.HoverFrames.FirstOrDefault());var hover=Read(b.Hover??b.HoverFrames.FirstOrDefault());var selected=Read(b.Selected);
        bool pop=b.PopOut&&normal is not null;
        var geometry=ThemePopOutLayout.Calculate(b,pop);
        var frame=b.FrameStyle=="Inherit"?(theme.DecorativeChrome?"Idol":"Clean"):b.FrameStyle;
        string baseColor=b.Background??theme.Colors["ButtonBgBrush"],border=b.Border??theme.Colors["AccentBrush"];
        var soft=ParseColor(border);
        string stageAccent=theme.StageAccentFor(id);
        bool stage=PersonalTheme.IsStageFrame(frame);
        return new Visual{Width=b.Width,Height=b.Height,IconWidth=b.IconWidth,IconHeight=b.IconHeight,OffsetX=b.OffsetX,OffsetY=b.OffsetY,
            IdleFrames=theme.AnimateIcons?b.IdleFrames.ToArray():[],HoverFrames=theme.AnimateIcons?b.HoverFrames.ToArray():[],IdleFps=b.IdleFps,HoverFps=b.HoverFps,HoverLoop=b.HoverLoop,ClickFeedback=b.ClickFeedback,HasSelectedArt=selected is not null,
            FrameStyle=stage?"Stage":frame,StageNormal=stage?StageArtwork.Frame(baseColor,stageAccent,0,b.BorderWidth,frame):null,
            StageHover=stage?StageArtwork.Frame(b.Background??theme.Colors["HoverBrush"],stageAccent,1,b.BorderWidth,frame):null,
            StageSelected=stage?StageArtwork.Frame(b.Background??theme.Colors["TabSelectedBrush"],stageAccent,2,b.BorderWidth,frame):null,
            VectorIcon=stage?StageArtwork.Icon(id,stageAccent):null,
            VectorVisible=stage&&normal is null?Visibility.Visible:Visibility.Collapsed,
            Shine=Gradient(baseColor),SoftBorder=new SolidColorBrush(Color.FromArgb(90,soft.R,soft.G,soft.B)),
            PopOut=pop,FrameMargin=new(geometry.Left,geometry.Top,geometry.Right,geometry.Bottom),
            OuterWidth=b.Width+geometry.Left+geometry.Right,OuterHeight=b.Height+geometry.Top+geometry.Bottom,
            PopX=geometry.ImageX,PopY=geometry.ImageY,PopHoverY=geometry.HoverY,PopHoverWidth=geometry.HoverWidth,PopHoverHeight=geometry.HoverHeight,
            FontSize=b.FontSize,Radius=new(b.Radius),BorderWidth=new(b.BorderWidth),Background=b.Background is null?C("ButtonBgBrush"):BrushOf(b.Background),
            Border=b.Border is null?C("ControlBorderBrush"):BrushOf(b.Border),Foreground=b.Foreground is null?C("TextBrush"):BrushOf(b.Foreground),
            Accent=stage?BrushOf(stageAccent):frame=="Clean"?C("AccentBrush"):BrushOf(b.Border??theme.Colors["ControlBorderBrush"]),HoverBackground=C("HoverBrush"),SelectedBackground=C("TabSelectedBrush"),
            Normal=normal,Hover=hover??normal,Selected=selected??normal,Backdrop=Read(b.Backdrop),
            GlyphVisible=normal is null&&!stage?Visibility.Visible:Visibility.Collapsed,
            Position=b.TextPosition,Label=string.IsNullOrWhiteSpace(b.Label)?defaultLabel:b.Label,
            Stretch=b.Fit=="Stretch"?Stretch.Fill:b.Fit=="Fill"?Stretch.UniformToFill:Stretch.Uniform,
            Glyph=id switch{"CardArtTab"=>"▣","OverFrameTab"=>"✦","CutinTab"=>"▶","AccessoriesTab"=>"◇","BackgroundTab"=>"▧","WallpapersTab"=>"▨","CardSymbolsTab"=>"★","DatabaseTab"=>"▤","ToolsTab"=>"⚒","ImportExportTab"=>"⇄","OptionsTab"=>"⚙",_=>"ⓘ"}};
    }
    private static ControlTemplate? _buttonTemplate,_navigationTemplate;
    public static ControlTemplate ButtonTemplate=>_buttonTemplate??=(ControlTemplate)XamlReader.Parse("""
<ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="TabItem">
 <Grid Background="Transparent" Width="{Binding Tag.OuterWidth,RelativeSource={RelativeSource TemplatedParent}}" Height="{Binding Tag.OuterHeight,RelativeSource={RelativeSource TemplatedParent}}" Margin="3" ClipToBounds="True">
 <Border x:Name="Frame" Width="{Binding Tag.Width,RelativeSource={RelativeSource TemplatedParent}}" Height="{Binding Tag.Height,RelativeSource={RelativeSource TemplatedParent}}" Background="{Binding Tag.Background,RelativeSource={RelativeSource TemplatedParent}}" BorderBrush="{Binding Tag.Border,RelativeSource={RelativeSource TemplatedParent}}" BorderThickness="{Binding Tag.BorderWidth,RelativeSource={RelativeSource TemplatedParent}}" CornerRadius="{Binding Tag.Radius,RelativeSource={RelativeSource TemplatedParent}}" Margin="{Binding Tag.FrameMargin,RelativeSource={RelativeSource TemplatedParent}}" ClipToBounds="True" SnapsToDevicePixels="True">
  <Grid ClipToBounds="True">
   <Image x:Name="StageArt" Visibility="Collapsed" Source="{Binding Tag.StageNormal,RelativeSource={RelativeSource TemplatedParent}}" Stretch="Fill" IsHitTestVisible="False"/>
   <Image x:Name="BackdropArt" Source="{Binding Tag.Backdrop,RelativeSource={RelativeSource TemplatedParent}}" Stretch="UniformToFill" IsHitTestVisible="False"/>
   <Grid x:Name="Ornaments" Visibility="Collapsed" IsHitTestVisible="False" ClipToBounds="True">
    <Border Margin="2" CornerRadius="{Binding Tag.Radius,RelativeSource={RelativeSource TemplatedParent}}" BorderThickness="2" BorderBrush="{Binding Tag.SoftBorder,RelativeSource={RelativeSource TemplatedParent}}"/>
    <Path x:Name="IdolCorners" Visibility="Collapsed" Data="M0,13 L13,0 34,0 M0,18 L8,18 18,8 M100,37 L87,50 66,50 M100,32 L92,32 82,42" Stretch="Fill" Stroke="{Binding Tag.Accent,RelativeSource={RelativeSource TemplatedParent}}" StrokeThickness="1.3" Margin="3"/>
    <Path x:Name="CircuitCorners" Visibility="Collapsed" Data="M0,16 L0,5 5,0 28,0 M4,23 L4,10 11,3 22,3 M100,34 L100,45 95,50 72,50 M96,27 L96,40 89,47 78,47" Stretch="Fill" Stroke="{Binding Tag.Accent,RelativeSource={RelativeSource TemplatedParent}}" StrokeThickness="1.3" Margin="4"/>
    <Path x:Name="StarCorners" Visibility="Collapsed" Data="M0,10 L10,10 14,0 18,10 28,10 20,16 23,24 14,19 5,24 8,16 Z M80,35 L87,35 90,28 93,35 100,35 94,40 96,47 90,43 84,47 86,40 Z" Stretch="Fill" Fill="{Binding Tag.SoftBorder,RelativeSource={RelativeSource TemplatedParent}}" Margin="4"/>
    <Path x:Name="ShineStripe" Data="M0,5 L5,0 11,0 6,5Z M9,5 L14,0 20,0 15,5Z M18,5 L23,0 29,0 24,5Z" Width="32" Height="6" Stretch="Fill" Fill="{Binding Tag.Accent,RelativeSource={RelativeSource TemplatedParent}}" Opacity=".7" HorizontalAlignment="Right" VerticalAlignment="Bottom" Margin="0,0,13,5"/>
   </Grid>
   <Grid x:Name="Layout" Margin="5" ClipToBounds="True">
    <Grid.ColumnDefinitions><ColumnDefinition x:Name="IconColumn" Width="Auto"/><ColumnDefinition x:Name="TextColumn" Width="*"/></Grid.ColumnDefinitions>
    <Grid.RowDefinitions><RowDefinition x:Name="IconRow" Height="*"/><RowDefinition x:Name="TextRow" Height="0"/></Grid.RowDefinitions>
    <Grid x:Name="Art" Width="{Binding Tag.IconWidth,RelativeSource={RelativeSource TemplatedParent}}" Height="{Binding Tag.IconHeight,RelativeSource={RelativeSource TemplatedParent}}" HorizontalAlignment="Center" VerticalAlignment="Center" ClipToBounds="True">
     <Grid.RenderTransform><TranslateTransform X="{Binding Tag.OffsetX,RelativeSource={RelativeSource TemplatedParent}}" Y="{Binding Tag.OffsetY,RelativeSource={RelativeSource TemplatedParent}}"/></Grid.RenderTransform>
     <TextBlock x:Name="Glyph" Text="{Binding Tag.Glyph,RelativeSource={RelativeSource TemplatedParent}}" Visibility="{Binding Tag.GlyphVisible,RelativeSource={RelativeSource TemplatedParent}}" Foreground="{Binding Tag.Accent,RelativeSource={RelativeSource TemplatedParent}}" FontSize="26" HorizontalAlignment="Center" VerticalAlignment="Center"/>
     <Image Source="{Binding Tag.VectorIcon,RelativeSource={RelativeSource TemplatedParent}}" Visibility="{Binding Tag.VectorVisible,RelativeSource={RelativeSource TemplatedParent}}" Stretch="Uniform" Margin="3"/>
     <Image x:Name="Icon" Source="{Binding Tag.Normal,RelativeSource={RelativeSource TemplatedParent}}" Stretch="{Binding Tag.Stretch,RelativeSource={RelativeSource TemplatedParent}}"/>
     <Image x:Name="AnimatedIcon" Visibility="Collapsed" IsHitTestVisible="False" Stretch="{Binding Tag.Stretch,RelativeSource={RelativeSource TemplatedParent}}"/>
    </Grid>
    <TextBlock x:Name="Label" Grid.Column="1" Text="{Binding Tag.Label,RelativeSource={RelativeSource TemplatedParent}}" Foreground="{Binding Tag.Foreground,RelativeSource={RelativeSource TemplatedParent}}" FontSize="{Binding Tag.FontSize,RelativeSource={RelativeSource TemplatedParent}}" FontWeight="SemiBold" HorizontalAlignment="Center" VerticalAlignment="Center" TextWrapping="Wrap" TextAlignment="Center" Margin="3" TextTrimming="CharacterEllipsis"/>
   </Grid>
   <Border x:Name="SelectedLine" BorderThickness="0,0,0,3" BorderBrush="{Binding Tag.Accent,RelativeSource={RelativeSource TemplatedParent}}" Visibility="Collapsed" IsHitTestVisible="False"/>
  </Grid>
 </Border>
 <Canvas x:Name="PopLayer" Visibility="Collapsed" IsHitTestVisible="False">
  <Image x:Name="PopIcon" Canvas.Left="{Binding Tag.PopX,RelativeSource={RelativeSource TemplatedParent}}" Canvas.Top="{Binding Tag.PopY,RelativeSource={RelativeSource TemplatedParent}}" Width="{Binding Tag.IconWidth,RelativeSource={RelativeSource TemplatedParent}}" Height="{Binding Tag.IconHeight,RelativeSource={RelativeSource TemplatedParent}}" Source="{Binding Tag.Normal,RelativeSource={RelativeSource TemplatedParent}}" Stretch="{Binding Tag.Stretch,RelativeSource={RelativeSource TemplatedParent}}"/>
  <Image x:Name="AnimatedPopIcon" Visibility="Collapsed" IsHitTestVisible="False" Canvas.Left="{Binding (Canvas.Left),ElementName=PopIcon}" Canvas.Top="{Binding (Canvas.Top),ElementName=PopIcon}" Width="{Binding Width,ElementName=PopIcon}" Height="{Binding Height,ElementName=PopIcon}" Stretch="{Binding Tag.Stretch,RelativeSource={RelativeSource TemplatedParent}}"/>
 </Canvas>
 </Grid>
 <ControlTemplate.Triggers>
  <DataTrigger Binding="{Binding Tag.FrameStyle,RelativeSource={RelativeSource TemplatedParent}}" Value="Idol">
   <Setter TargetName="Ornaments" Property="Visibility" Value="Visible"/>
   <Setter TargetName="IdolCorners" Property="Visibility" Value="Visible"/>
   <Setter TargetName="Frame" Property="Background" Value="{Binding Tag.Shine,RelativeSource={RelativeSource TemplatedParent}}"/>
  </DataTrigger>
  <DataTrigger Binding="{Binding Tag.FrameStyle,RelativeSource={RelativeSource TemplatedParent}}" Value="Circuit">
   <Setter TargetName="Ornaments" Property="Visibility" Value="Visible"/>
   <Setter TargetName="CircuitCorners" Property="Visibility" Value="Visible"/>
   <Setter TargetName="Frame" Property="Background" Value="{Binding Tag.Shine,RelativeSource={RelativeSource TemplatedParent}}"/>
  </DataTrigger>
  <DataTrigger Binding="{Binding Tag.FrameStyle,RelativeSource={RelativeSource TemplatedParent}}" Value="Star">
   <Setter TargetName="Ornaments" Property="Visibility" Value="Visible"/>
   <Setter TargetName="StarCorners" Property="Visibility" Value="Visible"/>
   <Setter TargetName="Frame" Property="Background" Value="{Binding Tag.Shine,RelativeSource={RelativeSource TemplatedParent}}"/>
  </DataTrigger>
  <DataTrigger Binding="{Binding Tag.PopOut,RelativeSource={RelativeSource TemplatedParent}}" Value="True">
   <Setter TargetName="Art" Property="Visibility" Value="Hidden"/>
   <Setter TargetName="PopLayer" Property="Visibility" Value="Visible"/>
  </DataTrigger>
  <DataTrigger Binding="{Binding Tag.Position,RelativeSource={RelativeSource TemplatedParent}}" Value="Below">
   <Setter TargetName="IconColumn" Property="Width" Value="*"/><Setter TargetName="TextColumn" Property="Width" Value="0"/>
   <Setter TargetName="IconRow" Property="Height" Value="*"/><Setter TargetName="TextRow" Property="Height" Value="Auto"/>
   <Setter TargetName="Label" Property="Grid.Column" Value="0"/><Setter TargetName="Label" Property="Grid.Row" Value="1"/>
  </DataTrigger>
  <DataTrigger Binding="{Binding Tag.Position,RelativeSource={RelativeSource TemplatedParent}}" Value="Overlay">
   <Setter TargetName="IconColumn" Property="Width" Value="*"/><Setter TargetName="TextColumn" Property="Width" Value="0"/>
   <Setter TargetName="Label" Property="Grid.Column" Value="0"/><Setter TargetName="Label" Property="VerticalAlignment" Value="Bottom"/>
   <Setter TargetName="Label" Property="Background" Value="#A0000000"/>
  </DataTrigger>
  <DataTrigger Binding="{Binding Tag.Position,RelativeSource={RelativeSource TemplatedParent}}" Value="Hidden">
   <Setter TargetName="IconColumn" Property="Width" Value="*"/><Setter TargetName="TextColumn" Property="Width" Value="0"/><Setter TargetName="Label" Property="Visibility" Value="Collapsed"/>
  </DataTrigger>
  <Trigger Property="IsSelected" Value="True"><Setter TargetName="Frame" Property="Background" Value="{Binding Tag.SelectedBackground,RelativeSource={RelativeSource TemplatedParent}}"/><Setter TargetName="Frame" Property="BorderBrush" Value="{Binding Tag.Accent,RelativeSource={RelativeSource TemplatedParent}}"/><Setter TargetName="Icon" Property="Source" Value="{Binding Tag.Selected,RelativeSource={RelativeSource TemplatedParent}}"/><Setter TargetName="SelectedLine" Property="Visibility" Value="Visible"/><Setter TargetName="PopIcon" Property="Source" Value="{Binding Tag.Selected,RelativeSource={RelativeSource TemplatedParent}}"/></Trigger>
  <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="ShineStripe" Property="Opacity" Value="1"/><Setter TargetName="Frame" Property="Background" Value="{Binding Tag.HoverBackground,RelativeSource={RelativeSource TemplatedParent}}"/><Setter TargetName="Frame" Property="BorderBrush" Value="{Binding Tag.Accent,RelativeSource={RelativeSource TemplatedParent}}"/><Setter TargetName="Icon" Property="Source" Value="{Binding Tag.Hover,RelativeSource={RelativeSource TemplatedParent}}"/><Setter TargetName="PopIcon" Property="Source" Value="{Binding Tag.Hover,RelativeSource={RelativeSource TemplatedParent}}"/><Setter TargetName="PopIcon" Property="Width" Value="{Binding Tag.PopHoverWidth,RelativeSource={RelativeSource TemplatedParent}}"/><Setter TargetName="PopIcon" Property="Height" Value="{Binding Tag.PopHoverHeight,RelativeSource={RelativeSource TemplatedParent}}"/><Setter TargetName="PopIcon" Property="Canvas.Top" Value="{Binding Tag.PopHoverY,RelativeSource={RelativeSource TemplatedParent}}"/></Trigger>
  <DataTrigger Binding="{Binding Tag.FrameStyle,RelativeSource={RelativeSource TemplatedParent}}" Value="Stage">
   <Setter TargetName="StageArt" Property="Visibility" Value="Visible"/>
   <Setter TargetName="Frame" Property="Background" Value="Transparent"/>
   <Setter TargetName="Frame" Property="BorderThickness" Value="0"/>
   <Setter TargetName="BackdropArt" Property="Margin" Value="12,8,18,8"/>
   <Setter TargetName="Layout" Property="Margin" Value="12,7,15,7"/>
   <Setter TargetName="Label" Property="FontStyle" Value="Italic"/>
   <Setter TargetName="Label" Property="FontWeight" Value="Bold"/>
   <Setter TargetName="SelectedLine" Property="Visibility" Value="Collapsed"/>
  </DataTrigger>
  <MultiDataTrigger>
   <MultiDataTrigger.Conditions>
    <Condition Binding="{Binding Tag.FrameStyle,RelativeSource={RelativeSource TemplatedParent}}" Value="Stage"/>
    <Condition Binding="{Binding IsSelected,RelativeSource={RelativeSource TemplatedParent}}" Value="True"/>
   </MultiDataTrigger.Conditions>
   <Setter TargetName="StageArt" Property="Source" Value="{Binding Tag.StageSelected,RelativeSource={RelativeSource TemplatedParent}}"/>
  </MultiDataTrigger>
  <MultiDataTrigger>
   <MultiDataTrigger.Conditions>
    <Condition Binding="{Binding Tag.FrameStyle,RelativeSource={RelativeSource TemplatedParent}}" Value="Stage"/>
    <Condition Binding="{Binding IsMouseOver,RelativeSource={RelativeSource TemplatedParent}}" Value="True"/>
   </MultiDataTrigger.Conditions>
   <Setter TargetName="StageArt" Property="Source" Value="{Binding Tag.StageHover,RelativeSource={RelativeSource TemplatedParent}}"/>
  </MultiDataTrigger>
  <Trigger Property="IsEnabled" Value="False"><Setter TargetName="Frame" Property="Opacity" Value=".5"/><Setter TargetName="PopLayer" Property="Opacity" Value=".5"/></Trigger>
 </ControlTemplate.Triggers>
</ControlTemplate>
""");
    public static ControlTemplate NavigationTemplate=>_navigationTemplate??=(ControlTemplate)XamlReader.Parse("""
<ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="TabControl">
 <DockPanel KeyboardNavigation.TabNavigation="Local">
  <ScrollViewer x:Name="NavigationScroll" DockPanel.Dock="{TemplateBinding TabStripPlacement}" Background="{DynamicResource ThemeRailBrush}" BorderBrush="{DynamicResource ThemePanelOutlineBrush}" BorderThickness="{DynamicResource ThemeRailStroke}" HorizontalScrollBarVisibility="Auto" VerticalScrollBarVisibility="Auto" Focusable="False" MaxHeight="300">
   <StackPanel x:Name="HeaderPanel" IsItemsHost="True" Orientation="Horizontal" KeyboardNavigation.DirectionalNavigation="Cycle"/>
  </ScrollViewer>
  <Border Background="{TemplateBinding Background}" BorderBrush="{DynamicResource ThemePanelOutlineBrush}" BorderThickness="1" CornerRadius="{DynamicResource ThemePanelRadius}" Padding="{TemplateBinding Padding}">
   <ContentPresenter x:Name="PART_SelectedContentHost" ContentSource="SelectedContent"/>
  </Border>
 </DockPanel>
 <ControlTemplate.Triggers>
  <Trigger Property="TabStripPlacement" Value="Left">
   <Setter TargetName="HeaderPanel" Property="Orientation" Value="Vertical"/>
   <Setter TargetName="NavigationScroll" Property="HorizontalScrollBarVisibility" Value="Auto"/>
   <Setter TargetName="NavigationScroll" Property="VerticalScrollBarVisibility" Value="Auto"/>
   <Setter TargetName="NavigationScroll" Property="MaxHeight" Value="Infinity"/>
   <Setter TargetName="NavigationScroll" Property="MaxWidth" Value="350"/>
  </Trigger>
 </ControlTemplate.Triggers>
</ControlTemplate>
""");
}
