using System.Diagnostics;
using System.Windows;
using VCVH.Core.Data;
namespace VCVH.Desktop;
public partial class MainWindow
{
    private bool MaintenanceBusy=>_uiBusyDepth>0||_resourceSyncRunning||_accessoryScan is not null||_accessoryEditing||
        _wallpaperScan is not null||_wallpaperWorking||_backgroundLoading||_backgroundEditing||_cardSymbolLoading;
    private void OpenStorageManager_Click(object sender,RoutedEventArgs e)
    {
        if(MaintenanceBusy){Status("Finish the current operation first.");return;}
        new StorageManagerWindow(this,AppContext.BaseDirectory,()=>!MaintenanceBusy).ShowDialog();
    }
    private void RepairCardsIndex_Click(object sender,RoutedEventArgs e)
    {
        if(MaintenanceBusy){Status("Finish the current operation first.");return;}
        ToolsUpdateDatabase_Click(sender,e);
    }
    private async void RepairAccessoriesIndex_Click(object sender,RoutedEventArgs e)
    {
        if(MaintenanceBusy){Status("Finish the current operation first.");return;}
        await DiscoverAccessoriesAsync(false);
    }
    private async void RepairWallpapersIndex_Click(object sender,RoutedEventArgs e)
    {
        if(MaintenanceBusy){Status("Finish the current operation first.");return;}
        await ScanWallpapersAsync(false);
    }
    private void CleanOldPreviews_Click(object sender,RoutedEventArgs e)
    {
        if(MaintenanceBusy){Status("Finish the current operation first.");return;}
        try
        {
            var result=TemporaryPreviewCleanup.Clean(PortableStorage.TempDirectory,DateTime.UtcNow);
            Status($"Removed {result.Files} expired previews ({result.Bytes/1048576d:F1} MiB); {result.Skipped} unavailable. Recovery data preserved.");
            PerformanceSyncText.Text=$"Removed {result.Files} expired previews ({result.Bytes/1048576d:F1} MiB).";
        }
        catch(Exception ex){Status("Temporary cleanup unavailable: "+ex.Message);}
    }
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
