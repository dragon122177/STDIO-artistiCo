using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using SixLabors.ImageSharp.Formats.Png;
using VCVH.Core.Imaging;
using SharpImage=SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.Rgba32>;
using WpfImage=System.Windows.Controls.Image;

namespace VCVH.Desktop;

internal sealed class AccessoryCropWindow : Window
{
    private readonly SharpImage _source;
    private readonly SharpImage _previewSource;
    private readonly bool _sleeve;
    private readonly ComboBox _mode=new();
    private readonly Slider _zoom=new(){Minimum=1,Maximum=4,Value=1,Width=220,TickFrequency=0.1};
    private readonly Slider _x=new(){Minimum=-1,Maximum=1,Value=0,Width=220};
    private readonly Slider _y=new(){Minimum=-1,Maximum=1,Value=0,Width=220};
    private readonly WpfImage _preview=new(){Stretch=System.Windows.Media.Stretch.Uniform};
    private readonly TextBlock _info=new(){TextWrapping=TextWrapping.Wrap};
    private readonly DispatcherTimer _timer=new(){Interval=TimeSpan.FromMilliseconds(75)};
    private System.Windows.Point? _drag;
    private readonly string _output;
    private AccessoryFit Mode=>(AccessoryFit)Math.Max(0,_mode.SelectedIndex);

    public AccessoryCropWindow(Window owner,SharpImage source,bool sleeve,string output)
    {
        Owner=owner;Title=sleeve?"Adjust sleeve — card preview":"Adjust profile icon";
        Width=720;Height=650;MinWidth=590;MinHeight=530;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        Background=owner.Background;Foreground=owner.Foreground;
        _source=source;_sleeve=sleeve;_output=output;
        _previewSource=source.Clone(ctx=>ctx.Resize(new SixLabors.ImageSharp.Processing.ResizeOptions
        {
            Size=new SixLabors.ImageSharp.Size(Math.Min(source.Width,1400),Math.Min(source.Height,1400)),
            Mode=SixLabors.ImageSharp.Processing.ResizeMode.Max
        }));
        Closed+=(_,_)=>{_timer.Stop();_previewSource.Dispose();};
        var root=new DockPanel{Margin=new Thickness(14)};
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        var cancel=new Button{Content="Cancel",IsCancel=true,Margin=new Thickness(4)};
        var apply=new Button{Content="Use this framing",IsDefault=true,Margin=new Thickness(4)};
        apply.Click+=(_,_)=>Save();
        buttons.Children.Add(cancel);buttons.Children.Add(apply);
        DockPanel.SetDock(buttons,Dock.Bottom);root.Children.Add(buttons);
        var panel=new StackPanel{Width=245,Margin=new Thickness(12,0,0,0)};
        DockPanel.SetDock(panel,Dock.Right);root.Children.Add(panel);
        panel.Children.Add(new TextBlock{Text=sleeve?"Sleeve display ratio":"Square icon crop",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,8)});
        _mode.Items.Add("Cover / Fill (automatic crop)");
        _mode.Items.Add("Fit / Contain (transparent margins)");
        _mode.Items.Add("Stretch (no crop)");
        _mode.SelectedIndex=0;
        panel.Children.Add(_mode);
        panel.Children.Add(new TextBlock{Text="Zoom",Margin=new Thickness(0,12,0,0)});panel.Children.Add(_zoom);
        panel.Children.Add(new TextBlock{Text="Horizontal position"});panel.Children.Add(_x);
        panel.Children.Add(new TextBlock{Text="Vertical position"});panel.Children.Add(_y);
        var reset=new Button{Content="Center / Reset",Margin=new Thickness(0,8,0,8)};
        reset.Click+=(_,_)=>{_zoom.Value=1;_x.Value=0;_y.Value=0;};
        panel.Children.Add(reset);
        panel.Children.Add(_info);
        panel.Children.Add(new TextBlock{Text=sleeve?"Cover fills the card; Stretch keeps the full image without cropping. The native texture size is preserved.":"Drag to move the artwork. Scroll to zoom. All three icon sizes use the same crop.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,12,0,0)});
        var frame=new Border{Background=System.Windows.Media.Brushes.DimGray,Padding=new Thickness(8),Child=_preview};
        root.Children.Add(frame);Content=root;
        _mode.SelectionChanged+=(_,_)=>Queue();
        _zoom.ValueChanged+=(_,_)=>Queue();_x.ValueChanged+=(_,_)=>Queue();_y.ValueChanged+=(_,_)=>Queue();
        _timer.Tick+=(_,_)=>{_timer.Stop();Refresh();};
        _preview.MouseWheel+=(_,e)=>{if(Mode==AccessoryFit.Cover){_zoom.Value=Math.Clamp(_zoom.Value+(e.Delta>0?0.12:-0.12),1,4);e.Handled=true;}};
        _preview.MouseLeftButtonDown+=(_,e)=>{if(Mode==AccessoryFit.Cover){_drag=e.GetPosition(_preview);_preview.CaptureMouse();}};
        _preview.MouseLeftButtonUp+=(_,_)=>{_drag=null;_preview.ReleaseMouseCapture();};
        _preview.LostMouseCapture+=(_,_)=>_drag=null;
        _preview.MouseMove+=(_,e)=>{
            if(_drag is not System.Windows.Point p)return;
            var next=e.GetPosition(_preview);
            int tw=512,th=_sleeve?AccessoryFraming.SleeveDisplayHeight:512;
            var rect=AccessoryFraming.CropRectangle(_source.Width,_source.Height,tw,th,_zoom.Value,_x.Value,_y.Value);
            double displayScale=Math.Min(_preview.ActualWidth/tw,_preview.ActualHeight/th);
            if(displayScale>0)
            {
                if(_source.Width>rect.Width)_x.Value=Math.Clamp(_x.Value-2*(next.X-p.X)*rect.Width/(tw*displayScale*(_source.Width-rect.Width)),-1,1);
                if(_source.Height>rect.Height)_y.Value=Math.Clamp(_y.Value-2*(next.Y-p.Y)*rect.Height/(th*displayScale*(_source.Height-rect.Height)),-1,1);
            }
            _drag=next;
        };
        Loaded+=(_,_)=>Refresh();
    }
    private void Queue(){_timer.Stop();_timer.Start();}
    private void Refresh()
    {
        bool cover=Mode==AccessoryFit.Cover;
        _zoom.IsEnabled=_x.IsEnabled=_y.IsEnabled=cover;
        using var image=AccessoryFraming.Render(_previewSource,512,_sleeve?AccessoryFraming.SleeveDisplayHeight:512,Mode,_zoom.Value,_x.Value,_y.Value);
        using var stream=new MemoryStream();image.Save(stream,new PngEncoder());stream.Position=0;
        var bitmap=new BitmapImage();bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;bitmap.StreamSource=stream;bitmap.EndInit();bitmap.Freeze();
        _preview.Source=bitmap;
        _info.Text=$"Source: {_source.Width} × {_source.Height}\nZoom: {_zoom.Value:F2}×";
    }
    private void Save()
    {
        try
        {
            using var image=AccessoryFraming.Render(_source,512,_sleeve?AccessoryFraming.SleeveDisplayHeight:512,Mode,_zoom.Value,_x.Value,_y.Value);
            image.Save(_output,new PngEncoder());DialogResult=true;
        }
        catch(Exception ex){MessageBox.Show(this,ex.Message,Title,MessageBoxButton.OK,MessageBoxImage.Warning);}
    }
}
