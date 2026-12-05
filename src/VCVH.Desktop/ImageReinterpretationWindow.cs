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
    private SharpImage? _source, _filtered;
    private BitmapSource? _originalPreview, _filteredPreview;
    private bool _busy;
    private readonly ComboBox _mode=new(){MinWidth=180,IsEnabled=false};
    private readonly Button _reference=new(){IsEnabled=false};
    private readonly TextBlock _metrics=new(){TextWrapping=TextWrapping.Wrap};
    private ImageRestorationMode SelectedMode=>(ImageRestorationMode)Math.Clamp(_mode.SelectedIndex,0,2);
    private readonly WpfImage _preview = new() { Stretch = Stretch.Uniform };
    private readonly CheckBox _enabled = new() { Content = Loc.T("restoration.compare"), IsChecked = true, IsEnabled = false, Margin = new Thickness(0,4,0,8) };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,8,0,8) };
    private readonly Button _save = new() { Content = Loc.T("restoration.save"), IsEnabled = false, Padding = new Thickness(12,5,12,5), Margin = new Thickness(0,0,8,0) };
    private readonly Button _close = new() { Content = Loc.T("common.close"), IsCancel = true, Padding = new Thickness(12,5,12,5) };

    public ImageReinterpretationWindow(Window owner, string input)
    {
        Owner = owner; _input = input;
        Title = Loc.T("restoration.title");
        Width = 920; Height = 790; MinWidth = 480; MinHeight = 380;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = owner.Background; Foreground = owner.Foreground;
        var root = new DockPanel { Margin = new Thickness(16) };
        var top = new StackPanel();
        top.Children.Add(new TextBlock { Text = Path.GetFileName(input), FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        top.Children.Add(new TextBlock { Text = Loc.T("restoration.help"), TextWrapping = TextWrapping.Wrap });
        _mode.ItemsSource=new[]{Loc.T("restoration.detail"),Loc.T("restoration.denoise"),Loc.T("restoration.fidelity")};_mode.SelectedIndex=2;
        _reference.Content=Loc.T("restoration.reference");var modes=new WrapPanel();modes.Children.Add(_mode);modes.Children.Add(_reference);top.Children.Add(modes);
        top.Children.Add(_enabled);
        DockPanel.SetDock(top,Dock.Top); root.Children.Add(top);
        var bottom = new StackPanel();
        bottom.Children.Add(_status);bottom.Children.Add(_metrics);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        actions.Children.Add(_save); actions.Children.Add(_close); bottom.Children.Add(actions);
        DockPanel.SetDock(bottom,Dock.Bottom); root.Children.Add(bottom);
        root.Children.Add(new Border { Background = Brushes.DimGray, Padding = new Thickness(8), Child = _preview });
        Content = root;
        _enabled.Checked += (_,_) => ShowPreview();
        _enabled.Unchecked += (_,_) => ShowPreview();
        _save.Click += async (_,_) => await SaveAsync();
        _mode.SelectionChanged+=async (_,_)=>{if(_source is not null&&!_busy)await RefreshAsync();};
        _reference.Click+=async (_,_)=>await CompareAsync();
        Closing += (_,e) => { if (_busy) e.Cancel = true; };
        Closed += (_,_) => { _source?.Dispose(); _filtered?.Dispose(); };
        Loaded += async (_,_) => await LoadAsync();
    }

    private void Busy(bool value)
    {
        _busy = value;
        _enabled.IsEnabled = !value && _filtered is not null;
        _save.IsEnabled = !value && _filtered is not null && _enabled.IsChecked == true;
        _close.IsEnabled = !value;_mode.IsEnabled=!value&&_source is not null;_reference.IsEnabled=!value&&_filtered is not null;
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
    private async Task LoadAsync()
    {
        Busy(true); _status.Text = Loc.T("restoration.working");var mode=SelectedMode;
        try
        {
            var prepared = await Task.Run(() =>
            {
                var source = ImageReinterpretation.Load(_input);
                SharpImage? filtered = null;
                try
                {
                    filtered = ImageRestoration.Render(source,mode);
                    return (Source:source, Filtered:filtered, Before:MakePreview(source), After:MakePreview(filtered));
                }
                catch { source.Dispose(); filtered?.Dispose(); throw; }
            });
            _source = prepared.Source; _filtered = prepared.Filtered;
            _originalPreview = prepared.Before; _filteredPreview = prepared.After;
            ShowPreview();
        }
        catch(Exception ex) { _status.Text = "Image preparation failed: " + ex.Message; }
        finally { Busy(false); }
    }
    private void ShowPreview()
    {
        if (_source is null || _filtered is null) return;
        bool enabled = _enabled.IsChecked == true;
        _preview.Source = enabled ? _filteredPreview : _originalPreview;
        _save.IsEnabled = !_busy && enabled;
        _status.Text=Loc.T("restoration.preview",_source.Width,_source.Height);
    }
    private async Task RefreshAsync()
    {
        if(_source is null||_busy)return;
        var source=_source;var mode=SelectedMode;Busy(true);_metrics.Text="";_status.Text=Loc.T("restoration.working");
        try
        {
            _filtered?.Dispose();_filtered=null;_filteredPreview=null;_preview.Source=_originalPreview;
            var prepared=await Task.Run(()=>{
                var image=ImageRestoration.Render(source,mode);
                try{return (Image:image,Preview:MakePreview(image));}catch{image.Dispose();throw;}
            });
            _filtered=prepared.Image;_filteredPreview=prepared.Preview;ShowPreview();
        }
        catch(Exception ex){_status.Text=ex.Message;}
        finally{Busy(false);}
    }
    private async Task CompareAsync()
    {
        if(_source is null||_filtered is null||_busy)return;
        var dialog=new OpenFileDialog{Title=Loc.T("restoration.reference"),Filter="Images|*.png;*.jpg;*.jpeg;*.bmp;*.webp",CheckFileExists=true};
        if(dialog.ShowDialog(this)!=true)return;
        var source=_source;var filtered=_filtered;Busy(true);_metrics.Text="";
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
        if (_busy || _filtered is null || _enabled.IsChecked != true) return;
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
            _status.Text = $"Saved verified {_source!.Width} × {_source.Height} PNG: {dialog.FileName}";
        }
        catch(Exception ex) { _status.Text = "Save failed: " + ex.Message; }
        finally { Busy(false); }
    }
}
