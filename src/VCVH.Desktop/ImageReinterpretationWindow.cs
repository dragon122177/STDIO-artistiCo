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
    private readonly WpfImage _preview = new() { Stretch = Stretch.Uniform };
    private readonly CheckBox _enabled = new() { Content = "Reinterpret pixels (gentle detail)", IsChecked = true, IsEnabled = false, Margin = new Thickness(0,4,0,8) };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,8,0,8) };
    private readonly Button _save = new() { Content = "Save as new PNG…", IsEnabled = false, Padding = new Thickness(12,5,12,5), Margin = new Thickness(0,0,8,0) };
    private readonly Button _close = new() { Content = "Close", IsCancel = true, Padding = new Thickness(12,5,12,5) };

    public ImageReinterpretationWindow(Window owner, string input)
    {
        Owner = owner; _input = input;
        Title = "Image reinterpretation — VCVH Studio Art";
        Width = 920; Height = 790; MinWidth = 480; MinHeight = 380;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = owner.Background; Foreground = owner.Foreground;
        var root = new DockPanel { Margin = new Thickness(16) };
        var top = new StackPanel();
        top.Children.Add(new TextBlock { Text = Path.GetFileName(input), FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        top.Children.Add(new TextBlock { Text = "Haar mid-frequency detail · Y + RGB · ±2 levels · alpha unchanged. Uncheck to compare the original.", TextWrapping = TextWrapping.Wrap });
        top.Children.Add(_enabled);
        DockPanel.SetDock(top,Dock.Top); root.Children.Add(top);
        var bottom = new StackPanel();
        bottom.Children.Add(_status);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        actions.Children.Add(_save); actions.Children.Add(_close); bottom.Children.Add(actions);
        DockPanel.SetDock(bottom,Dock.Bottom); root.Children.Add(bottom);
        root.Children.Add(new Border { Background = Brushes.DimGray, Padding = new Thickness(8), Child = _preview });
        Content = root;
        _enabled.Checked += (_,_) => ShowPreview();
        _enabled.Unchecked += (_,_) => ShowPreview();
        _save.Click += async (_,_) => await SaveAsync();
        Closing += (_,e) => { if (_busy) e.Cancel = true; };
        Closed += (_,_) => { _source?.Dispose(); _filtered?.Dispose(); };
        Loaded += async (_,_) => await LoadAsync();
    }

    private void Busy(bool value)
    {
        _busy = value;
        _enabled.IsEnabled = !value && _filtered is not null;
        _save.IsEnabled = !value && _filtered is not null && _enabled.IsChecked == true;
        _close.IsEnabled = !value;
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
        Busy(true); _status.Text = "Reading image and preparing full-resolution result…";
        try
        {
            var prepared = await Task.Run(() =>
            {
                var source = ImageReinterpretation.Load(_input);
                SharpImage? filtered = null;
                try
                {
                    filtered = ImageReinterpretation.Render(source,true);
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
        _status.Text = $"{_source.Width} × {_source.Height} px · {(enabled ? "Reinterpreted" : "Original")} preview · output stays at original size. Preview scaling is display-only.";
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
