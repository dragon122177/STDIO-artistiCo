using System.Windows;

namespace VCVH.Desktop;

public partial class MainWindow
{
    private bool _resourceSyncRunning;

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
            "Refresh all game resource catalogs and check installed mods? This reads game assets and updates local indexes. It does not install or restore mods. Wait until the game update has finished.",
            "Sync all game resources",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;

        _resourceSyncRunning=true;
        SetToolsLongRunningButtonsEnabled(false);
        SetUiBusy(true);
        var results=new List<string>();
        int failed=0,step=0;
        async Task Run(string title,Func<Task<string>> action)
        {
            Status($"Sync {++step}/8 — {title}");
            try{results.Add(title+": "+await action());}
            catch(Exception ex){failed++;results.Add(title+": failed — "+ex.Message);}
        }
        try
        {
            await Run("Cards",async ()=>
            {
                var result=await RunCatalogUpdateAsync(database,gamePath,incremental:true);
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
            await Run("Accessories",async ()=>{await DiscoverAccessoriesAsync(false,true);return AccessoryStatusText.Text;});
            await Run("Wallpapers",async ()=>{await ScanWallpapersAsync(false,true);return WallpaperStatus.Text;});
            await Run("Background",async ()=>{await ReadBackgroundAsync(true,true);return BackgroundStatus.Text;});
            await Run("Card symbols",async ()=>{await LoadCardSymbolsAsync(false,true);return CardSymbolStatus.Text;});
            await Run("Cut-ins",async ()=>{await RefreshCutinListAsync(true,true);return CutinListStatusText.Text;});
            await Run("Installed mod integrity",async ()=>{await RefreshModIntegrityAsync(true);return ToolsModIntegrityStatus.Text;});
        }
        finally
        {
            _resourceSyncRunning=false;
            SetToolsLongRunningButtonsEnabled(true);
            SetUiBusy(false);
        }
        string summary=failed==0?"Resource sync finished. Review the details for unreadable resources or mods needing attention.":$"Resource sync finished with {failed} failed step(s).";
        Status(summary);
        MessageBox.Show(this,summary+"\n\n"+string.Join("\n\n",results)+"\n\nNo mods were automatically restored or installed.",
            "Resource synchronization",MessageBoxButton.OK,failed==0?MessageBoxImage.Information:MessageBoxImage.Warning);
    }
}
