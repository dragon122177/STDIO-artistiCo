using System.Windows;
using System.IO;
using VCVH.Core.Data;
using VCVH.Core.Services;
using VCVH.Desktop.Localization;

namespace VCVH.Desktop;

public partial class MainWindow
{
    private bool _resourceSyncRunning;
    private CancellationTokenSource? _resourceSyncCancel;
    private string _lastSyncReport="No sync performed this session.";
    private void CancelResourceSync_Click(object sender,RoutedEventArgs e){_resourceSyncCancel?.Cancel();CancelResourceSyncButton.IsEnabled=false;Status("Cancelling scan at the next safe checkpoint…");}
    private static string CardIndexPath(string player)=>Path.Combine(AppContext.BaseDirectory,"cache","CardCatalogCache","v1-"+AccessoryEditService.InstallationKey(player)+".json");

    private async void SyncAllResources_Click(object sender,RoutedEventArgs e)
    {
        if(_resourceSyncRunning||_uiBusyDepth>0||_accessoryScan is not null||_accessoryEditing||
            _wallpaperScan is not null||_wallpaperWorking||_backgroundLoading||_backgroundEditing||_cardSymbolLoading)
        {
            Status("Another resource operation is running. Finish it before syncing.");
            return;
        }
        if(!TryGetToolsGamePath(true,out var database,out var gamePath))return;
        if(MessageBox.Show(this,
            "Check new, changed or unindexed game resources and installed mods? Existing valid indexes are reused. This reads game assets and updates local indexes. It does not install or restore mods. Wait until the game update has finished.",
            "Sync all game resources",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;

        _resourceSyncRunning=true;
        using var cancellation=new CancellationTokenSource();_resourceSyncCancel=cancellation;
        SetToolsLongRunningButtonsEnabled(false);
        SetUiBusy(true);
        CancelResourceSyncButton.Visibility=Visibility.Visible;CancelResourceSyncButton.IsEnabled=true;
        var results=new List<string>();
        int failed=0,step=0;
        UnifiedResourceScan? unified=null;
        var clock=System.Diagnostics.Stopwatch.StartNew();
        async Task Run(string title,Func<Task<string>> action)
        {
            Status($"Sync {++step}/9 — {title}");
            var timer=System.Diagnostics.Stopwatch.StartNew();
            try{results.Add(title+": "+await action()+$" ({timer.Elapsed.TotalSeconds:F1} s)");}
            catch(OperationCanceledException) when(cancellation.IsCancellationRequested){throw;}
            catch(Exception ex){failed++;results.Add(title+": failed — "+ex.Message);}
        }
        try
        {
            await Run("Unified index",async ()=>
            {
                var progress=new Progress<string>(Status);
                unified=await Task.Run(()=>CardCatalogExtractor.ScanUnified(gamePath,CardIndexPath(gamePath),AccessoryIndexPath(gamePath),WallpaperIndexPath(gamePath),progress,cancellation.Token),cancellation.Token);
                _thumbnailCache.Clear();
                return $"{unified.Scanned:N0} bundles opened, {unified.Cached:N0} reused, {unified.Skipped:N0} unreadable. Index entries refreshed: cards {unified.CardEntriesRefreshed:N0}, accessories {unified.AccessoryEntriesRefreshed:N0}, wallpapers {unified.WallpaperEntriesRefreshed:N0}.";
            });
            // Once the index is committed, finish the remaining catalog updates.
            CancelResourceSyncButton.Visibility=Visibility.Collapsed;
            await Run("Cards",async ()=>
            {
                if(unified is null)throw new InvalidOperationException("Unified index unavailable; existing catalog retained.");
                var result=await RunCatalogUpdateAsync(database,gamePath,incremental:true,unified:unified);
                if(result is not {Success:true})throw new InvalidOperationException(result?.Message??ToolsUpdateDbStatusText.Text);
                return ToolsUpdateDbStatusText.Text;
            });
            await Run("Overframes",async ()=>
            {
                _ofGateReady=false;
                var service=_overFrameService!;
                var progress=new Progress<string>(ReportOfGateScanStatus);
                var locate=await Task.Run(()=>service.EnsureGateLocated(gamePath,database,progress,allowFullScan:true));
                if(!locate.Success)throw new InvalidOperationException(locate.Message);
                int synced=await Task.Run(()=>service.SyncDatabaseFromGate(gamePath,database,progress));
                _ofGateReady=true;
                ReportOfGateScanStatus($"Synced {synced} over-frame flag(s).");
                RunOfSearch();RefreshOfGateEntryStatus();
                return ToolsScanOfCardAssetStatusText.Text;
            });
            await Run("Accessories",()=>{
                if(unified is null)throw new InvalidOperationException("Unified index unavailable.");
                DisplayAccessoryGroups(unified.Accessories,gamePath);
                AccessoryStatusText.Text=$"{unified.Accessories.Length:N0} groups · {unified.Accessories.Count(g=>g.Category==CoinVariants.Category):N0} coins · shared index.";
                return Task.FromResult(AccessoryStatusText.Text);
            });
            await Run("Wallpapers",async ()=>{
                if(unified is null)throw new InvalidOperationException("Unified index unavailable.");
                string locale=Loc.Culture;
                var names=await Task.Run(()=>ReadWallpaperNames(gamePath,AccessoryIndexPath(gamePath),locale,unified.Wallpapers));
                _wallpapers=unified.Wallpapers;_wallpaperNames=names;_wallpaperCatalogPath=gamePath;FilterWallpapers();
                WallpaperStatus.Text=$"{_wallpapers.Length:N0} layers · shared index.";
                return WallpaperStatus.Text;
            });
            await Run("Background",async ()=>{await ReadBackgroundAsync(true,true);return BackgroundStatus.Text;});
            await Run("Card symbols",async ()=>{await LoadCardSymbolsAsync(false,true);return CardSymbolStatus.Text;});
            await Run("Cut-ins",async ()=>{await RefreshCutinListAsync(true,true);return CutinListStatusText.Text;});
            await Run("Installed mod integrity",async ()=>{await RefreshModIntegrityAsync(true);return ToolsModIntegrityStatus.Text;});
        }
        catch(OperationCanceledException) when(cancellation.IsCancellationRequested)
        {
            _lastSyncReport="Scan cancelled before index commit; previous catalogs retained.";Status(_lastSyncReport);return;
        }
        finally
        {
            _resourceSyncCancel=null;CancelResourceSyncButton.Visibility=Visibility.Collapsed;
            _resourceSyncRunning=false;
            SetToolsLongRunningButtonsEnabled(true);
            SetUiBusy(false);
        }
        string summary=failed==0?"Resource sync finished. Review the details for unreadable resources or mods needing attention.":$"Resource sync finished with {failed} failed step(s).";
        summary+=$" Total: {clock.Elapsed.TotalSeconds:F1} s.";
        _lastSyncReport=summary+Environment.NewLine+string.Join(Environment.NewLine,results);
        Status(summary);
        MessageBox.Show(this,summary+"\n\n"+string.Join("\n\n",results)+"\n\nNo mods were automatically restored or installed.",
            "Resource synchronization",MessageBoxButton.OK,failed==0?MessageBoxImage.Information:MessageBoxImage.Warning);
    }
}
