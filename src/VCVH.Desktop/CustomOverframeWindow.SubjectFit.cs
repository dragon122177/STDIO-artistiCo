using System.Windows;
using VCVH.Core.Imaging;

namespace VCVH.Desktop;

public partial class CustomOverframeWindow
{
    private SubjectFit _subjectFit = SubjectFit.ArtWindowCover;

    private void UpdateSubjectFitLabel()
    {
        SubjectFitText.Text = _subjectFit switch
        {
            SubjectFit.CanvasFit => "Subject: Fit (Contain) — full canvas",
            SubjectFit.CanvasStretch => "Subject: Fill (Stretch) — full canvas",
            _ => "Subject: Art Cover"
        };
    }

    private async Task SetSubjectFitAsync(SubjectFit fit, bool resetScale)
    {
        if (_busy || _dragging || _subjectSource is null || _subjectMask is null) return;
        _subjectFit = fit;
        _offsetX = _offsetY = 0;
        if (resetScale)
        {
            _subjectScale = 1f;
            _updatingBgPanSliders = true;
            try { ArtScaleSlider.Value = 1; }
            finally { _updatingBgPanSliders = false; }
            UpdateArtScaleLabel();
        }
        UpdateSubjectFitLabel();
        await RecomposeAfterSubjectTransformAsync("Updating subject placement…");
    }

    private async void CenterSubject_Click(object sender, RoutedEventArgs e)
        => await SetSubjectFitAsync(_subjectFit,false);
    private async void CoverSubject_Click(object sender, RoutedEventArgs e)
        => await SetSubjectFitAsync(SubjectFit.ArtWindowCover,true);
    private async void FitSubject_Click(object sender, RoutedEventArgs e)
        => await SetSubjectFitAsync(SubjectFit.CanvasFit,true);
    private async void StretchSubject_Click(object sender, RoutedEventArgs e)
        => await SetSubjectFitAsync(SubjectFit.CanvasStretch,true);
}
