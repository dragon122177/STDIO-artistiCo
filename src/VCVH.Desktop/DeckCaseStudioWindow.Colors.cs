using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace VCVH.Desktop;

internal sealed partial class DeckCaseStudioWindow
{
    private readonly Border _baseColorSample=new(){Width=34,Height=26,Margin=new Thickness(0,0,6,0),
        CornerRadius=new CornerRadius(3),BorderThickness=new Thickness(1),BorderBrush=Brushes.Gray};
    private readonly WrapPanel _dominantSwatches=new();
    private readonly TextBlock _dominantHint=new(){TextWrapping=TextWrapping.Wrap,FontSize=11};
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<BitmapSource,string[]> _dominantCache=new();
    private BitmapSource? _shownPaletteImage;
    private bool _paletteInitialized;

    private void AddBaseColorControls(Panel settings)
    {
        var row=new DockPanel();
        DockPanel.SetDock(_baseColorSample,Dock.Left);row.Children.Add(_baseColorSample);
        var pick=new Button{Content="Color wheel / Rueda",Padding=new Thickness(6,2,6,2),Margin=new Thickness(6,0,0,0)};
        pick.Click+=(_,_)=>{if(_face.SelectedIndex>=0&&PickBaseColor(Current.Color) is string hex)_color.Text=hex;};
        DockPanel.SetDock(pick,Dock.Right);row.Children.Add(pick);
        _color.MaxLength=7;row.Children.Add(_color);
        Field(settings,"Base color (#RRGGBB) / Color base",row);
        settings.Children.Add(new TextBlock{Text="Dominant image colors / Colores dominantes",Margin=new Thickness(0,6,0,2)});
        settings.Children.Add(_dominantSwatches);settings.Children.Add(_dominantHint);
    }

