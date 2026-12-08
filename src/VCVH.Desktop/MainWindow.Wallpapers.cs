using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Media;
using VCVH.Desktop.Localization;
using Microsoft.Win32;
using SixLabors.ImageSharp.PixelFormats;
using VCVH.Core.Data;
using VCVH.Core.Imaging;
using VCVH.Core.Services;

namespace VCVH.Desktop;

public partial class MainWindow
{
    private WallpaperTexture[] _wallpapers=Array.Empty<WallpaperTexture>();
    private Dictionary<string,string> _wallpaperNames=new(StringComparer.Ordinal);
    private CancellationTokenSource? _wallpaperScan;
    private int _wallpaperGeneration;
    private bool _wallpaperWorking;
    private string WallpaperBackupRoot=>Path.Combine(new VCVH.Core.Backup.BackupService().RootDirectory,"wallpapers");
    private static string WallpaperExtractionRoot=>Path.Combine(AppContext.BaseDirectory,"extracted","wallpapers");
    private readonly System.Windows.Threading.DispatcherTimer _wallpaperFilterTimer=new(){Interval=TimeSpan.FromMilliseconds(220)};
    private bool _wallpaperFilterWired;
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
        _wallpaperNames.Clear();WallpaperList.ItemsSource=Array.Empty<WallpaperGroup>();
        WallpaperPreview.Source=null;WallpaperDetail.Text="";
        WallpaperExtractButton.IsEnabled=WallpaperEditButton.IsEnabled=WallpaperZipButton.IsEnabled=WallpaperRestoreButton.IsEnabled=WallpaperQueueButton.IsEnabled=false;
        WallpaperStatus.Text="Find wallpapers in the selected installation.";
    }
    private string WallpaperIndexPath(string player)=>Path.Combine(AppContext.BaseDirectory,"cache","WallpaperCache","v1-"+AccessoryEditService.InstallationKey(player)+".json");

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
            string locale=Loc.Culture,accessoryIndex=AccessoryIndexPath(player);
            var loaded=await Task.Run(()=>{
                var rows=CardCatalogExtractor.LoadWallpaperCatalog(WallpaperIndexPath(player));
                return (Rows:rows,Names:ReadWallpaperNames(player,accessoryIndex,locale,rows??Array.Empty<WallpaperTexture>()));
            },cts.Token);
            var rows=loaded.Rows;
            if(cts.IsCancellationRequested||!string.Equals(player,GamePathBox.Text,StringComparison.OrdinalIgnoreCase))return;
            _wallpapers=rows??Array.Empty<WallpaperTexture>();_wallpaperNames=loaded.Names;_wallpaperCatalogPath=player;FilterWallpapers();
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
            string locale=Loc.Culture,accessoryIndex=AccessoryIndexPath(player);
            var loaded=await Task.Run(()=>{
                var scan=CardCatalogExtractor.DiscoverWallpapers(player,progress,cts.Token,cache,fullScan);
                return (Result:scan,Names:ReadWallpaperNames(player,accessoryIndex,locale,scan.Rows));
            },cts.Token);
            var result=loaded.Result;
            if(cts.IsCancellationRequested||!string.Equals(player,GamePathBox.Text,StringComparison.OrdinalIgnoreCase))return;
            _wallpapers=result.Rows;_wallpaperNames=loaded.Names;_wallpaperCatalogPath=player;FilterWallpapers();
            WallpaperStatus.Text=$"{result.Rows.Length} layers · {result.Rows.Select(r=>(r.Id,r.Region)).Distinct().Count()} wallpaper variants · {result.Scanned:N0} scanned · {result.Cached:N0} cached · {result.Skipped} unreadable bundles. Only isolated layers are editable.";
        }
        catch(OperationCanceledException){WallpaperStatus.Text="Scan cancelled.";if(sync)throw;}
        catch(Exception ex){WallpaperStatus.Text="Scan failed: "+ex.Message;if(sync)throw;}
        finally{_wallpaperScan=null;}
    }
    private void WallpaperCancel_Click(object sender,RoutedEventArgs e)=>_wallpaperScan?.Cancel();
    private void WallpaperSearch_Changed(object sender,TextChangedEventArgs e)
    {
        if(!IsLoaded)return;
        if(!_wallpaperFilterWired){_wallpaperFilterTimer.Tick+=(_,_)=>{_wallpaperFilterTimer.Stop();FilterWallpapers();};_wallpaperFilterWired=true;}
        _wallpaperFilterTimer.Stop();_wallpaperFilterTimer.Start();
    }
    private static Dictionary<string,string> ReadWallpaperNames(string player,string cache,string locale,WallpaperTexture[] rows)
    {
        try{return WallpaperGrouping.LoadNames(player,cache,locale,rows.Select(t=>t.Id));}
        catch(IOException){return new(StringComparer.Ordinal);}
        catch(UnauthorizedAccessException){return new(StringComparer.Ordinal);}
        catch(System.Text.Json.JsonException){return new(StringComparer.Ordinal);}
    }
    private void FilterWallpapers()
    {
        _wallpaperFilterTimer.Stop();
        if(WallpaperList is null||WallpaperSearch is null)return;
        string q=WallpaperSearch.Text.Trim();
        WallpaperList.ItemsSource=WallpaperGrouping.Group(_wallpapers,_wallpaperNames).Where(g=>q.Length==0||
            g.Label.Contains(q,StringComparison.OrdinalIgnoreCase)||
            g.Variants.Any(v=>v.Region.Contains(q,StringComparison.OrdinalIgnoreCase)||
                v.Layers.Any(t=>t.TreeLabel.Contains(q,StringComparison.OrdinalIgnoreCase)))).ToArray();
    }
    private async void WallpaperSelection_Changed(object sender,RoutedPropertyChangedEventArgs<object> e)
    {
        _wallpaperPreviewCancellation?.Cancel();
        int generation=++_wallpaperGeneration;
        if(WallpaperPreview is null)return;
        WallpaperPreview.Source=null;
        WallpaperExtractButton.IsEnabled=WallpaperEditButton.IsEnabled=WallpaperZipButton.IsEnabled=WallpaperRestoreButton.IsEnabled=WallpaperQueueButton.IsEnabled=false;
        var selection=WallpaperList.SelectedItem;
        var item=selection as WallpaperTexture;
        var variant=selection as WallpaperVariant;
        if(selection is WallpaperGroup group)
        {
            WallpaperDetail.Text=group.Label+"\nChoose a region to inspect or compose its layers.";
            if(group.Variants.Length==1)variant=group.Variants[0];else return;
        }
        if(item is null&&variant is null)return;
        WallpaperQueueButton.IsEnabled=item?.Editable==true||variant?.Layers.Any(t=>t.Editable)==true;
        string player=GamePathBox.Text;
        WallpaperDetail.Text=item is not null?$"Wallpaper {item.Id} / {item.Region}\n{item.TreeLabel}\n"+(item.Editable?"Isolated texture candidate":"Inspection only"):
            variant!.Label+"\nLoading group preview…";
        using var cts=new CancellationTokenSource();
        _wallpaperPreviewCancellation=cts;
        bool acquired=false;
        try
        {
            await Task.Delay(90,cts.Token);
            await _wallpaperPreviewGate.WaitAsync(cts.Token);acquired=true;
            var result=await Task.Run(()=>
            {
                if(item is not null)return (Bitmap:ReadWallpaperPreview(player,item,cts.Token),Note:"");
                return PreviewWallpaperVariant(player,variant!,cts.Token);
            },cts.Token);
            if(cts.IsCancellationRequested||generation!=_wallpaperGeneration)return;
            WallpaperPreview.Source=result.Bitmap;
            if(result.Note.Length>0)WallpaperDetail.Text=variant!.Label+"\n"+result.Note;
            WallpaperExtractButton.IsEnabled=item is not null;WallpaperEditButton.IsEnabled=WallpaperZipButton.IsEnabled=item?.Editable==true;
            WallpaperRestoreButton.IsEnabled=item?.Editable==true&&File.Exists(Path.Combine(WallpaperBackupRoot,AccessoryEditService.InstallationKey(player),item.Bundle+".bundle"));
        }
        catch(OperationCanceledException){}
        catch(Exception ex){if(generation==_wallpaperGeneration)WallpaperDetail.Text+="\nPreview unavailable: "+ex.Message;}
        finally
        {
            if(acquired)_wallpaperPreviewGate.Release();
            if(ReferenceEquals(_wallpaperPreviewCancellation,cts))_wallpaperPreviewCancellation=null;
        }
    }
    private static BitmapSource ReadWallpaperPreview(string player,WallpaperTexture item,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string temp=Path.Combine(VCVH.Core.Data.PortableStorage.TempDirectory,"vcvh-wallpaper-preview-"+Guid.NewGuid().ToString("N")+".png");
        try
        {
            WallpaperPack.Extract(player,item,temp);token.ThrowIfCancellationRequested();
            var bmp=new BitmapImage();bmp.BeginInit();bmp.CacheOption=BitmapCacheOption.OnLoad;
            using(var stream=File.OpenRead(temp)){bmp.StreamSource=stream;bmp.DecodePixelWidth=Math.Min(1200,item.Width);bmp.EndInit();}
            bmp.Freeze();return bmp;
        }
        finally{try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
    }
    private static (BitmapSource Bitmap,string Note) PreviewWallpaperVariant(string player,WallpaperVariant variant,CancellationToken token)
    {
        var pair=WallpaperGrouping.Pair(variant);
        var visual=new DrawingVisual();
        int w,h;
        string note;
        if(pair is not null)
        {
            var (back,front)=pair.Value;
            var b=ReadWallpaperPreview(player,back,token);var f=ReadWallpaperPreview(player,front,token);
            int nativeW=Math.Max(back.Width,front.Width),nativeH=Math.Max(back.Height,front.Height);
            double scale=Math.Min(1,1200d/Math.Max(nativeW,nativeH));
            w=Math.Max(1,(int)Math.Round(nativeW*scale));h=Math.Max(1,(int)Math.Round(nativeH*scale));
            using(var dc=visual.RenderOpen())
            {
                dc.DrawImage(b,new Rect(0,0,back.Width*scale,back.Height*scale));
                dc.DrawImage(f,new Rect(0,0,front.Width*scale,front.Height*scale));
            }
            note="Approximate static composition: background + foreground, native relative size, aligned at canvas origin. Unity transforms, extra layers, effects and animation are not reproduced. Expand the region to edit a layer.";
        }
        else
        {
            var rows=variant.Layers.Take(12).ToArray();
            if(rows.Length==0)throw new InvalidDataException("No layers.");
            int cols=Math.Min(3,rows.Length),cell=280;
            w=cols*cell;h=((rows.Length+cols-1)/cols)*cell;
            using(var dc=visual.RenderOpen())
            {
                for(int i=0;i<rows.Length;i++)
                {
                    token.ThrowIfCancellationRequested();
                    var bmp=ReadWallpaperPreview(player,rows[i],token);
                    double s=Math.Min((cell-12d)/bmp.PixelWidth,(cell-12d)/bmp.PixelHeight);
                    double dw=bmp.PixelWidth*s,dh=bmp.PixelHeight*s;
                    dc.DrawImage(bmp,new Rect(i%cols*cell+(cell-dw)/2,i/cols*cell+(cell-dh)/2,dw,dh));
                }
            }
            note=$"Layer overview ({rows.Length} of {variant.Layers.Length}). No unambiguous foreground/background pair; textures are shown separately rather than inventing a composition.";
        }
        token.ThrowIfCancellationRequested();
        var bitmap=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
        bitmap.Render(visual);bitmap.Freeze();return (bitmap,note);
    }
    private void WallpaperQueue_Click(object sender,RoutedEventArgs e)
    {
        if(_wallpaperWorking||_wallpaperScan is not null||_uiBusyDepth>0)return;
        try
        {
            var selection=WallpaperList.SelectedItem;
            WallpaperTexture[] all=selection switch
            {
                WallpaperTexture texture=>new[]{texture},
                WallpaperVariant variant=>variant.Layers.ToArray(),
                WallpaperGroup group when group.Variants.Length==1=>group.Variants[0].Layers.ToArray(),
                _=>Array.Empty<WallpaperTexture>()
            };
            var eligible=all.Where(t=>t.Editable).ToArray();
            if(eligible.Length==0)throw new InvalidDataException("Select an editable layer or a region with editable layers.");
            if(all.Length>1&&MessageBox.Show(this,$"Add {eligible.Length} currently installed layer bundle(s) to your existing mod ZIP list? {all.Length-eligible.Length} read-only layer(s) are excluded. Only selected region textures are included, not Unity effects.",
                "Add wallpapers to ZIP",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
            var items=eligible.Select(t=>StandardModItem.Wallpaper(t,_wallpaperNames.GetValueOrDefault(t.Id))).ToArray();
            QueueStandardItems(items);
            WallpaperStatus.Text=$"{items.Length} wallpaper layer(s) added to Mod pack/unpack. Current game bundles are read when exporting.";
        }
        catch(Exception ex){WallpaperStatus.Text="Add to ZIP failed: "+ex.Message;}
    }

    private async void WallpaperExtract_Click(object sender,RoutedEventArgs e)
    {
        if(_wallpaperWorking||_wallpaperScan is not null||_uiBusyDepth>0||WallpaperList.SelectedItem is not WallpaperTexture item)return;
        string player=GamePathBox.Text;
        string output=WallpaperPack.ExtractionPath(WallpaperExtractionRoot,item);
        bool overwrite=File.Exists(output);
        if(overwrite&&MessageBox.Show(this,"Replace the previously extracted PNG of this resource? This does not change the game or its original backup.","Extract native PNG",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
        _wallpaperWorking=true;SetUiBusy(true);
        try
        {
            await Task.Run(()=>WallpaperPack.ExtractSaved(player,item,output,overwrite));
            WallpaperStatus.Text="Native PNG saved: "+output;
        }
        catch(Exception ex){WallpaperStatus.Text="Extraction failed: "+ex.Message;}
        finally{_wallpaperWorking=false;SetUiBusy(false);}
    }
    private void WallpaperOpenExtracted_Click(object sender,RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(WallpaperExtractionRoot);
            OpenPathInExplorer(WallpaperExtractionRoot);
        }
        catch(Exception ex){WallpaperStatus.Text=ex.Message;}
    }
    private async void WallpaperEdit_Click(object sender,RoutedEventArgs e)=>await CustomizeWallpaperAsync(false);
    private async void WallpaperZip_Click(object sender,RoutedEventArgs e)=>await CustomizeWallpaperAsync(true);
    private async Task CustomizeWallpaperAsync(bool export)
    {
        if(_wallpaperWorking||_wallpaperScan is not null||_uiBusyDepth>0||WallpaperList.SelectedItem is not WallpaperTexture item||!item.Editable)return;
        string player=GamePathBox.Text;
        var open=new OpenFileDialog{Filter="Images|*.png;*.jpg;*.jpeg;*.bmp;*.webp",CheckFileExists=true};
        if(Directory.Exists(WallpaperExtractionRoot))open.InitialDirectory=WallpaperExtractionRoot;
        if(open.ShowDialog(this)!=true)return;
        string temp=Path.Combine(VCVH.Core.Data.PortableStorage.TempDirectory,"vcvh-wallpaper-edit-"+Guid.NewGuid().ToString("N")+".png");
        try
        {
            using var source=ImageReinterpretation.Load(open.FileName);
            var crop=new AccessoryCropWindow(this,source,false,temp,backgroundWidth:item.Width,backgroundHeight:item.Height,wallpaper:true);
            if(crop.ShowDialog()!=true)return;
            string? zip=null;
            if(export)
            {
                var save=new SaveFileDialog{Filter="ZIP (*.zip)|*.zip",FileName=$"VCVH-wallpaper-{item.Id}-{item.Region}-{item.Bundle}.zip"};
                if(save.ShowDialog(this)!=true)return;
                zip=save.FileName;
            }
            else if(MessageBox.Show(this,$"Replace {item.Name} directly in the active game resource? Close the game first. The first original bundle backup is retained. Other layers are not changed.","Apply wallpaper",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
            if(!string.Equals(player,GamePathBox.Text,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Installation changed.");
            _wallpaperWorking=true;SetUiBusy(true);
            try
            {
                if(zip is not null)
                {
                    await Task.Run(()=>WallpaperPack.ExportEdited(player,item,temp,zip));
                    WallpaperStatus.Text="Customized wallpaper ZIP exported and verified. No game files changed.";
                }
                else
                {
                    await Task.Run(()=>AccessoryEditService.ExecuteWallpaper(player,item,temp,WallpaperBackupRoot));
                    WallpaperStatus.Text="Wallpaper applied directly and pixel-verified. Original backup retained.";
                }
            }
            finally{_wallpaperWorking=false;SetUiBusy(false);}
            if(!export)
            {
                WallpaperSelection_Changed(WallpaperList,null!);
                await RefreshModIntegrityAsync();
            }
        }
        catch(Exception ex){WallpaperStatus.Text="Wallpaper operation failed: "+ex.Message;}
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
    private async void WallpaperRestore_Click(object sender,RoutedEventArgs e)
    {
        if(_wallpaperWorking||_wallpaperScan is not null||_uiBusyDepth>0||WallpaperList.SelectedItem is not WallpaperTexture item||!item.Editable)return;
        if(MessageBox.Show(this,"Restore this selected layer's verified original bundle? Close the game first.","Restore wallpaper",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;
        string player=GamePathBox.Text;
        _wallpaperWorking=true;SetUiBusy(true);
        try
        {
            await Task.Run(()=>AccessoryEditService.ExecuteWallpaper(player,item,null,WallpaperBackupRoot));
            WallpaperStatus.Text="Original wallpaper layer restored.";
        }
        catch(Exception ex){WallpaperStatus.Text="Restore blocked: "+ex.Message;}
        finally{_wallpaperWorking=false;SetUiBusy(false);}
        WallpaperSelection_Changed(WallpaperList,null!);
        await RefreshModIntegrityAsync();
    }
}
