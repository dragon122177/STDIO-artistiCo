using VCVH.Desktop.Localization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Processing;
using VCVH.Core.Imaging;
using SharpImage = SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.Rgba32>;
using WpfImage = System.Windows.Controls.Image;

namespace VCVH.Desktop;

internal sealed class ImageReinterpretationWindow : Window
{
    private readonly string _input;
    private SharpImage? _source, _prepared, _filtered;
    private readonly ArtUpscaleService _neural = new(preferGpu:true);
    private readonly ComboBox _size = new(){MinWidth=115,IsEnabled=false};
    private readonly ComboBox _strength = new(){MinWidth=90,IsEnabled=false};
    private bool Neural => _mode.SelectedIndex == 3;
    private int MaxSide => new[]{0,256,512,1024,2048}[Math.Clamp(_size.SelectedIndex,0,4)];
    private bool CustomSize=>_size.SelectedIndex==5;
    private readonly TextBox _customWidth=new(){Width=70,Text="1024",Margin=new Thickness(4,0,4,0)};
    private readonly TextBox _customHeight=new(){Width=70,Text="1024",Margin=new Thickness(4,0,4,0)};
    private readonly CheckBox _keepAspect=new(){Content=Loc.T("restoration.keep_aspect"),IsChecked=true,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(4,0,8,0)};
    private readonly Button _applySize=new(){Content=Loc.T("restoration.apply_size"),Padding=new Thickness(8,2,8,2)};
    private readonly WrapPanel _customPanel=new(){Visibility=Visibility.Collapsed,Margin=new Thickness(0,5,0,0)};
    private bool _sizeDirty;
    private void UpdateSizeControls()
    {
        _customPanel.Visibility=CustomSize?Visibility.Visible:Visibility.Collapsed;
        _customPanel.IsEnabled=!_busy&&_source is not null;
    }
    private void CustomChanged()
    {
        if(!CustomSize)return;
        _sizeDirty=true;
        _save.IsEnabled=false;
        _reference.IsEnabled=false;
        _status.Text=Loc.T("restoration.size_pending");
    }
    private double Strength => new[]{.25,.5,1.0}[Math.Clamp(_strength.SelectedIndex,0,2)];
    private BitmapSource? _originalPreview, _filteredPreview;
    private bool _busy;
    private CancellationTokenSource? _processing;
    private double _processingSeconds;
    private readonly TextBlock _diagnostics=new(){TextWrapping=TextWrapping.Wrap};
    private readonly Button _cancelWork=new(){Content=Loc.T("restoration.cancel_work"),IsEnabled=false,Margin=new Thickness(0,0,8,0)};
    private readonly ComboBox _mode=new(){MinWidth=180,IsEnabled=false};
    private readonly Button _reference=new(){IsEnabled=false};
    private readonly TextBlock _metrics=new(){TextWrapping=TextWrapping.Wrap};
    private RestorationProfile SelectedMode=>(RestorationProfile)Math.Clamp(_mode.SelectedIndex,0,3);
    private readonly WpfImage _preview = new() { Stretch = Stretch.Uniform };
    private readonly WpfImage _before = new(){Stretch=Stretch.Uniform},_after=new(){Stretch=Stretch.Uniform};
    private readonly Grid _comparison=new(){Visibility=Visibility.Collapsed};
    private readonly CheckBox _sideBySide=new(){Content=Loc.T("restoration.side_by_side"),IsEnabled=false,Margin=new Thickness(0,4,0,8)};
    private readonly CheckBox _enabled = new() { Content = Loc.T("restoration.compare"), IsChecked = true, IsEnabled = false, Margin = new Thickness(0,4,0,8) };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,8,0,8) };
    private readonly Button _save = new() { Content = Loc.T("restoration.save"), IsEnabled = false, Padding = new Thickness(12,5,12,5), Margin = new Thickness(0,0,8,0) };
    private readonly Button _close = new() { Content = Loc.T("common.close"), IsCancel = true, Padding = new Thickness(12,5,12,5) };

    public ImageReinterpretationWindow(Window owner, string input)
    {
        Owner = owner; _input = input;
        Title = Loc.T("restoration.title");
        Width=Math.Min(1120,SystemParameters.WorkArea.Width*.94);Height=Math.Min(790,SystemParameters.WorkArea.Height*.92);MinWidth=Math.Min(480,Width);MinHeight=Math.Min(380,Height);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = owner.Background; Foreground = owner.Foreground;
        var root = new DockPanel { Margin = new Thickness(16) };
        var top = new StackPanel();
        top.Children.Add(new TextBlock { Text = Path.GetFileName(input), FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        top.Children.Add(new TextBlock { Text = Loc.T("restoration.help"), TextWrapping = TextWrapping.Wrap });
        _mode.ItemsSource=new[]{Loc.T("restoration.detail"),Loc.T("restoration.denoise"),Loc.T("restoration.fidelity"),Loc.T("restoration.neural")};_mode.SelectedIndex=1;
        _size.ItemsSource=new[]{Loc.T("restoration.original_size"),"256 px","512 px","1024 px","2048 px",Loc.T("restoration.custom_size")};_size.SelectedIndex=0;
        _strength.ItemsSource=new[]{"25%","50%","100%"};_strength.SelectedIndex=1;
        _reference.Content=Loc.T("restoration.reference");var modes=new WrapPanel();modes.Children.Add(_mode);modes.Children.Add(new TextBlock{Text=Loc.T("restoration.max_side"),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(6,0,4,0)});modes.Children.Add(_size);modes.Children.Add(new TextBlock{Text=Loc.T("restoration.strength"),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(6,0,4,0)});modes.Children.Add(_strength);modes.Children.Add(_reference);top.Children.Add(modes);
        _customPanel.Children.Add(new TextBlock{Text=Loc.T("restoration.width"),VerticalAlignment=VerticalAlignment.Center});
        _customPanel.Children.Add(_customWidth);
        _customPanel.Children.Add(new TextBlock{Text=Loc.T("restoration.height"),VerticalAlignment=VerticalAlignment.Center});
        _customPanel.Children.Add(_customHeight);_customPanel.Children.Add(_keepAspect);_customPanel.Children.Add(_applySize);
        top.Children.Add(_customPanel);
        var viewOptions=new WrapPanel();viewOptions.Children.Add(_enabled);viewOptions.Children.Add(_sideBySide);top.Children.Add(viewOptions);
        DockPanel.SetDock(top,Dock.Top); root.Children.Add(top);
        var bottom = new StackPanel();
        bottom.Children.Add(_status);bottom.Children.Add(_diagnostics);bottom.Children.Add(_metrics);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        actions.Children.Add(_save); actions.Children.Add(_cancelWork); actions.Children.Add(_close); bottom.Children.Add(actions);
        DockPanel.SetDock(bottom,Dock.Bottom); root.Children.Add(bottom);
        var host=new Grid();host.Children.Add(_preview);
        _comparison.ColumnDefinitions.Add(new ColumnDefinition());_comparison.ColumnDefinitions.Add(new ColumnDefinition());
        var left=ComparisonPane(Loc.T("restoration.before"),_before);var right=ComparisonPane(Loc.T("restoration.after"),_after);Grid.SetColumn(right,1);_comparison.Children.Add(left);_comparison.Children.Add(right);host.Children.Add(_comparison);
        root.Children.Add(new Border { Background = Brushes.DimGray, Padding = new Thickness(8), Child = host });
        Content = root;
        _enabled.Checked += (_,_) => ShowPreview();
        _enabled.Unchecked += (_,_) => ShowPreview();
        _sideBySide.Checked+=(_,_)=>ShowPreview();_sideBySide.Unchecked+=(_,_)=>ShowPreview();
        _cancelWork.Click+=(_,_)=>{_processing?.Cancel();_cancelWork.IsEnabled=false;_status.Text=Loc.T("restoration.cancelling");};
        _save.Click += async (_,_) => await SaveAsync();
        _mode.SelectionChanged+=async (_,_)=>{if(_source is not null&&!_busy)await RefreshAsync();};
        _size.SelectionChanged+=async (_,_)=>{
            UpdateSizeControls();
            if(CustomSize){CustomChanged();return;}
            _sizeDirty=false;
            if(_source is not null&&!_busy)await RefreshAsync();
        };
        _customWidth.TextChanged+=(_,_)=>CustomChanged();_customHeight.TextChanged+=(_,_)=>CustomChanged();
        _keepAspect.Checked+=(_,_)=>CustomChanged();_keepAspect.Unchecked+=(_,_)=>CustomChanged();
        _applySize.Click+=async (_,_)=>await RefreshAsync();
        _strength.SelectionChanged+=async (_,_)=>{if(_source is not null&&!_busy&&Neural)await RefreshAsync();};
        _reference.Click+=async (_,_)=>await CompareAsync();
        Closing += (_,e) => { if (_busy) e.Cancel = true; };
        Closed += (_,_) => { _source?.Dispose(); _prepared?.Dispose(); _filtered?.Dispose(); _neural.Dispose(); };
        Loaded += async (_,_) => await LoadAsync();
    }

    private static FrameworkElement ComparisonPane(string title,WpfImage image)
    {
        var pane=new DockPanel{Margin=new Thickness(4)};var label=new TextBlock{Text=title,FontWeight=FontWeights.SemiBold,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,0,0,6)};DockPanel.SetDock(label,Dock.Top);pane.Children.Add(label);pane.Children.Add(image);return pane;
    }
    private bool CanSave=>!_sizeDirty&&_filtered is not null&&(_enabled.IsChecked==true||_sideBySide.IsChecked==true);
    private void Busy(bool value)
    {
        _busy = value;
        _cancelWork.IsEnabled=value&&_processing is not null&&!_processing.IsCancellationRequested;
        _enabled.IsEnabled=!value&&_filtered is not null&&_sideBySide.IsChecked!=true;
        _sideBySide.IsEnabled=!value&&_filtered is not null;
        _save.IsEnabled=!value&&CanSave;
        _close.IsEnabled = !value;_mode.IsEnabled=!value&&_source is not null;_reference.IsEnabled=!value&&!_sizeDirty&&_filtered is not null;_size.IsEnabled=!value&&_source is not null;_strength.IsEnabled=!value&&_source is not null&&Neural;UpdateSizeControls();
    }
    private static BitmapSource MakePreview(SharpImage image)
    {
        using var small = image.Clone(ctx =>
        {
            if (image.Width > 1200 || image.Height > 1200)
                ctx.Resize(new ResizeOptions { Size = new SixLabors.ImageSharp.Size(1200,1200), Mode = SixLabors.ImageSharp.Processing.ResizeMode.Max, Sampler = KnownResamplers.Lanczos3 });
        });
        using var stream = new MemoryStream();
        small.Save(stream,new PngEncoder());
        stream.Position = 0;
        var bitmap = new BitmapImage();
        bitmap.BeginInit(); bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.StreamSource = stream; bitmap.EndInit(); bitmap.Freeze();
        return bitmap;
    }
    private void ShowDiagnostics(RestorationDiagnostics.Report report)
    {
        _diagnostics.Text=Loc.T("restoration.diagnostics",report.ChangedVisiblePixels,report.VisiblePixels,report.ChangedPercent,report.MeanVisibleRgbDifference,report.MaxVisibleRgbDifference,report.AlphaDifferences,report.ProtectedPixelDifferences);
        if(report.ChangedVisiblePixels==0)_diagnostics.Text+="\n"+Loc.T("restoration.no_change");
    }
    private async Task LoadAsync()
    {
        using var cts=new CancellationTokenSource();_processing=cts;Busy(true); _status.Text = Loc.T("restoration.working");var mode=SelectedMode;
        var watch=System.Diagnostics.Stopwatch.StartNew();
        try
        {
            var prepared = await Task.Run(() =>
            {
                var source = ImageReinterpretation.Load(_input);
                SharpImage? filtered = null;
                try
                {
                    filtered = UnifiedImageRestoration.Render(source,mode,cancellationToken:cts.Token);
                    var report=RestorationDiagnostics.Measure(source,filtered,cts.Token);
                    RestorationDiagnostics.VerifyProtection(report);
                    return (Source:source, Filtered:filtered, Before:MakePreview(source), After:MakePreview(filtered), Report:report);
                }
                catch { source.Dispose(); filtered?.Dispose(); throw; }
            });
            _processingSeconds=watch.Elapsed.TotalSeconds;
            _source = prepared.Source; _prepared = _source.Clone(); _filtered = prepared.Filtered;
            _originalPreview = prepared.Before; _filteredPreview = prepared.After;
            ShowDiagnostics(prepared.Report);ShowPreview();
        }
        catch(OperationCanceledException){_status.Text=Loc.T("restoration.cancelled");}
        catch(Exception ex) { _status.Text = "Image preparation failed: " + ex.Message; }
        finally { _processing=null;Busy(false); }
    }
    private void ShowPreview()
    {
        if (_source is null || _filtered is null) return;
        bool compare=_sideBySide.IsChecked==true;
        _comparison.Visibility=compare?Visibility.Visible:Visibility.Collapsed;_preview.Visibility=compare?Visibility.Collapsed:Visibility.Visible;
        _before.Source=compare?_originalPreview:null;_after.Source=compare?_filteredPreview:null;
        _preview.Source=_enabled.IsChecked==true?_filteredPreview:_originalPreview;
        _enabled.IsEnabled=!_busy&&!compare;_save.IsEnabled=!_busy&&CanSave;
        if(_sizeDirty){_status.Text=Loc.T("restoration.size_pending");return;}
        _status.Text=Loc.T("restoration.preview",_filtered.Width,_filtered.Height)+" · "+_mode.SelectedItem+" · "+(Neural?_neural.ExecutionDevice:"CPU")+" · "+Loc.T("restoration.elapsed",_processingSeconds);
    }
    private async Task RefreshAsync()
    {
        if(_source is null||_busy)return;
        var source=_source;var custom=CustomSize;int width=0,height=0;bool keepAspect=_keepAspect.IsChecked==true;
        if(custom)
        {
            if(!int.TryParse(_customWidth.Text,out width)||!int.TryParse(_customHeight.Text,out height))
            { _status.Text=Loc.T("restoration.invalid_size");return; }
            try{RestorationCanvas.Resolve(source.Size,width,height,keepAspect);}
            catch(ArgumentException){_status.Text=Loc.T("restoration.invalid_size");return;}
        }
        var mode=SelectedMode;var neural=Neural;var maxSide=MaxSide;var strength=Strength;using var cts=new CancellationTokenSource();_processing=cts;Busy(true);_metrics.Text="";_diagnostics.Text="";var watch=System.Diagnostics.Stopwatch.StartNew();_status.Text=Loc.T("restoration.working");
        try
        {
            _filtered?.Dispose();_filtered=null;_filteredPreview=null;_after.Source=null;_comparison.Visibility=Visibility.Collapsed;_preview.Visibility=Visibility.Visible;_preview.Source=_originalPreview;
            if(neural)
            {
                var progress=new Progress<string>(message=>_status.Text=message);
                await _neural.EnsureModelAsync(progress,cts.Token,explicitRequest:true);
            }
            var prepared=await Task.Run(()=>{
                var input=custom?RestorationCanvas.Prepare(source,width,height,keepAspect):NeuralImageRestoration.Prepare(source,maxSide);
                SharpImage? image=null;
                try
                {
                    image=UnifiedImageRestoration.Render(input,mode,_neural,strength,cts.Token);
                    var report=RestorationDiagnostics.Measure(input,image,cts.Token);
                    RestorationDiagnostics.VerifyProtection(report);
                    return (Input:input,Image:image,Before:MakePreview(input),Preview:MakePreview(image),Report:report);
                }
                catch{input.Dispose();image?.Dispose();throw;}
            });
            _processingSeconds=watch.Elapsed.TotalSeconds;
            _prepared?.Dispose();_prepared=prepared.Input;_originalPreview=prepared.Before;
            _filtered=prepared.Image;_filteredPreview=prepared.Preview;_sizeDirty=false;ShowDiagnostics(prepared.Report);ShowPreview();
        }
        catch(OperationCanceledException){_status.Text=Loc.T("restoration.cancelled");}
        catch(Exception ex){_status.Text=ex.Message;}
        finally{_processing=null;Busy(false);}
    }
    private async Task CompareAsync()
    {
        if(_source is null||_filtered is null||_busy||_sizeDirty)return;
        var dialog=new OpenFileDialog{Title=Loc.T("restoration.reference"),Filter="Images|*.png;*.jpg;*.jpeg;*.bmp;*.webp",CheckFileExists=true};
        if(dialog.ShowDialog(this)!=true)return;
        var source=_prepared!;var filtered=_filtered;Busy(true);_metrics.Text="";
        try
        {
            var pair=await Task.Run(()=>{
                using var reference=ImageReinterpretation.Load(dialog.FileName);
                return (Before:ImageRestoration.Compare(reference,source),After:ImageRestoration.Compare(reference,filtered));
            });
            _metrics.Text=Loc.T("restoration.metrics",pair.Before.Psnr,pair.After.Psnr,pair.Before.Ssim,pair.After.Ssim,pair.Before.AlphaDifferences,pair.After.AlphaDifferences,pair.After.Pixels);
        }
        catch(Exception ex){_metrics.Text=ex.Message;}
        finally{Busy(false);}
    }
    private async Task SaveAsync()
    {
        if (_busy || _filtered is null || !CanSave) return;
        var dialog = new SaveFileDialog
        {
            Filter = "PNG image (*.png)|*.png", DefaultExt = ".png", AddExtension = true,
            FileName = Path.GetFileNameWithoutExtension(_input) + "-reinterpreted.png",
            InitialDirectory = Path.GetDirectoryName(_input), OverwritePrompt = true
        };
        if (dialog.ShowDialog(this) != true) return;
        var filtered = _filtered;
        Busy(true); _status.Text = "Saving and verifying lossless PNG…";
        try
        {
            await Task.Run(() => ImageReinterpretation.SaveNewPng(filtered,dialog.FileName));
            _status.Text = $"Saved verified {filtered.Width} × {filtered.Height} PNG: {dialog.FileName}";
        }
        catch(Exception ex) { _status.Text = "Save failed: " + ex.Message; }
        finally { Busy(false); }
    }
}