    private static string Hex(Color c)=>$"#{c.R:X2}{c.G:X2}{c.B:X2}";
    private void UpdateBaseColorSwatch(string hex)=>_baseColorSample.Background=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));

    private void UpdateDominantPalette(BitmapSource? image)
    {
        if(_paletteInitialized&&ReferenceEquals(image,_shownPaletteImage))return;
        _paletteInitialized=true;_shownPaletteImage=image;_dominantSwatches.Children.Clear();
        var colors=image is null?Array.Empty<string>():_dominantCache.GetValue(image,DominantColors);
        _dominantHint.Text=image is null?"Load an image on this surface / Carga una imagen en esta superficie":
            colors.Length==0?"No visible pixels / Sin pixeles visibles":"Click a color to apply / Pulsa un color para aplicarlo";
        foreach(var hex in colors)
        {
            var swatch=new StackPanel();
            swatch.Children.Add(new Border{Height=24,Width=59,CornerRadius=new CornerRadius(3),
                BorderBrush=Brushes.Gray,BorderThickness=new Thickness(1),Background=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex))});
            swatch.Children.Add(new TextBlock{Text=hex,FontSize=10,HorizontalAlignment=HorizontalAlignment.Center});
            var button=new Button{Content=swatch,Padding=new Thickness(3),Margin=new Thickness(0,0,3,3),ToolTip="Apply "+hex};
            button.Click+=(_,_)=>_color.Text=hex;_dominantSwatches.Children.Add(button);
        }
    }

    private sealed class ColorBin
    {
        public double Weight,R,G,B;
        public void Add(double r,double g,double b,double weight)
        {Weight+=weight;R+=r*weight;G+=g*weight;B+=b*weight;}
        public (double R,double G,double B) Mean=>(R/Weight,G/Weight,B/Weight);
    }

    // Bounded downsample, alpha-weighted RGB histogram, followed by nearby-bin
    // consolidation. No compositing over the current base color, no fake colors.
    private static string[] DominantColors(BitmapSource source)
    {
        double scale=Math.Min(1,160d/Math.Max(source.PixelWidth,source.PixelHeight));
        BitmapSource sampled=scale<1?new TransformedBitmap(source,new ScaleTransform(scale,scale)):source;
        if(sampled.Format!=PixelFormats.Bgra32)sampled=new FormatConvertedBitmap(sampled,PixelFormats.Bgra32,null,0);
        int stride=sampled.PixelWidth*4;var bytes=new byte[stride*sampled.PixelHeight];sampled.CopyPixels(bytes,stride,0);
        var bins=new Dictionary<int,ColorBin>();
        for(int i=0;i<bytes.Length;i+=4)
        {
            int b=bytes[i],g=bytes[i+1],r=bytes[i+2],a=bytes[i+3];
            if(a<16)continue;
            int key=((r>>4)<<8)|((g>>4)<<4)|(b>>4);
            if(!bins.TryGetValue(key,out var bin))bins[key]=bin=new ColorBin();
            bin.Add(r,g,b,a/255d);
        }
        var groups=new List<ColorBin>();
        foreach(var bin in bins.OrderByDescending(x=>x.Value.Weight).ThenBy(x=>x.Key).Select(x=>x.Value))
        {
            var m=bin.Mean;
            double Distance(ColorBin c){var n=c.Mean;return Math.Pow(m.R-n.R,2)+Math.Pow(m.G-n.G,2)+Math.Pow(m.B-n.B,2);}
            var closest=groups.OrderBy(Distance).FirstOrDefault();
            if(closest is not null&&Distance(closest)<=42*42)closest.Add(m.R,m.G,m.B,bin.Weight);
            else groups.Add(bin);
        }
        static byte Channel(double x)=>(byte)Math.Clamp(Math.Round(x),0,255);
        return groups.OrderByDescending(x=>x.Weight).Take(3).Select(x=>{var m=x.Mean;return Hex(Color.FromRgb(Channel(m.R),Channel(m.G),Channel(m.B)));}).ToArray();
    }

    private static Color Hsv(double h,double s,double v)
    {
        h=(h%360+360)%360;s=Math.Clamp(s,0,1);v=Math.Clamp(v,0,1);
        double c=v*s,x=c*(1-Math.Abs(h/60%2-1)),m=v-c;
        (double r,double g,double b)=h switch{<60=>(c,x,0d),<120=>(x,c,0d),<180=>(0d,c,x),
            <240=>(0d,x,c),<300=>(x,0d,c),_=>(c,0d,x)};
        return Color.FromRgb((byte)Math.Round((r+m)*255),(byte)Math.Round((g+m)*255),(byte)Math.Round((b+m)*255));
    }

    private static (double H,double S,double V) ToHsv(Color color)
    {
        double r=color.R/255d,g=color.G/255d,b=color.B/255d;
        double v=Math.Max(r,Math.Max(g,b)),d=v-Math.Min(r,Math.Min(g,b));
        double h=d==0?0:60*(v==r?(g-b)/d:v==g?(b-r)/d+2:(r-g)/d+4);
        return ((h+360)%360,v==0?0:d/v,v);
    }

    private static BitmapSource WheelBitmap(int size,double brightness)
    {
        var pixels=new byte[size*size*4];double radius=size/2d;
        for(int y=0;y<size;y++)for(int x=0;x<size;x++)
        {
            double dx=(x+.5-radius)/radius,dy=(y+.5-radius)/radius,s=Math.Sqrt(dx*dx+dy*dy);
            if(s>1)continue;
            var c=Hsv(Math.Atan2(dy,dx)*180/Math.PI,s,brightness);
            int i=(y*size+x)*4;pixels[i]=c.B;pixels[i+1]=c.G;pixels[i+2]=c.R;pixels[i+3]=255;
        }
        var bitmap=BitmapSource.Create(size,size,96,96,PixelFormats.Bgra32,null,pixels,size*4);
        bitmap.Freeze();return bitmap;
    }

    private string? PickBaseColor(string initial)
    {
        const int size=208;const double radius=size/2d;
        var dialog=new Window{Owner=this,Title="Base color / Color base",Width=390,SizeToContent=SizeToContent.Height,
            MaxHeight=SystemParameters.WorkArea.Height,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Background=Background,Foreground=Foreground};
        var panel=new StackPanel{Margin=new Thickness(14)};
        dialog.Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var canvas=new Canvas{Width=size,Height=size,HorizontalAlignment=HorizontalAlignment.Center,Background=Brushes.Transparent};
        var wheel=new Image{Width=size,Height=size,IsHitTestVisible=false};canvas.Children.Add(wheel);
        var marker=new Ellipse{Width=12,Height=12,Stroke=Brushes.White,StrokeThickness=2,Fill=Brushes.Transparent,IsHitTestVisible=false};
        canvas.Children.Add(marker);panel.Children.Add(canvas);
        var value=Slider(0,100,100);Field(panel,"Brightness / Brillo",value);
        var channels=new[]{Slider(0,255,0),Slider(0,255,0),Slider(0,255,0)};
        var labels=new TextBlock[3];
        for(int i=0;i<3;i++){labels[i]=new TextBlock();panel.Children.Add(labels[i]);panel.Children.Add(channels[i]);}
        var hex=new TextBox{MaxLength=7};var sample=new Border{Height=30,Margin=new Thickness(0,5,0,5)};
        Field(panel,"HEX (#RRGGBB)",hex);panel.Children.Add(sample);
        var buttons=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
        string? result=null;
        AddButton(buttons,"Cancel / Cancelar",()=>dialog.DialogResult=false);
        AddButton(buttons,"Apply / Aplicar",()=>{if(ValidColor(hex.Text)){result=hex.Text.ToUpperInvariant();dialog.DialogResult=true;}});
        panel.Children.Add(buttons);
        bool syncing=false;double h=0,s=0,v=1,lastWheel=-1;
        void Sync(Color c,bool fromHsv=false,bool preserveHex=false)
        {
            if(!fromHsv)
            {
                var hsv=ToHsv(c);
                if(hsv.S>0)h=hsv.H;
                if(hsv.V>0)s=hsv.S;
                v=hsv.V;
            }
            syncing=true;
            try
            {
                value.Value=v*100;
                if(!preserveHex)hex.Text=Hex(c);
                sample.Background=new SolidColorBrush(c);
                for(int i=0;i<3;i++)
                {
                    channels[i].Value=new[]{c.R,c.G,c.B}[i];
                    labels[i].Text=$"{new[]{"R / Rojo","G / Verde","B / Azul"}[i]}: {(int)channels[i].Value}";
                }
                if(Math.Abs(v-lastWheel)>1e-6){wheel.Source=WheelBitmap(size,v);lastWheel=v;}
                Canvas.SetLeft(marker,radius+Math.Cos(h*Math.PI/180)*s*(radius-1)-6);
                Canvas.SetTop(marker,radius+Math.Sin(h*Math.PI/180)*s*(radius-1)-6);
                marker.Stroke=v<.5?Brushes.White:Brushes.Black;
            }
            finally{syncing=false;}
        }
        void Pick(Point point)
        {
            double dx=point.X-radius,dy=point.Y-radius;
            h=(Math.Atan2(dy,dx)*180/Math.PI+360)%360;s=Math.Clamp(Math.Sqrt(dx*dx+dy*dy)/radius,0,1);
            Sync(Hsv(h,s,v),true);
        }
        canvas.MouseLeftButtonDown+=(_,e)=>{canvas.CaptureMouse();Pick(e.GetPosition(canvas));e.Handled=true;};
        canvas.MouseMove+=(_,e)=>{if(canvas.IsMouseCaptured&&e.LeftButton==MouseButtonState.Pressed)Pick(e.GetPosition(canvas));};
        canvas.MouseLeftButtonUp+=(_,e)=>{if(canvas.IsMouseCaptured){Pick(e.GetPosition(canvas));canvas.ReleaseMouseCapture();}};
        value.ValueChanged+=(_,_)=>{if(!syncing){v=value.Value/100;Sync(Hsv(h,s,v),true);}};
        foreach(var channel in channels)channel.ValueChanged+=(_,_)=>{if(!syncing)Sync(Color.FromRgb((byte)Math.Round(channels[0].Value),(byte)Math.Round(channels[1].Value),(byte)Math.Round(channels[2].Value)));};
        hex.TextChanged+=(_,_)=>{if(!syncing&&ValidColor(hex.Text))Sync((Color)ColorConverter.ConvertFromString(hex.Text),preserveHex:true);};
        Sync((Color)ColorConverter.ConvertFromString(initial));
        dialog.ShowDialog();return result;
    }

    private static void VerifyDominantColors()
    {
        // Three red, two green, one blue, and fully transparent white.
        byte[] pixels={0,0,255,255,0,0,255,255,0,0,255,255,0,255,0,255,0,255,0,255,255,0,0,255,255,255,255,0};
        var bitmap=BitmapSource.Create(7,1,96,96,PixelFormats.Bgra32,null,pixels,28);
        if(!DominantColors(bitmap).SequenceEqual(new[]{"#FF0000","#00FF00","#0000FF"}))
            throw new InvalidDataException("Dominant image palette order or alpha filtering is invalid.");
        var invisible=BitmapSource.Create(1,1,96,96,PixelFormats.Bgra32,null,new byte[4],4);
        if(DominantColors(invisible).Length!=0)throw new InvalidDataException("Transparent image produced a palette.");
        var single=BitmapSource.Create(1,1,96,96,PixelFormats.Bgra32,null,new byte[]{3,2,1,255},4);
        if(!DominantColors(single).SequenceEqual(new[]{"#010203"}))throw new InvalidDataException("Single color palette is invalid.");
        foreach(var c in new[]{Colors.Red,Colors.Lime,Colors.Blue,Colors.White,Colors.Black,Color.FromRgb(97,43,134)})
        {
            var hsv=ToHsv(c);if(Hsv(hsv.H,hsv.S,hsv.V)!=c)throw new InvalidDataException("Color wheel RGB conversion failed.");
        }
    }
}
