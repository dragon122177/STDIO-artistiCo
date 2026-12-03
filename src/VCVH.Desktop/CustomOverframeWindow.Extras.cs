using System.IO;
using System.Windows;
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
    private bool _stretchBackground, _customLore;
    private string _loreColor = "EADDBF";
    private int _loreOpacity = 100;
    private byte[]? _lorePng;
    private Image<Rgba32>? _loreImage;

    private CustomCompositionOptions SnapshotCustomOptions() =>
        new(_stretchBackground, _customLore, new Rgba32(Convert.ToByte(_loreColor[..2],16), Convert.ToByte(_loreColor.Substring(2,2),16), Convert.ToByte(_loreColor.Substring(4,2),16), 255), _loreOpacity / 100f, _loreImage, _frameAppearance, _frameTextureImage, _subjectFit);

    private void RestoreCustomOptions(CustomOverframeStageState stage)
    {
        _stretchBackground = stage.BackgroundStretch;
        _subjectFit = Enum.IsDefined(stage.SubjectFit) ? stage.SubjectFit : SubjectFit.ArtWindowCover;
        UpdateSubjectFitLabel();
        _customLore = stage.CustomLore;
        _loreColor = IsHex(stage.LoreColor) ? stage.LoreColor : "EADDBF";
        _loreOpacity = Math.Clamp(stage.LoreOpacity, 0, 100);
        _loreImage?.Dispose();
        _loreImage = null;
        _lorePng = null;
        if (stage.LorePng is { Length: > 0 and <= 4_000_000 } png)
        {
            try { _loreImage = SafeImage.Load<Rgba32>(png); _lorePng = png; }
            catch { /* preserve existing subject and background */ }
        }
        CustomLoreBox.IsChecked = _customLore;
        LoreColorBox.Text = _loreColor;
        LoreOpacitySlider.Value = _loreOpacity;
        LoreSourceText.Text = _loreImage is null ? "Default colored lore" : "Saved custom PNG";
        RestoreFrameStyling(stage);
    }

    private static bool IsHex(string? value) =>
        value is { Length: 6 } && value.All(Uri.IsHexDigit);

    private async Task RefreshExtraPreview(string status)
    {
        SetBusy(true);
        try
        {
            if (_subjectSource is not null && _subjectMask is not null) await RecomposePreviewAsync();
            else await ShowBackgroundOnlyPreviewAsync();
            StatusText.Text = status;
        }
        catch (Exception ex) { StatusText.Text = "Preview failed: " + ex.Message; }
        finally { SetBusy(false); }
    }

    private async void CenterBackground_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _dragging) return;
        _backgroundOffsetX = _backgroundOffsetY = 0;
        _updatingBgPanSliders = true;
        try { BgPanHSlider.Value = BgPanVSlider.Value = 0; }
        finally { _updatingBgPanSliders = false; }
        UpdateBackgroundTransformLabels();
        await RefreshExtraPreview("Background centered.");
    }

    private async void FitBackground_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _dragging) return;
        ResetBackgroundPlacement();
        await RefreshExtraPreview("Fit (Cover): proportions preserved.");
    }

    private async void StretchBackground_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _dragging || _backgroundSource is null) return;
        ResetBackgroundPlacement();
        _stretchBackground = true;
        await RefreshExtraPreview("Fill (Stretch): complete 704×1024 canvas covered; lore remains independent.");
    }

    private bool ReadLoreControls()
    {
        var hex = LoreColorBox.Text.Trim().TrimStart('#');
        if (!IsHex(hex))
        {
            StatusText.Text = "Enter a six-digit RGB color.";
            return false;
        }
        _loreColor = hex.ToUpperInvariant();
        _loreOpacity = (int)LoreOpacitySlider.Value;
        _customLore = CustomLoreBox.IsChecked == true;
        return true;
    }

    private async void UpdateLore_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _dragging || !ReadLoreControls()) return;
        await RefreshExtraPreview("Lore settings updated.");
    }

    private async void PickLore_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _dragging || !ReadLoreControls()) return;
        var dialog = new OpenFileDialog { Filter = "PNG (*.png)|*.png", CheckFileExists = true };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            using var image = SafeImage.Load<Rgba32>(dialog.FileName);
            using var resized = image.Clone(ctx => ctx.Resize(new ResizeOptions
            {
                Size = new SixLabors.ImageSharp.Size(704, 1024), Mode = SixLabors.ImageSharp.Processing.ResizeMode.Max,
                Sampler = KnownResamplers.Lanczos3
            }));
            using var ms = new MemoryStream();
            resized.Save(ms, new PngEncoder());
            var bytes = ms.ToArray();
            if (bytes.Length > 4_000_000) throw new InvalidDataException("Lore PNG exceeds the editable layer size limit.");
            var next = resized.Clone();
            _loreImage?.Dispose();
            _loreImage = next;
            _lorePng = bytes;
            _customLore = true;
            CustomLoreBox.IsChecked = true;
            LoreSourceText.Text = Path.GetFileName(dialog.FileName);
            await RefreshExtraPreview("Custom lore PNG loaded.");
        }
        catch (Exception ex) { StatusText.Text = "Lore load failed: " + ex.Message; }
    }

    private async void ResetLore_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _dragging) return;
        _loreImage?.Dispose();
        _loreImage = null;
        _lorePng = null;
        _loreColor = "EADDBF";
        _loreOpacity = 100;
        _customLore = false;
        CustomLoreBox.IsChecked = false;
        LoreColorBox.Text = _loreColor;
        LoreOpacitySlider.Value = 100;
        LoreSourceText.Text = "Default colored lore";
        await RefreshExtraPreview("Original lore restored.");
    }

    private async void ExportComposition_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _dragging || _subjectSource is null || _subjectMask is null || !ReadLoreControls()) return;
        var dialog = new SaveFileDialog { Filter = "PNG (*.png)|*.png", FileName = "VCVH-Composition.png", AddExtension = true };
        if (dialog.ShowDialog(this) != true) return;
        SetBusy(true);
        try { await RecomposePreviewAsync(); File.Copy(_composedTempPath!, dialog.FileName, true); StatusText.Text = "Composition exported."; }
        catch (Exception ex) { StatusText.Text = "Export failed: " + ex.Message; }
        finally { SetBusy(false); }
    }

    private void ExportFrame_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _dragging) return;
        var dialog = new SaveFileDialog { Filter = "PNG (*.png)|*.png", FileName = "VCVH-Frame.png", AddExtension = true };
        if (dialog.ShowDialog(this) != true) return;
        try { using var image = OverFrameAutoArtComposer.CreateStyledFrame(GetSelectedFrameStyle(), SnapshotCustomOptions()); image.Save(dialog.FileName, new PngEncoder()); StatusText.Text = "Frame exported."; }
        catch (Exception ex) { StatusText.Text = "Export failed: " + ex.Message; }
    }
}
