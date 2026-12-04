using System.Diagnostics;
using System.Windows;
namespace VCVH.Desktop;
public partial class MainWindow
{
    private void RefreshPerformance_Click(object sender,RoutedEventArgs e)
    {
        using var process=Process.GetCurrentProcess();process.Refresh();
        var m=_thumbnailCache.Metrics;
        PerformanceMetricsText.Text=$"Process RAM: {process.WorkingSet64/1048576d:N1} MiB · managed heap: {GC.GetTotalMemory(false)/1048576d:N1} MiB\nCached thumbnails: {m.Count}/384 · active decoders: {m.Active} · cache hits: {m.Hits:N0} · misses: {m.Misses:N0}";
        PerformanceSyncText.Text=_lastSyncReport;
    }
    private void ClearPerformanceCache_Click(object sender,RoutedEventArgs e)
    {
        if(_uiBusyDepth>0)return;
        _thumbnailCache.Clear();_cardArtThumbLoader.CancelAndReloadVisible();_ofCardThumbLoader.CancelAndReloadVisible();
        RefreshPerformance_Click(sender,e);
    }
}
