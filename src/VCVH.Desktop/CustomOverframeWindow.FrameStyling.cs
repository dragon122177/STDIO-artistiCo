using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using SixLabors.ImageSharp.Formats.Png;
using VCVH.Core.Backup;
using VCVH.Core.Imaging;

namespace VCVH.Desktop;

public partial class CustomOverframeWindow
{
    private FrameAppearanceSettings _frameAppearance = new() { ColorMode = FrameColorMode.LuminanceTint };
    private Image<Rgba32>? _frameTextureImage;
    private byte[]? _frameTexturePng;
    private DispatcherTimer? _framePreviewTimer;
    private bool _restoringFrameControls;

    private void InitializeFrameStyling()
    {
        _framePreviewTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(160) };
        _framePreviewTimer.Tick += async (_, _) =>
        {
            if (_busy || _dragging || _loadingStage || Mouse.LeftButton == MouseButtonState.Pressed) return;
            _framePreviewTimer.Stop();
            if (IsLoaded) await RefreshExtraPreview("Frame styling updated.");
        };
        foreach (var slider in new[] { FrameRedSlider, FrameGreenSlider, FrameBlueSlider })
            slider.ValueChanged += (_, _) =>
            {
                if (!_restoringFrameControls) FrameFilterBox.IsChecked = true;
                FrameControlsChanged();
            };
        foreach (var slider in new[] { FrameMixSlider, FrameTextureOpacitySlider, FrameTextureScaleSlider })
            slider.ValueChanged += (_, _) => FrameControlsChanged();
        FrameColorModeBox.SelectionChanged += (_, _) => FrameControlsChanged();
        FrameFilterBox.Checked += (_, _) => FrameControlsChanged();
        FrameFilterBox.Unchecked += (_, _) => FrameControlsChanged();
        FrameTextureBox.Checked += (_, _) => FrameControlsChanged();
        FrameTextureBox.Unchecked += (_, _) => FrameControlsChanged();
        FrameBlendBox.SelectionChanged += (_, _) => FrameControlsChanged();
        FrameTextureFitBox.SelectionChanged += (_, _) => FrameControlsChanged();
        TrimTexturePaddingBox.Checked += (_, _) => FrameControlsChanged();
        TrimTexturePaddingBox.Unchecked += (_, _) => FrameControlsChanged();
        FramePresetBox.SelectionChanged += (_, _) => ApplyFramePreset();
        FrameTextureScaleSlider.IsEnabled = false;
    }

    private void FrameControlsChanged()
    {
        if (_restoringFrameControls) return;
        _frameAppearance = new FrameAppearanceSettings
        {
            ColorMode = (FrameColorMode)Math.Max(0, FrameColorModeBox.SelectedIndex),
            FilterEnabled = FrameFilterBox.IsChecked == true,
            Red = (int)FrameRedSlider.Value, Green = (int)FrameGreenSlider.Value, Blue = (int)FrameBlueSlider.Value,
            Mix = (int)FrameMixSlider.Value,
            TextureEnabled = FrameTextureBox.IsChecked == true,
            TextureOpacity = (int)FrameTextureOpacitySlider.Value, TextureScale = (int)FrameTextureScaleSlider.Value,
            Blend = (FrameBlendMode)Math.Max(0, FrameBlendBox.SelectedIndex),
            TextureFit = (FrameTextureFit)Math.Max(0, FrameTextureFitBox.SelectedIndex),
            TrimTexturePadding = TrimTexturePaddingBox.IsChecked == true
        }.Normalize();
        FrameTextureScaleSlider.IsEnabled = _frameAppearance.TextureFit != FrameTextureFit.Stretch;
        QueueFramePreview();
    }

    private void QueueFramePreview()
    {
        if (!IsLoaded || _loadingStage || _framePreviewTimer is null) return;
        _framePreviewTimer.Stop();
        _framePreviewTimer.Start();
    }

    private void ShowFrameControls(FrameAppearanceSettings value)
    {
        _frameAppearance = value.Normalize();
        _restoringFrameControls = true;
        try
        {
            FrameColorModeBox.SelectedIndex = (int)_frameAppearance.ColorMode;
            FrameFilterBox.IsChecked = _frameAppearance.FilterEnabled;
            FrameRedSlider.Value = _frameAppearance.Red;
            FrameGreenSlider.Value = _frameAppearance.Green;
            FrameBlueSlider.Value = _frameAppearance.Blue;
            FrameMixSlider.Value = _frameAppearance.Mix;
            FrameTextureBox.IsChecked = _frameAppearance.TextureEnabled;
            FrameTextureOpacitySlider.Value = _frameAppearance.TextureOpacity;
            FrameTextureScaleSlider.Value = _frameAppearance.TextureScale;
            FrameBlendBox.SelectedIndex = (int)_frameAppearance.Blend;
            FrameTextureFitBox.SelectedIndex = (int)_frameAppearance.TextureFit;
            TrimTexturePaddingBox.IsChecked = _frameAppearance.TrimTexturePadding;
            FrameTextureScaleSlider.IsEnabled = _frameAppearance.TextureFit != FrameTextureFit.Stretch;
            FramePresetBox.SelectedIndex = 0;
        }
        finally { _restoringFrameControls = false; }
    }

    private void RestoreFrameStyling(CustomOverframeStageState stage)
    {
        _framePreviewTimer?.Stop();
        _frameTextureImage?.Dispose();
        _frameTextureImage = null;
        _frameTexturePng = null;
        if (stage.FrameTexturePng is { Length: > 0 and <= 4_000_000 } png)
        {
            try { _frameTextureImage = SafeImage.Load<Rgba32>(png); _frameTexturePng = png; }
            catch { /* retain the editable draft without an invalid optional texture */ }
        }
        var settings = stage.FrameAppearance ?? new FrameAppearanceSettings();
        ShowFrameControls(settings with { TextureEnabled = settings.TextureEnabled && _frameTextureImage is not null });
        FrameTextureName.Text = _frameTextureImage is null ? "No texture selected" : "Saved frame texture";
    }

    private void ApplyFramePreset()
    {
        if (_restoringFrameControls || FramePresetBox.SelectedIndex <= 0) return;
        var (r,g,b) = FramePresetBox.SelectedIndex switch
        {
            1 => (125,100,75), 2 => (78,106,140), 3 => (130,75,150),
            4 => (145,117,55), 5 => (60,160,65), 6 => (160,65,72),
            7 => (35,110,200), 8 => (185,28,165), 9 => (118,126,140), 10 => (24,26,30), _ => (100,100,100)
        };
        ShowFrameControls(_frameAppearance with { ColorMode = FramePresetBox.SelectedIndex <= 6 ? FrameColorMode.Multiply : FrameColorMode.LuminanceTint, FilterEnabled = true, Red = r, Green = g, Blue = b, Mix = 100 });
        QueueFramePreview();
    }

    private async void PickFrameTexture_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _dragging) return;
        var dialog = new OpenFileDialog { Filter = "Images|*.png;*.jpg;*.jpeg;*.webp;*.bmp|PNG|*.png", CheckFileExists = true };
        if (dialog.ShowDialog(this) != true) return;
        SetBusy(true);
        try
        {
            var bytes = await Task.Run(() =>
            {
                using var image = SafeImage.Load<Rgba32>(dialog.FileName);
                if (image.Width > 704 || image.Height > 1024)
                    image.Mutate(ctx => ctx.Resize(new ResizeOptions
                    {
                        Size = new SixLabors.ImageSharp.Size(704,1024),
                        Mode = SixLabors.ImageSharp.Processing.ResizeMode.Max,
                        Sampler = KnownResamplers.Lanczos3
                    }));
                using var ms = new MemoryStream();
                image.Save(ms, new PngEncoder());
                if (ms.Length > 4_000_000) throw new InvalidDataException("Texture exceeds editable layer limit.");
                return ms.ToArray();
            });
            var next = SafeImage.Load<Rgba32>(bytes);
            _frameTextureImage?.Dispose();
            _frameTextureImage = next;
            _frameTexturePng = bytes;
            ShowFrameControls(_frameAppearance with { TextureEnabled = true });
            FrameTextureName.Text = Path.GetFileName(dialog.FileName);
            StatusText.Text = "Frame texture loaded.";
            QueueFramePreview();
        }
        catch (Exception ex) { StatusText.Text = "Texture load failed: " + ex.Message; }
        finally { SetBusy(false); }
    }

    private void ResetFrameRgb_Click(object sender, RoutedEventArgs e)
    {
        ShowFrameControls(_frameAppearance with { FilterEnabled = false, Red=100,Green=100,Blue=100,Mix=100 });
        QueueFramePreview();
    }

    private void ResetFrameTexture_Click(object sender, RoutedEventArgs e)
    {
        _frameTextureImage?.Dispose(); _frameTextureImage = null; _frameTexturePng = null;
        FrameTextureName.Text = "No texture selected";
        ShowFrameControls(_frameAppearance with { TextureEnabled=false,TextureOpacity=50,TextureScale=100,Blend=FrameBlendMode.Normal,TextureFit=FrameTextureFit.Stretch,TrimTexturePadding=true });
        QueueFramePreview();
    }

    private void ResetFrameAll_Click(object sender, RoutedEventArgs e)
    {
        RestoreFrameStyling(new CustomOverframeStageState());
        QueueFramePreview();
    }

    private void CleanupFrameStyling()
    {
        _framePreviewTimer?.Stop();
        _frameTextureImage?.Dispose();
        _frameTextureImage = null;
    }
}
