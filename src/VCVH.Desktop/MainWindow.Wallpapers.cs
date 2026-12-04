using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using SixLabors.ImageSharp.PixelFormats;
using VCVH.Core.Data;
using VCVH.Core.Imaging;
using VCVH.Core.Services;

namespace VCVH.Desktop;

public partial class MainWindow
{
    private WallpaperTexture[] _wallpapers=Array.Empty<WallpaperTexture>();
    private CancellationTokenSource? _wallpaperScan;
    private int _wallpaperGeneration;
    private bool _wallpaperWorking;
    private string? _wallpaperCatalogPath;
    private CancellationTokenSource? _wallpaperPreviewCancellation;
    private readonly SemaphoreSlim _wallpaperPreviewGate=new(1,1);

    private void InvalidateWallpapers()
    {
        ++_wallpaperGeneration;
        _wallpaperScan?.Cancel();
        _wallpaperPreviewCancellation?.Cancel();
        _wallpaperCatalogPath=null;
        _wallpapers=Array.Empty<WallpaperTexture>();
        if(WallpaperList is null)return;
        WallpaperList.ItemsSource=_wallpapers;
        WallpaperPreview.Source=null;WallpaperDetail.Text="";
        WallpaperExtractButton.IsEnabled=WallpaperEditButton.IsEnabled=false;
        WallpaperStatus.Text="Find wallpapers in the selected installation.";
    }
    private string WallpaperIndexPath(string player)=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"VCVH","WallpaperCache","v1-"+AccessoryEditService.InstallationKey(player)+".json");

    private async Task EnsureWallpaperCatalogAsync()
    {
        if(_wallpaperScan is not null||_wallpaperWorking)return;
        string player=GamePathBox.Text;
        if(string.IsNullOrWhiteSpace(player)||string.Equals(_wallpaperCatalogPath,player,StringComparison.OrdinalIgnoreCase))return;
        using var cts=new CancellationTokenSource();
        _wallpaperScan=cts;
        WallpaperStatus.Text="Loading saved wallpaper catalog (no game scan)…";
        try
        {
            var rows=await Task.Run(()=>CardCatalogExtractor.LoadWallpaperCatalog(WallpaperIndexPath(player)),cts.Token);
            if(cts.IsCancellationRequested||!string.Equals(player,GamePathBox.Text,StringComparison.OrdinalIgnoreCase))return;
            _wallpapers=rows??Array.Empty<WallpaperTexture>();_wallpaperCatalogPath=player;FilterWallpapers();
            WallpaperStatus.Text=rows is null?"No saved wallpapers. Click Sync all resources to scan manually.":
                $"{rows.Length:N0} saved layers. No game scan. Refresh manually after a game update.";
        }
        catch(OperationCanceledException){}
        catch(Exception ex){if(!cts.IsCancellationRequested)WallpaperStatus.Text="Saved catalog unavailable: "+ex.Message;}
        finally{_wallpaperScan=null;}
    }
    private async void WallpaperScan_Click(object sender,RoutedEventArgs e)=>await ScanWallpapersAsync(false);
    private async void WallpaperFullScan_Click(object sender,RoutedEventArgs e)=>await ScanWallpapersAsync(true);
    private async Task ScanWallpapersAsync(bool fullScan,bool sync=false)
    {
        if(_wallpaperScan is not null||_wallpaperWorking||(_uiBusyDepth>0&&!sync))return;
        string player=GamePathBox.Text;
        if(string.IsNullOrWhiteSpace(player)){WallpaperStatus.Text="Select an installation.";return;}
        InvalidateWallpapers();
        using var cts=new CancellationTokenSource();
        _wallpaperScan=cts;
        WallpaperStatus.Text="Reading wallpaper bundle metadata…";
        try
        {
            var progress=new Progress<string>(s=>{if(!cts.IsCancellationRequested)WallpaperStatus.Text=s;});
            string cache=WallpaperIndexPath(player);
            var result=await Task.Run(()=>CardCatalogExtractor.DiscoverWallpapers(player,progress,cts.Token,cache,fullScan),cts.Token);
            if(cts.IsCancellationRequested||!string.Equals(player,GamePathBox.Text,StringComparison.OrdinalIgnoreCase))return;
            _wallpapers=result.Rows;_wallpaperCatalogPath=player;FilterWallpapers();
            WallpaperStatus.Text=$"{result.Rows.Length} layers · {result.Rows.Select(r=>(r.Id,r.Region)).Distinct().Count()} wallpaper variants · {result.Scanned:N0} scanned · {result.Cached:N0} cached · {result.Skipped} unreadable bundles. Only isolated layers are editable.";
        }
        catch(OperationCanceledException){WallpaperStatus.Text="Scan cancelled.";if(sync)throw;}
        catch(Exception ex){WallpaperStatus.Text="Scan failed: "+ex.Message;if(sync)throw;}
        finally{_wallpaperScan=null;}
    }
    private void WallpaperCancel_Click(object sender,RoutedEventArgs e)=>_wallpaperScan?.Cancel();
    private void WallpaperSearch_Changed(object sender,TextChangedEventArgs e)=>FilterWallpapers();
    private void FilterWallpapers()
    {
        if(WallpaperList is null||WallpaperSearch is null)return;
        string q=WallpaperSearch.Text.Trim();
        WallpaperList.ItemsSource=_wallpapers.Where(t=>string.IsNullOrEmpty(q)||
            $"{t.Id} {t.Region} {t.Name} {t.Bundle}".Contains(q,StringComparison.OrdinalIgnoreCase)).ToArray();
    }
    private async void WallpaperSelection_Changed(object sender,SelectionChangedEventArgs e)
    {
        _wallpaperPreviewCancellation?.Cancel();
        int generation=++_wallpaperGeneration;
        if(WallpaperPreview is null)return;
        WallpaperPreview.Source=null;
        WallpaperExtractButton.IsEnabled=WallpaperEditButton.IsEnabled=false;
        if(WallpaperList.SelectedItem is not WallpaperTexture item)return;
        string player=GamePathBox.Text;
        WallpaperDetail.Text=$"Wallpaper {item.Id} / {item.Region}\n{item.Name}\n{item.Size}\n{item.Bundle}\n"+(item.Editable?"Isolated texture candidate":"Inspection only");
        using var cts=new CancellationTokenSource();
        _wallpaperPreviewCancellation=cts;
        string temp=Path.Combine(Path.GetTempPath(),"vcvh-wallpaper-preview-"+Guid.NewGuid().ToString("N")+".png");
        bool acquired=false;
        try
        {
            await Task.Delay(90,cts.Token);
            await _wallpaperPreviewGate.WaitAsync(cts.Token);acquired=true;
            var bitmap=await Task.Run(()=>
            {
                cts.Token.ThrowIfCancellationRequested();
                WallpaperPack.Extract(player,item,temp);
                cts.Token.ThrowIfCancellationRequested();
                var bmp=new BitmapImage();bmp.BeginInit();bmp.CacheOption=BitmapCacheOption.OnLoad;
                using(var stream=File.OpenRead(temp)){bmp.StreamSource=stream;bmp.DecodePixelWidth=Math.Min(1200,item.Width);bmp.EndInit();}
                bmp.Freeze();return bmp;
            },cts.Token);
            if(cts.IsCancellationRequested||generation!=_wallpaperGeneration)return;
            WallpaperPreview.Source=bitmap;
            WallpaperExtractButton.IsEnabled=true;WallpaperEditButton.IsEnabled=item.Editable;
        }
        catch(OperationCanceledException){}
        catch(Exception ex){if(generation==_wallpaperGeneration)WallpaperDetail.Text+="\nPreview unavailable: "+ex.Message;}
        finally
        {
            if(acquired)_wallpaperPreviewGate.Release();
            if(ReferenceEquals(_wallpaperPreviewCancellation,cts))_wallpaperPreviewCancellation=null;
            try{if(File.Exists(temp))File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
    private async void WallpaperExtract_Click(object sender,RoutedEventArgs e)
    {
        if(_wallpaperWorking||_wallpaperScan is not null||WallpaperList.SelectedItem is not WallpaperTexture item)return;
        var dialog=new SaveFileDialog{Filter="PNG (*.png)|*.png",FileName=$"wallpaper-{item.Id}-{item.Region}-{item.Bundle}.png"};
        if(dialog.ShowDialog(this)!=true)return;
        string player=GamePathBox.Text;
        _wallpaperWorking=true;SetUiBusy(true);
        try{await Task.Run(()=>WallpaperPack.Extract(player,item,dialog.FileName));WallpaperStatus.Text="Native PNG extracted.";}
        catch(Exception ex){WallpaperStatus.Text="Extraction failed: "+ex.Message;}
        finally{_wallpaperWorking=false;SetUiBusy(false);}
    }
    private async void WallpaperEdit_Click(object sender,RoutedEventArgs e)
    {
        if(_wallpaperWorking||_wallpaperScan is not null||_uiBusyDepth>0||WallpaperList.SelectedItem is not WallpaperTexture item||!item.Editable)return;
        string player=GamePathBox.Text;
        var open=new OpenFileDialog{Filter="Images|*.png;*.jpg;*.jpeg;*.bmp;*.webp",CheckFileExists=true};
        if(open.ShowDialog(this)!=true)return;
        string temp=Path.Combine(Path.GetTempPath(),"vcvh-wallpaper-edit-"+Guid.NewGuid().ToString("N")+".png");
        try
        {
            using var source=ImageReinterpretation.Load(open.FileName);
            var crop=new AccessoryCropWindow(this,source,false,temp,backgroundWidth:item.Width,backgroundHeight:item.Height,wallpaper:true);
            if(crop.ShowDialog()!=true)return;
            var save=new SaveFileDialog{Filter="ZIP (*.zip)|*.zip",FileName=$"VCVH-wallpaper-{item.Id}-{item.Region}-{item.Bundle}.zip"};
            if(save.ShowDialog(this)!=true)return;
            _wallpaperWorking=true;SetUiBusy(true);
            try
            {
                await Task.Run(()=>WallpaperPack.ExportEdited(player,item,temp,save.FileName));
                WallpaperStatus.Text="Customized wallpaper ZIP exported and verified. No game files changed. Install the ZIP to test the existing animation in game.";
            }
            finally{_wallpaperWorking=false;SetUiBusy(false);}
        }
        catch(Exception ex){WallpaperStatus.Text="Wallpaper export failed: "+ex.Message;}
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
}
