using System.IO;
using System.Windows;
using VCVH.Core.Backup;
using VCVH.Core.Imaging;
using SixLabors.ImageSharp.PixelFormats;

namespace VCVH.Desktop;

public partial class CustomOverframeWindow
{
    private async void RecoverInstalled_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _dragging) return;
        if (MessageBox.Show(this,
            "Recover the visible illustration as one movable layer? A finished composition cannot restore its separate original layers. Outside-frame artwork and pixels hidden by the frame or lore cannot be reconstructed. The installed file stays unchanged until Apply.",
            "Recover artwork", MessageBoxButton.OKCancel, MessageBoxImage.Information) != MessageBoxResult.OK) return;
        SetBusy(true);
        var temp = Path.Combine(VCVH.Core.Data.PortableStorage.TempDirectory, $"vcvh-recover-{Guid.NewGuid():N}.png");
        try
        {
            var style = GetSelectedFrameStyle();
            var recovered = await Task.Run(() =>
            {
                _overFrameService.ExtractCardArt(_gamePath, _card, temp);
                using var live = SafeImage.Load<Rgba32>(temp);
                return InstalledArtworkRecovery.Recover(live, style);
            });
            ResetSubjectPlacement();
            _subjectSource = recovered.Source;
            _subjectMask = recovered.Mask;
            _subjectIsFromCardArt = false;
            _subjectScale = 1f;
            _offsetX = 0;
            _offsetY = -OverFrameAutoArtComposer.GetSubjectPlacementBiasY(style);
            _updatingBgPanSliders = true;
            try { ArtScaleSlider.Value = 1; }
            finally { _updatingBgPanSliders = false; }
            UpdateArtScaleLabel();
            SubjectManualRadio.IsChecked = true;
            await RecomposePreviewAsync();
            PreviewHintText.Visibility = Visibility.Collapsed;
            StatusText.Text = "Recovered visible artwork. Drag or scale, select another source, or Apply.";
        }
        catch (Exception ex) { StatusText.Text = "Recovery unavailable: " + ex.Message; }
        finally
        {
            try { File.Delete(temp); } catch { }
            SetBusy(false);
        }
    }

    private async void ResetEditor_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _dragging) return;
        if (MessageBox.Show(this,
            "Reset the editable draft and use the original illustration backup, if available? This does not restore or change any installed files. Your saved composition remains until Apply.",
            "Reset editor", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        SetBusy(true);
        var temp = Path.Combine(VCVH.Core.Data.PortableStorage.TempDirectory, $"vcvh-reset-{Guid.NewGuid():N}.png");
        try
        {
            // This resolver requires clean illustration art and does not fall back to a flattened canvas.
            var source = await Task.Run(() =>
            {
                var label = _overFrameService.ResolveAutoCreateSourceArt(_gamePath, _card, temp);
                return (Image: SafeImage.Load<Rgba32>(temp), Label: label);
            });
            ResetSubjectPlacement();
            DisposeBackground();
            _backgroundSource = source.Image;
            _backgroundIsCardArt = true;
            RestoreCustomOptions(new CustomOverframeStageState());
            ResetBackgroundPlacement();
            SubjectAutoRadio.IsChecked = false;
            SubjectManualRadio.IsChecked = false;
            await ShowBackgroundOnlyPreviewAsync();
            StatusText.Text = $"Draft reset ({source.Label}). Pick or auto-detect a subject. No installed files changed.";
        }
        catch (Exception ex) { StatusText.Text = "Original unavailable: " + ex.Message + " — installed artwork is unchanged."; }
        finally
        {
            try { File.Delete(temp); } catch { }
            SetBusy(false);
        }
    }
}
