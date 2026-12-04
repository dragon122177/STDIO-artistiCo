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
    private readonly bool _frameOnly;
    private readonly bool _cardCase;
    private readonly Canvas _safeOverlay=new(){IsHitTestVisible=false};
    private readonly WpfImage _caseReference=new(){Stretch=System.Windows.Media.Stretch.Uniform,IsHitTestVisible=false,Opacity=0.45,Visibility=Visibility.Collapsed};
    private readonly bool _nativeCaseSlot;
    private readonly bool _originalReference;
    private readonly ComboBox _casePreviewMode=new(){SelectedIndex=1};
    private readonly Slider _safeTop=new(){Minimum=0,Maximum=40,Value=20,TickFrequency=1};
    private readonly Slider _safeSide=new(){Minimum=0,Maximum=25,Value=8,TickFrequency=1};
    private readonly Slider _safeBottom=new(){Minimum=0,Maximum=25,Value=8,TickFrequency=1};
    private bool CanMove=>!_frameOnly&&(Mode==AccessoryFit.Cover||Mode==AccessoryFit.Place);
    private readonly bool _wallpaper;
    public bool ReinterpretCardCase => _cardCase && _reinterpretPixels.IsChecked==true;
    private readonly int _targetWidth,_targetHeight;
    private readonly int _nativeSleeveWidth,_nativeSleeveHeight;
    private readonly CheckBox _reinterpretPixels=new(){Content="Reinterpret pixels (gentle detail)",IsChecked=false,Margin=new Thickness(0,8,0,4),ToolTip="Optional mild mid-frequency detail enhancement. RGB/luma only; alpha and dimensions stay unchanged by this filter."};
    private readonly SleeveFrameLibrary _library=new();
    private readonly ComboBox _frames=new(){MinWidth=210,DisplayMemberPath="Label"};
    private readonly Slider _opacity=new(){Minimum=0,Maximum=100,Value=100,Width=220};
    private readonly TextBlock _frameInfo=new(){TextWrapping=TextWrapping.Wrap};
    private SharpImage? _selectedFrame;
    private string? _selectedFramePath;
    private bool _refreshingFrames;
    private sealed record FrameChoice(string Label,string? Path);
    private readonly ComboBox _mode=new();
    private readonly Slider _zoom=new(){Minimum=1,Maximum=4,Value=1,Width=220,TickFrequency=0.1};
    private readonly Slider _x=new(){Minimum=-1,Maximum=1,Value=0,Width=220};
    private readonly Slider _y=new(){Minimum=-1,Maximum=1,Value=0,Width=220};
    private readonly WpfImage _preview=new(){Stretch=System.Windows.Media.Stretch.Uniform};
    private readonly TextBlock _info=new(){TextWrapping=TextWrapping.Wrap};
    private readonly DispatcherTimer _timer=new(){Interval=TimeSpan.FromMilliseconds(75)};
    private System.Windows.Point? _drag;
    private readonly string _output;
    private bool _previewRunning,_closed,_saving;
    private long _previewRevision;
    private sealed record RenderSettings(AccessoryFit Fit,double Zoom,double X,double Y,float Opacity,bool Reinterpret);
    private RenderSettings CaptureSettings()=>new(Mode,_zoom.Value,_x.Value,_y.Value,(float)(_opacity.Value/100),_reinterpretPixels.IsChecked==true);
    private AccessoryFit Mode=>(AccessoryFit)Math.Max(0,_mode.SelectedIndex);

    public AccessoryCropWindow(Window owner,SharpImage source,bool sleeve,string output,bool frameOnly=false,bool cardCase=false,int backgroundWidth=0,int backgroundHeight=0,int nativeSleeveWidth=0,int nativeSleeveHeight=0,bool wallpaper=false,string? caseOrientation=null,int caseWidth=0,int caseHeight=0,BitmapSource? caseReference=null,bool originalReference=false)
    {
        bool background=backgroundWidth>0&&backgroundHeight>0;
        _nativeCaseSlot=cardCase&&caseWidth>0&&caseHeight>0;
        _originalReference=originalReference;_caseReference.Source=caseReference;
        _targetWidth=_nativeCaseSlot?caseWidth:background?backgroundWidth:512;_targetHeight=_nativeCaseSlot?caseHeight:background?backgroundHeight:sleeve?AccessoryFraming.SleeveDisplayHeight:512;
        Owner=owner;Title=wallpaper?"Customize wallpaper layer":background?"Adjust background":frameOnly?"Add sleeve frame":sleeve?"Adjust sleeve — card preview":cardCase?"Adjust card case":"Adjust profile icon";
        Width=800;Height=760;MinWidth=640;MinHeight=560;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        Background=owner.Background;Foreground=owner.Foreground;
        _source=source;_sleeve=sleeve;_output=output;_frameOnly=frameOnly;_cardCase=cardCase;_wallpaper=wallpaper;
        _nativeSleeveWidth=nativeSleeveWidth;_nativeSleeveHeight=nativeSleeveHeight;
        _previewSource=source.Clone(ctx=>ctx.Resize(new SixLabors.ImageSharp.Processing.ResizeOptions
        {
            Size=new SixLabors.ImageSharp.Size(Math.Min(source.Width,1400),Math.Min(source.Height,1400)),
            Mode=SixLabors.ImageSharp.Processing.ResizeMode.Max
        }));
        Closing+=(_,e)=>{if(_saving)e.Cancel=true;};
        Closed+=(_,_)=>{_closed=true;_timer.Stop();if(!_previewRunning)_previewSource.Dispose();_selectedFrame?.Dispose();};
        var root=new DockPanel{Margin=new Thickness(14)};
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        var cancel=new Button{Content="Cancel",IsCancel=true,Margin=new Thickness(4)};
        var apply=new Button{Content=frameOnly?"Use this frame":"Use this framing",IsDefault=true,Margin=new Thickness(4)};
        apply.Click+=async (_,_)=>await SaveAsync(root);
        buttons.Children.Add(cancel);buttons.Children.Add(apply);
        DockPanel.SetDock(buttons,Dock.Bottom);root.Children.Add(buttons);
        var panel=new StackPanel{Width=245,Margin=new Thickness(12,0,0,0)};
        var scroll=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        DockPanel.SetDock(scroll,Dock.Right);root.Children.Add(scroll);
        if(!frameOnly)
        {
        panel.Children.Add(new TextBlock{Text=wallpaper?$"Native wallpaper layer · {_targetWidth} × {_targetHeight}":background?$"Native background · {_targetWidth} × {_targetHeight}":sleeve?"Sleeve display ratio":cardCase?$"Card case texture · {_targetWidth} × {_targetHeight}":"Square icon crop",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,8)});
        _mode.Items.Add("Cover / Fill (automatic crop)");
        _mode.Items.Add("Fit / Contain (transparent margins)");
        _mode.Items.Add("Stretch (no crop)");
        if(cardCase)_mode.Items.Add("Place / move inside transparent canvas");
        _mode.SelectedIndex=wallpaper?1:cardCase?2:0;
        panel.Children.Add(_mode);
        panel.Children.Add(new TextBlock{Text="Zoom",Margin=new Thickness(0,12,0,0)});panel.Children.Add(_zoom);
        panel.Children.Add(new TextBlock{Text="Horizontal position"});panel.Children.Add(_x);
        panel.Children.Add(new TextBlock{Text="Vertical position"});panel.Children.Add(_y);
        var reset=new Button{Content="Center / Reset",Margin=new Thickness(0,8,0,8)};
        reset.Click+=(_,_)=>{_zoom.Value=1;_x.Value=0;_y.Value=0;};
        panel.Children.Add(reset);
        panel.Children.Add(_info);
        if(cardCase)BuildCaseGuide(panel,caseOrientation);
        panel.Children.Add(new TextBlock{Text=wallpaper?"Fit preserves the whole image and transparent margins. Use Cover to crop and zoom or Stretch to fill the native texture. The game retains its existing placement, sprite geometry and motion.":background?"Cover fills the entire background. Drag or zoom to adjust; Stretch retains all of the source image.":sleeve?"Cover fills the card; Stretch keeps the full image without cropping. The native texture size is preserved.":cardCase?"Adjust this native slot independently. Compare the original outline and transparent margins; the game still uses its existing sprite geometry.":"Drag to move the artwork. Scroll to zoom. All three icon sizes use the same crop.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,12,0,0)});
        }
        else panel.Children.Add(new TextBlock{Text="The installed sleeve artwork stays at its native size and is not cropped.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12)});
        if(!frameOnly&&(wallpaper||cardCase||(sleeve&&_nativeSleeveWidth>0&&_nativeSleeveHeight>0)))
        {
            panel.Children.Add(_reinterpretPixels);
            panel.Children.Add(new TextBlock{Text=cardCase?"Gentle wavelet detail · Y/RGB · preserves alpha. Each native box texture is filtered separately after framing. Preview is approximate.":"Gentle wavelet detail · Y/RGB · preserves alpha. Preview is approximate; native texture is processed on Apply.",TextWrapping=TextWrapping.Wrap});
            _reinterpretPixels.Checked+=(_,_)=>Queue();
            _reinterpretPixels.Unchecked+=(_,_)=>Queue();
        }
        if(sleeve) BuildFrameControls(panel);
        var previewHost=new Grid();previewHost.Children.Add(_preview);
        if(cardCase){previewHost.Children.Add(_caseReference);previewHost.Children.Add(_safeOverlay);_preview.SizeChanged+=(_,_)=>DrawCaseGuide();}
        var frame=new Border{Background=System.Windows.Media.Brushes.DimGray,Padding=new Thickness(8),Child=previewHost};
        root.Children.Add(frame);Content=root;
        _mode.SelectionChanged+=(_,_)=>{UpdateMovementControls();Queue();};
        _zoom.ValueChanged+=(_,_)=>Queue();_x.ValueChanged+=(_,_)=>Queue();_y.ValueChanged+=(_,_)=>Queue();
        _timer.Tick+=async (_,_)=>{_timer.Stop();await RefreshAsync();};
        _preview.MouseWheel+=(_,e)=>{if(CanMove){_zoom.Value=Math.Clamp(_zoom.Value+(e.Delta>0?0.12:-0.12),_zoom.Minimum,_zoom.Maximum);e.Handled=true;}};
        _preview.MouseLeftButtonDown+=(_,e)=>{if(CanMove){_drag=e.GetPosition(_preview);_preview.CaptureMouse();}};
        _preview.MouseLeftButtonUp+=(_,_)=>{_drag=null;_preview.ReleaseMouseCapture();};
        _preview.LostMouseCapture+=(_,_)=>_drag=null;
        _preview.MouseMove+=(_,e)=>{
            if(_drag is not System.Windows.Point p)return;
            var next=e.GetPosition(_preview);
            int tw=_targetWidth,th=_targetHeight;
            var rect=Mode==AccessoryFit.Place?AccessoryFraming.PlacementRectangle(_source.Width,_source.Height,tw,th,_zoom.Value,_x.Value,_y.Value):AccessoryFraming.CropRectangle(_source.Width,_source.Height,tw,th,_zoom.Value,_x.Value,_y.Value);
            double displayScale=Math.Min(_preview.ActualWidth/tw,_preview.ActualHeight/th);
            if(displayScale>0)
            {
                if(Mode==AccessoryFit.Place)
                {
                    double tx=Math.Abs(tw-rect.Width)*displayScale,ty=Math.Abs(th-rect.Height)*displayScale;
                    if(tx>0)_x.Value=Math.Clamp(_x.Value+2*(next.X-p.X)/tx,-1,1);
                    if(ty>0)_y.Value=Math.Clamp(_y.Value+2*(next.Y-p.Y)/ty,-1,1);
                }
                else
                {
                if(_source.Width>rect.Width)_x.Value=Math.Clamp(_x.Value-2*(next.X-p.X)*rect.Width/(tw*displayScale*(_source.Width-rect.Width)),-1,1);
                if(_source.Height>rect.Height)_y.Value=Math.Clamp(_y.Value-2*(next.Y-p.Y)*rect.Height/(th*displayScale*(_source.Height-rect.Height)),-1,1);
                }
            }
            _drag=next;
        };
        Loaded+=(_,_)=>{UpdateMovementControls();Queue();DrawCaseGuide();};
    }
    private void UpdateMovementControls()
    {
        bool place=Mode==AccessoryFit.Place;
        _zoom.Minimum=place?0.35:1;_zoom.Maximum=place?1.5:4;
        _zoom.IsEnabled=_x.IsEnabled=_y.IsEnabled=CanMove;
    }

    private void BuildCaseGuide(StackPanel panel,string? orientation)
    {
        panel.Children.Add(new Separator{Margin=new Thickness(0,8,0,8)});
        panel.Children.Add(new TextBlock{Text="Card case • "+(orientation??"selected orientation"),FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap});
        _casePreviewMode.Items.Add("Texture only");
        _casePreviewMode.Items.Add("Safe area guide");
        _casePreviewMode.Items.Add("Manual crop guide (approx.)");
        _casePreviewMode.SelectedIndex=1;
        panel.Children.Add(_casePreviewMode);
        if(_caseReference.Source is not null)
        {
            var compare=new CheckBox{Content=_originalReference?"Overlay original texture":"Overlay installed reference (unverified)",IsChecked=true,Margin=new Thickness(0,5,0,3)};
            var opacity=new Slider{Minimum=0,Maximum=100,Value=45};
            compare.Checked+=(_,_)=>_caseReference.Visibility=Visibility.Visible;
            compare.Unchecked+=(_,_)=>_caseReference.Visibility=Visibility.Collapsed;
            opacity.ValueChanged+=(_,_)=>_caseReference.Opacity=opacity.Value/100;
            _caseReference.Visibility=Visibility.Visible;
            panel.Children.Add(compare);panel.Children.Add(new TextBlock{Text="Reference opacity"});panel.Children.Add(opacity);
            _casePreviewMode.SelectedIndex=0;
        }
        panel.Children.Add(new TextBlock{Text="Adjustable guide · top / sides / bottom (%)",TextWrapping=TextWrapping.Wrap});
        panel.Children.Add(new TextBlock{Text="Top"});panel.Children.Add(_safeTop);
        panel.Children.Add(new TextBlock{Text="Sides"});panel.Children.Add(_safeSide);
        panel.Children.Add(new TextBlock{Text="Bottom"});panel.Children.Add(_safeBottom);
        var place=new Button{Content="Adjust artwork inside safe area",Margin=new Thickness(0,6,0,4)};
        place.Click+=(_,_)=>{
            _mode.SelectedIndex=3;
            double scale=Math.Min(1-_safeSide.Value/50,1-(_safeTop.Value+_safeBottom.Value)/100);
            _zoom.Value=Math.Clamp(scale,_zoom.Minimum,_zoom.Maximum);
            _x.Value=0;
            var rect=AccessoryFraming.PlacementRectangle(_source.Width,_source.Height,_targetWidth,_targetHeight,_zoom.Value,0,0);
            double offset=_targetHeight*(_safeTop.Value-_safeBottom.Value)/200;
            _y.Value=Math.Abs(_targetHeight-rect.Height)>0?Math.Clamp(2*offset/Math.Abs(_targetHeight-rect.Height),-1,1):0;
        };
        panel.Children.Add(place);
        panel.Children.Add(new TextBlock{Text="Drag the artwork and use the mouse wheel in Place mode. Green outline = advisory safe region. Adjust margins to match your game screen. This is not a measured Unity sprite mask; actual clipping varies. Guides never export.",TextWrapping=TextWrapping.Wrap});
        _casePreviewMode.SelectionChanged+=(_,_)=>DrawCaseGuide();
        _safeTop.ValueChanged+=(_,_)=>DrawCaseGuide();
        _safeSide.ValueChanged+=(_,_)=>DrawCaseGuide();
        _safeBottom.ValueChanged+=(_,_)=>DrawCaseGuide();
    }
    private void DrawCaseGuide()
    {
        _safeOverlay.Children.Clear();
        if(!_cardCase||_casePreviewMode.SelectedIndex<=0||_preview.Source is null)return;
        double scale=Math.Min(_preview.ActualWidth/_targetWidth,_preview.ActualHeight/_targetHeight);
        if(!double.IsFinite(scale)||scale<=0)return;
        double w=_targetWidth*scale,h=_targetHeight*scale;
        double left=(_preview.ActualWidth-w)/2,top=(_preview.ActualHeight-h)/2;
        double sx=w*_safeSide.Value/100,st=h*_safeTop.Value/100,sb=h*_safeBottom.Value/100;
        var shade=new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(
            _casePreviewMode.SelectedIndex==2?(byte)235:(byte)100,15,18,23));
        void Mask(double x,double y,double width,double height)
        {
            var rect=new System.Windows.Shapes.Rectangle{Width=width,Height=height,Fill=shade};
            Canvas.SetLeft(rect,x);Canvas.SetTop(rect,y);_safeOverlay.Children.Add(rect);
        }
        Mask(left,top,w,st);Mask(left,top+h-sb,w,sb);
        Mask(left,top+st,sx,h-st-sb);Mask(left+w-sx,top+st,sx,h-st-sb);
        var outline=new System.Windows.Shapes.Rectangle{Width=w-2*sx,Height=h-st-sb,
            Stroke=System.Windows.Media.Brushes.LawnGreen,StrokeThickness=2,
            StrokeDashArray=new System.Windows.Media.DoubleCollection{5,3}};
        Canvas.SetLeft(outline,left+sx);Canvas.SetTop(outline,top+st);_safeOverlay.Children.Add(outline);
    }

    private void BuildFrameControls(StackPanel panel)
    {
        panel.Children.Add(new Separator{Margin=new Thickness(0,10,0,10)});
        panel.Children.Add(new TextBlock{Text="Sleeve frame library",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,6)});
        panel.Children.Add(new TextBlock{Text="PNG overlays • full-card Stretch • no cropping",TextWrapping=TextWrapping.Wrap});
        panel.Children.Add(_frames);
        var open=new Button{Content="Open frames folder",Margin=new Thickness(0,5,0,0)};
        open.Click+=(_,_)=>{
            try{_library.List();System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(_library.DirectoryPath){UseShellExecute=true});}
            catch(Exception ex){_frameInfo.Text=ex.Message;}
        };
        var import=new Button{Content="Add PNG to library…",Margin=new Thickness(0,5,0,0)};
        import.Click+=(_,_)=>{
            var dialog=new Microsoft.Win32.OpenFileDialog{Filter="PNG frames (*.png)|*.png",Multiselect=true};
            if(dialog.ShowDialog(this)==true)ImportFrames(dialog.FileNames);
        };
        var reload=new Button{Content="Refresh frame list",Margin=new Thickness(0,5,0,0)};
        reload.Click+=(_,_)=>RefreshFrames();
        panel.Children.Add(open);panel.Children.Add(import);panel.Children.Add(reload);
        var drop=new Border{AllowDrop=true,BorderThickness=new Thickness(1),BorderBrush=System.Windows.Media.Brushes.Gray,Padding=new Thickness(8),Margin=new Thickness(0,6,0,6),
            Child=new TextBlock{Text="Drop transparent PNG frames here",TextWrapping=TextWrapping.Wrap,HorizontalAlignment=HorizontalAlignment.Center}};
        drop.DragOver+=(_,e)=>{e.Effects=e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;};
        drop.Drop+=(_,e)=>{if(e.Data.GetData(DataFormats.FileDrop) is string[] paths)ImportFrames(paths);e.Handled=true;};
        panel.Children.Add(drop);
        panel.Children.Add(new TextBlock{Text="Frame opacity (%)"});panel.Children.Add(_opacity);panel.Children.Add(_frameInfo);
        _frames.DropDownOpened+=(_,_)=>RefreshFrames();
        _frames.SelectionChanged+=(_,_)=>{
            if(!_refreshingFrames)SelectFrame((_frames.SelectedItem as FrameChoice)?.Path);
        };
        _opacity.ValueChanged+=(_,_)=>Queue();
        RefreshFrames();
    }

    private void ImportFrames(IEnumerable<string> paths)
    {
        string? last=null;var errors=new List<string>();
        foreach(var path in paths)
        {
            try{last=_library.Import(path);}
            catch(Exception ex){errors.Add(System.IO.Path.GetFileName(path)+": "+ex.Message);}
        }
        RefreshFrames(last);
        if(errors.Count>0)_frameInfo.Text=string.Join("\n",errors);
    }

    private void RefreshFrames(string? preferred=null)
    {
        try
        {
            var chosen=preferred??_selectedFramePath;
            var choices=new List<FrameChoice>{new("No frame",null)};
            choices.AddRange(_library.List().Select(p=>new FrameChoice(System.IO.Path.GetFileNameWithoutExtension(p),p)));
            _refreshingFrames=true;
            try
            {
                _frames.ItemsSource=choices;
                _frames.SelectedItem=choices.FirstOrDefault(x=>string.Equals(x.Path,chosen,StringComparison.OrdinalIgnoreCase))??choices[0];
            }
            finally{_refreshingFrames=false;}
            SelectFrame((_frames.SelectedItem as FrameChoice)?.Path);
            _frameInfo.Text=$"{choices.Count-1} frame(s) available.\n{_library.DirectoryPath}";
        }
        catch(Exception ex){_frameInfo.Text="Frame library: "+ex.Message;}
    }

    private void SelectFrame(string? path)
    {
        try
        {
            var next=path is null?null:SleeveFrameLibrary.LoadFrame(path);
            _selectedFrame?.Dispose();_selectedFrame=next;_selectedFramePath=path;
        }
        catch(Exception ex)
        {
            _selectedFrame?.Dispose();_selectedFrame=null;_selectedFramePath=null;
            _frameInfo.Text="Cannot read frame: "+ex.Message;
        }
        Queue();
    }

    // No WPF controls may be read here: the captured settings and image inputs
    // are stable for this background render.
    private SharpImage Compose(bool preview,RenderSettings settings,SharpImage? frame)
    {
        SharpImage artwork;
        if(_frameOnly)
        {
            artwork=(preview?_previewSource:_source).Clone();
            try
            {
                if(frame is not null)AccessoryFraming.ApplySleeveFrame(artwork,frame,settings.Opacity);
                if(!preview)return artwork;
                var display=AccessoryFraming.SleevePresentation(artwork);artwork.Dispose();return display;
            }
            catch{artwork.Dispose();throw;}
        }
        double scale=preview?Math.Min(1,1000d/Math.Max(_targetWidth,_targetHeight)):1;
        int w=Math.Max(1,(int)Math.Round(_targetWidth*scale)),h=Math.Max(1,(int)Math.Round(_targetHeight*scale));
        artwork=AccessoryFraming.Render(preview?_previewSource:_source,w,h,settings.Fit,settings.Zoom,settings.X,settings.Y);
        try
        {
            if(_sleeve&&frame is not null)AccessoryFraming.ApplySleeveFrame(artwork,frame,settings.Opacity);
            if(_sleeve&&settings.Reinterpret&&_nativeSleeveWidth>0&&_nativeSleeveHeight>0)
            {
                // Apply at the final native resolution; no extra resize in the bundle writer.
                // Preview uses the display canvas for responsiveness.
                if(!preview&&(artwork.Width!=_nativeSleeveWidth||artwork.Height!=_nativeSleeveHeight))
                {
                    var native=AccessoryFraming.Render(artwork,_nativeSleeveWidth,_nativeSleeveHeight,AccessoryFit.Stretch);
                    artwork.Dispose();artwork=native;
                }
                SleeveDetailFilter.Apply(artwork);
            }
            // Card cases have several native sizes. Preview only here; the service
            // applies the filter once, independently to each final native texture.
            if(((_cardCase&&(preview||_nativeCaseSlot))||_wallpaper)&&settings.Reinterpret)SleeveDetailFilter.Apply(artwork);
            return artwork;
        }
        catch{artwork.Dispose();throw;}
    }
    private void Queue()
    {
        if(_closed||_saving)return;
        ++_previewRevision;
        _timer.Stop();_timer.Start();
    }
    private async Task RefreshAsync()
    {
        if(_closed||_saving||_previewRunning)return;
        _previewRunning=true;
        long revision=_previewRevision;
        var settings=CaptureSettings();
        UpdateMovementControls();
        SharpImage? frame=null;
        try
        {
            // A small snapshot avoids a frame selection change disposing the worker's input.
            frame=_selectedFrame?.Clone(ctx=>
            {
                if(_selectedFrame!.Width>1400||_selectedFrame.Height>1400)
                    ctx.Resize(new SixLabors.ImageSharp.Processing.ResizeOptions{Size=new SixLabors.ImageSharp.Size(1400,1400),Mode=SixLabors.ImageSharp.Processing.ResizeMode.Max});
            });
            var bitmap=await Task.Run(()=>
            {
                using var image=Compose(true,settings,frame);
                return PreviewBitmap.FromRgba(image);
            });
            if(!_closed&&!_saving&&revision==_previewRevision)
            {
                _preview.Source=bitmap;DrawCaseGuide();
                _info.Text=$"Source: {_source.Width} × {_source.Height}\nZoom: {settings.Zoom:F2}×";
            }
        }
        catch(Exception ex){if(!_closed&&revision==_previewRevision)_frameInfo.Text=ex.Message;}
        finally
        {
            frame?.Dispose();_previewRunning=false;
            if(_closed)_previewSource.Dispose();
            else if(!_saving&&revision!=_previewRevision){_timer.Stop();_timer.Start();}
        }
    }
    private async Task SaveAsync(DockPanel root)
    {
        if(_saving||_closed)return;
        if(_frameOnly&&_selectedFrame is null){MessageBox.Show(this,"Select a frame first.",Title,MessageBoxButton.OK,MessageBoxImage.Warning);return;}
        _saving=true;_timer.Stop();root.IsEnabled=false;
        var settings=CaptureSettings();
        // The disabled editor and blocked window closing keep the full-resolution inputs alive.
        var frame=_selectedFrame;
        try
        {
            await Task.Run(()=>
            {
                using var image=Compose(false,settings,frame);
                image.Save(_output,new PngEncoder());
            });
            _saving=false;DialogResult=true;
        }
        catch(Exception ex){MessageBox.Show(this,ex.Message,Title,MessageBoxButton.OK,MessageBoxImage.Warning);}
        finally{_saving=false;if(!_closed){root.IsEnabled=true;Queue();}}
    }
}
