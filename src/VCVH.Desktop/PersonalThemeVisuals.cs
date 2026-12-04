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
    public static string ImportImage(string source,bool background)
    {
        var info=SafeImage.Identify(source);
        if(info.Width<=0||info.Height<=0||(long)info.Width*info.Height>32_000_000)throw new InvalidDataException("Choose an image up to 32 megapixels.");
        using var image=SafeImage.Load<Rgba32>(source);
        if(image.Frames.Count!=1)throw new InvalidDataException("Use a static image.");
        int w=background?2560:512,h=background?1440:512;
        if(image.Width>w||image.Height>h)image.Mutate(x=>x.Resize(new SixLabors.ImageSharp.Processing.ResizeOptions
        {Size=new SixLabors.ImageSharp.Size(w,h),Mode=SixLabors.ImageSharp.Processing.ResizeMode.Max}));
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
        public Thickness FrameMargin {get;init;}
        public double OuterWidth {get;init;} public double OuterHeight {get;init;}
        public double PopX {get;init;} public double PopY {get;init;} public double PopHoverY {get;init;}
        public double PopHoverWidth {get;init;} public double PopHoverHeight {get;init;}
    }
    public Visual For(PersonalTheme theme,string id,string defaultLabel)
    {
        var b=theme.Buttons[id];Brush C(string key)=>BrushOf(theme.Colors[key]);
        var normal=Read(b.Normal);var hover=Read(b.Hover);var selected=Read(b.Selected);
        bool pop=b.PopOut&&normal is not null;
        var geometry=ThemePopOutLayout.Calculate(b,pop);
        return new Visual{Width=b.Width,Height=b.Height,IconWidth=b.IconWidth,IconHeight=b.IconHeight,OffsetX=b.OffsetX,OffsetY=b.OffsetY,
            PopOut=pop,FrameMargin=new(geometry.Left,geometry.Top,geometry.Right,geometry.Bottom),
            OuterWidth=b.Width+geometry.Left+geometry.Right,OuterHeight=b.Height+geometry.Top+geometry.Bottom,
            PopX=geometry.ImageX,PopY=geometry.ImageY,PopHoverY=geometry.HoverY,PopHoverWidth=geometry.HoverWidth,PopHoverHeight=geometry.HoverHeight,
            FontSize=b.FontSize,Radius=new(b.Radius),BorderWidth=new(b.BorderWidth),Background=b.Background is null?C("ButtonBgBrush"):BrushOf(b.Background),
            Border=b.Border is null?C("ControlBorderBrush"):BrushOf(b.Border),Foreground=b.Foreground is null?C("TextBrush"):BrushOf(b.Foreground),
            Accent=C("AccentBrush"),HoverBackground=C("HoverBrush"),SelectedBackground=C("TabSelectedBrush"),
            Normal=normal,Hover=hover??normal,Selected=selected??normal,Backdrop=Read(b.Backdrop),
            GlyphVisible=normal is null?Visibility.Visible:Visibility.Collapsed,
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
   <Image Source="{Binding Tag.Backdrop,RelativeSource={RelativeSource TemplatedParent}}" Stretch="UniformToFill" IsHitTestVisible="False"/>
   <Grid x:Name="Layout" Margin="4" ClipToBounds="True">
    <Grid.ColumnDefinitions><ColumnDefinition x:Name="IconColumn" Width="Auto"/><ColumnDefinition x:Name="TextColumn" Width="*"/></Grid.ColumnDefinitions>
    <Grid.RowDefinitions><RowDefinition x:Name="IconRow" Height="*"/><RowDefinition x:Name="TextRow" Height="0"/></Grid.RowDefinitions>
    <Grid x:Name="Art" Width="{Binding Tag.IconWidth,RelativeSource={RelativeSource TemplatedParent}}" Height="{Binding Tag.IconHeight,RelativeSource={RelativeSource TemplatedParent}}" HorizontalAlignment="Center" VerticalAlignment="Center" ClipToBounds="True">
     <Grid.RenderTransform><TranslateTransform X="{Binding Tag.OffsetX,RelativeSource={RelativeSource TemplatedParent}}" Y="{Binding Tag.OffsetY,RelativeSource={RelativeSource TemplatedParent}}"/></Grid.RenderTransform>
     <TextBlock x:Name="Glyph" Text="{Binding Tag.Glyph,RelativeSource={RelativeSource TemplatedParent}}" Visibility="{Binding Tag.GlyphVisible,RelativeSource={RelativeSource TemplatedParent}}" Foreground="{Binding Tag.Accent,RelativeSource={RelativeSource TemplatedParent}}" FontSize="26" HorizontalAlignment="Center" VerticalAlignment="Center"/>
     <Image x:Name="Icon" Source="{Binding Tag.Normal,RelativeSource={RelativeSource TemplatedParent}}" Stretch="{Binding Tag.Stretch,RelativeSource={RelativeSource TemplatedParent}}"/>
    </Grid>
    <TextBlock x:Name="Label" Grid.Column="1" Text="{Binding Tag.Label,RelativeSource={RelativeSource TemplatedParent}}" Foreground="{Binding Tag.Foreground,RelativeSource={RelativeSource TemplatedParent}}" FontSize="{Binding Tag.FontSize,RelativeSource={RelativeSource TemplatedParent}}" FontWeight="SemiBold" HorizontalAlignment="Center" VerticalAlignment="Center" TextWrapping="Wrap" TextAlignment="Center" Margin="3" TextTrimming="CharacterEllipsis"/>
   </Grid>
   <Border x:Name="SelectedLine" BorderThickness="0,0,0,3" BorderBrush="{Binding Tag.Accent,RelativeSource={RelativeSource TemplatedParent}}" Visibility="Collapsed" IsHitTestVisible="False"/>
  </Grid>
 </Border>
 <Canvas x:Name="PopLayer" Visibility="Collapsed" IsHitTestVisible="False">
  <Image x:Name="PopIcon" Canvas.Left="{Binding Tag.PopX,RelativeSource={RelativeSource TemplatedParent}}" Canvas.Top="{Binding Tag.PopY,RelativeSource={RelativeSource TemplatedParent}}" Width="{Binding Tag.IconWidth,RelativeSource={RelativeSource TemplatedParent}}" Height="{Binding Tag.IconHeight,RelativeSource={RelativeSource TemplatedParent}}" Source="{Binding Tag.Normal,RelativeSource={RelativeSource TemplatedParent}}" Stretch="{Binding Tag.Stretch,RelativeSource={RelativeSource TemplatedParent}}"/>
 </Canvas>
 </Grid>
 <ControlTemplate.Triggers>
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
  <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Frame" Property="Background" Value="{Binding Tag.HoverBackground,RelativeSource={RelativeSource TemplatedParent}}"/><Setter TargetName="Frame" Property="BorderBrush" Value="{Binding Tag.Accent,RelativeSource={RelativeSource TemplatedParent}}"/><Setter TargetName="Icon" Property="Source" Value="{Binding Tag.Hover,RelativeSource={RelativeSource TemplatedParent}}"/><Setter TargetName="PopIcon" Property="Source" Value="{Binding Tag.Hover,RelativeSource={RelativeSource TemplatedParent}}"/><Setter TargetName="PopIcon" Property="Width" Value="{Binding Tag.PopHoverWidth,RelativeSource={RelativeSource TemplatedParent}}"/><Setter TargetName="PopIcon" Property="Height" Value="{Binding Tag.PopHoverHeight,RelativeSource={RelativeSource TemplatedParent}}"/><Setter TargetName="PopIcon" Property="Canvas.Top" Value="{Binding Tag.PopHoverY,RelativeSource={RelativeSource TemplatedParent}}"/></Trigger>
  <Trigger Property="IsEnabled" Value="False"><Setter TargetName="Frame" Property="Opacity" Value=".5"/><Setter TargetName="PopLayer" Property="Opacity" Value=".5"/></Trigger>
 </ControlTemplate.Triggers>
</ControlTemplate>
""");
    public static ControlTemplate NavigationTemplate=>_navigationTemplate??=(ControlTemplate)XamlReader.Parse("""
<ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="TabControl">
 <DockPanel KeyboardNavigation.TabNavigation="Local">
  <ScrollViewer x:Name="NavigationScroll" DockPanel.Dock="{TemplateBinding TabStripPlacement}" HorizontalScrollBarVisibility="Auto" VerticalScrollBarVisibility="Auto" Focusable="False" MaxHeight="300">
   <StackPanel x:Name="HeaderPanel" IsItemsHost="True" Orientation="Horizontal" KeyboardNavigation.DirectionalNavigation="Cycle"/>
  </ScrollViewer>
  <Border Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="1" Padding="{TemplateBinding Padding}">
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
