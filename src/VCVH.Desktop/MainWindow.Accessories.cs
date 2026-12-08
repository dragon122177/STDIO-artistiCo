using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using VCVH.Core.Assets;
using VCVH.Core.Data;
using VCVH.Core.Services;
using VCVH.Core.Imaging;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Processing;

namespace VCVH.Desktop;

public partial class MainWindow
{
    private IReadOnlyList<AccessoryGroup> _accessories=Array.Empty<AccessoryGroup>();
    private CancellationTokenSource? _accessoryScan;
    private string? _discoveredAccessoryPath;
    private int _accessoryPreviewGeneration;
    private byte[]? _accessoryPreviewBytes;
    private readonly SemaphoreSlim _accessoryPreviewGate=new(1,1);
    private CancellationTokenSource? _accessoryPreviewCancellation;
    private bool _accessoryEditing;
    private readonly System.Windows.Threading.DispatcherTimer _accessoryFilterTimer=new(){Interval=TimeSpan.FromMilliseconds(220)};
    private bool _accessoryFilterWired;

    private void CancelAccessoryDiscovery() => _accessoryScan?.Cancel();

    private void InvalidateAccessoryDiscovery()
    {
        CancelAccessoryDiscovery();
        _accessoryPreviewCancellation?.Cancel();
        _discoveredAccessoryPath=null;
        _accessories=Array.Empty<AccessoryGroup>();
        ++_accessoryPreviewGeneration;
        _accessoryPreviewBytes=null;
        if(AccessoryList is not null) AccessoryList.ItemsSource=_accessories;
        if(AccessoryPreviewImage is not null) AccessoryPreviewImage.Source=null;
    }

    private string AccessoryIndexPath(string path)
    {
        string key=AccessoryEditService.InstallationKey(path);
        return Path.Combine(AppContext.BaseDirectory,"cache","AccessoryCache","v4-"+key+".json");
    }

    private void DisplayAccessoryGroups(IReadOnlyList<AccessoryGroup> groups,string path)
    {
        _accessories=groups;_discoveredAccessoryPath=path;
        var languages=_accessories.SelectMany(g=>g.Names.Keys).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x=>x).ToList();
        if(!languages.Contains("en-us"))languages.Insert(0,"en-us");
        var previous=AccessoryLanguageBox.SelectedItem as string;
        AccessoryLanguageBox.ItemsSource=languages;
        AccessoryLanguageBox.SelectedItem=previous is not null&&languages.Contains(previous)?previous:"en-us";
        FilterAccessories();
    }

    private async Task LoadAccessoryCatalogAsync()
    {
        if(_accessoryScan is not null||_accessoryEditing)return;
        string path=GamePathBox.Text;
        if(string.IsNullOrWhiteSpace(path)){AccessoryStatusText.Text="Select an installation first.";return;}
        if(string.Equals(_discoveredAccessoryPath,path,StringComparison.OrdinalIgnoreCase))return;
        using var cts=new CancellationTokenSource();
        _accessoryScan=cts;
        AccessoryStatusText.Text="Loading saved accessory catalog (no game scan)…";
        try
        {
            string cache=AccessoryIndexPath(path);
            var groups=await Task.Run(()=>CardCatalogExtractor.LoadAccessoryCatalog(path,cache),cts.Token);
            if(cts.IsCancellationRequested||!string.Equals(path,GamePathBox.Text,StringComparison.OrdinalIgnoreCase))return;
            DisplayAccessoryGroups(groups??Array.Empty<AccessoryGroup>(),path);
            AccessoryStatusText.Text=groups is null
                ?"No saved catalog yet. Click Sync all resources to scan manually."
                :$"{groups.Count:N0} saved resources. No game scan. Click Sync all resources after a game update.";
        }
        catch(OperationCanceledException){}
        catch(Exception ex){if(!cts.IsCancellationRequested)AccessoryStatusText.Text="Saved catalog unavailable. Click Sync all resources: "+ex.Message;}
        finally{_accessoryScan=null;}
    }

    private async Task DiscoverAccessoriesAsync(bool fullScan=false,bool sync=false)
    {
        if(_accessoryScan is not null || _accessoryEditing) return;
        string path=GamePathBox.Text;
        if(string.IsNullOrWhiteSpace(path)) { AccessoryStatusText.Text="Select an installation first.";return; }
        // Only explicit scan buttons invoke discovery.
        using var cts=new CancellationTokenSource();
        _accessoryScan=cts;
        AccessoryStatusText.Text="Reading installed resource metadata…";
        var progress=new Progress<string>(s=>{if(!cts.IsCancellationRequested)AccessoryStatusText.Text=s;});
        try
        {
            string cache=AccessoryIndexPath(path);
            var result=await Task.Run(()=>CardCatalogExtractor.DiscoverAccessories(path,cache,progress,cts.Token,fullScan),cts.Token);
            if(cts.IsCancellationRequested || !string.Equals(path,GamePathBox.Text,StringComparison.OrdinalIgnoreCase))return;
            DisplayAccessoryGroups(result.Groups,path);
            string delta=result.HadBaseline
                ? $"+{result.NewSleeves:N0} sleeves • +{result.NewIcons:N0} profile icons • +{result.NewCardCases:N0} card cases • +{result.NewCoins:N0} coins • {result.Removed:N0} removed"
                : "Initial catalog";
            AccessoryStatusText.Text=$"{delta} | {result.Groups.Count:N0} resources • {result.Groups.Count(g=>g.Names.Count>0):N0} named • {result.Scanned:N0} scanned • {result.Cached:N0} cached • {result.Skipped:N0} unreadable. Checked {DateTime.Now:g}.";
            if(result.Skipped>0)AccessoryStatusText.Text+=" Unreadable files may require another scan.";
        }
        catch(OperationCanceledException){AccessoryStatusText.Text="Discovery cancelled.";if(sync)throw;}
        catch(Exception ex){AccessoryStatusText.Text="Discovery failed: "+ex.Message;if(sync)throw;}
        finally{_accessoryScan=null;}
    }

    private async void AccessoryRefresh_Click(object sender,RoutedEventArgs e)=>await DiscoverAccessoriesAsync(false);
    private async void AccessoryFullScan_Click(object sender,RoutedEventArgs e)=>await DiscoverAccessoriesAsync(true);
    private void AccessoryCancel_Click(object sender,RoutedEventArgs e)=>CancelAccessoryDiscovery();
    private void AccessoryFilter_Changed(object sender,RoutedEventArgs e)
    {
        if(!IsLoaded)return;
        if(!_accessoryFilterWired){_accessoryFilterTimer.Tick+=(_,_)=>{_accessoryFilterTimer.Stop();FilterAccessories();};_accessoryFilterWired=true;}
        _accessoryFilterTimer.Stop();_accessoryFilterTimer.Start();
    }
    private void FilterAccessories()
    {
        _accessoryFilterTimer.Stop();
        if(AccessoryList is null||AccessoryTypeBox is null||AccessorySearchBox is null)return;
        var query=AccessorySearchBox.Text.Trim();
        int type=AccessoryTypeBox.SelectedIndex;
        string language=AccessoryLanguageBox?.SelectedItem as string ?? "en-us";
        AccessoryList.ItemsSource=_accessories.Where(x=>
            (type==0 || (type==1 && x.Category.StartsWith("Sleeve")) || (type==2 && x.Category=="Profile icon") || (type==3 && CardCaseVariants.IsCardCase(x.Category)) || (type==4 && x.Category==CoinVariants.Category))
            && x.Matches(query)).Select(x=>x.InLanguage(language))
            .OrderBy(x=>x.Label,StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    private async void AccessorySelection_Changed(object sender,SelectionChangedEventArgs e)
    {
        if(_accessoryEditing)return;
        _accessoryPreviewCancellation?.Cancel();
        int generation=++_accessoryPreviewGeneration;
        _accessoryPreviewBytes=null;
        if(AccessoryAddFrameButton is not null)AccessoryAddFrameButton.IsEnabled=false;
        if(AccessoryExtractFullButton is not null)AccessoryExtractFullButton.IsEnabled=false;
        if(AccessoryReplaceFullButton is not null)AccessoryReplaceFullButton.IsEnabled=false;
        if(AccessoryRestoreFullButton is not null)AccessoryRestoreFullButton.IsEnabled=false;
        if(AccessoryPreviewImage is null || AccessoryDetailText is null)return;
        AccessoryPreviewImage.Source=null;
        if(AccessoryList.SelectedItem is not AccessoryGroup group)return;
        if(AccessoryExtractFullButton is not null)AccessoryExtractFullButton.IsEnabled=CardCaseVariants.IsCardCase(group.Category);
        if(AccessoryReplaceFullButton is not null)AccessoryReplaceFullButton.IsEnabled=CardCaseVariants.IsCardCase(group.Category);
        if(AccessoryRestoreFullButton is not null)AccessoryRestoreFullButton.IsEnabled=CardCaseVariants.IsCardCase(group.Category);
        AccessoryDetailText.Text=$"{group.Label}\nID: {group.Id}\n{group.Sizes}\n{group.Bundles}\nLoading preview…";
        var target=group.Textures.OrderByDescending(x=>x.Width).First();
        using var cts=new CancellationTokenSource();
        _accessoryPreviewCancellation=cts;
        string temp=Path.Combine(VCVH.Core.Data.PortableStorage.TempDirectory,$"vcvh-accessory-{Guid.NewGuid():N}.png");
        bool acquired=false;
        try
        {
            // Coalesce fast selection changes; allow just one bundle decoder at a time.
            await Task.Delay(90,cts.Token);
            await _accessoryPreviewGate.WaitAsync(cts.Token);acquired=true;
            var result=await Task.Run(()=>
            {
                cts.Token.ThrowIfCancellationRequested();
                using var reader=new CardArtBundleService();
                reader.ExtractTexturePng(target.Path,temp,target.Name,nativeSize:true);
                cts.Token.ThrowIfCancellationRequested();
                var bytes=File.ReadAllBytes(temp);
                using var raw=SafeImage.Load<Rgba32>(bytes);
                using var display=group.Category.StartsWith("Sleeve ",StringComparison.Ordinal)
                    ?AccessoryFraming.SleevePresentation(raw)
                    :raw.Clone(ctx=>
                    {
                        if(raw.Width>1000||raw.Height>1000)
                            ctx.Resize(new SixLabors.ImageSharp.Processing.ResizeOptions{Size=new SixLabors.ImageSharp.Size(1000,1000),Mode=SixLabors.ImageSharp.Processing.ResizeMode.Max});
                    });
                return (Bytes:bytes,Bitmap:PreviewBitmap.FromRgba(display));
            },cts.Token);
            if(cts.IsCancellationRequested||generation!=_accessoryPreviewGeneration)return;
            _accessoryPreviewBytes=result.Bytes;AccessoryPreviewImage.Source=result.Bitmap;
            if(AccessoryAddFrameButton is not null)AccessoryAddFrameButton.IsEnabled=group.Category.StartsWith("Sleeve ",StringComparison.Ordinal);
            AccessoryDetailText.Text=$"{group.Label}\\n{group.Category}\\nID: {group.Id}\\nNative: {group.Sizes}\\n{group.Bundles}" + (group.Category.StartsWith("Sleeve ")? "\\nCard ratio preview (raw PNG export unchanged)":"");
        }
        catch(OperationCanceledException){}
        catch(Exception ex){if(generation==_accessoryPreviewGeneration)AccessoryDetailText.Text=$"{group.Label}\\nPreview unavailable: {ex.Message}";}
        finally
        {
            if(acquired)_accessoryPreviewGate.Release();
            if(ReferenceEquals(_accessoryPreviewCancellation,cts))_accessoryPreviewCancellation=null;
            try{File.Delete(temp);}catch{}
        }
    }

    private async void AccessoryReplace_Click(object sender,RoutedEventArgs e)
    {
        if(_accessoryEditing||_accessoryScan is not null||AccessoryList.SelectedItem is not AccessoryGroup group)return;
        var dialog=new OpenFileDialog{Filter="Images|*.png;*.jpg;*.jpeg;*.webp;*.bmp",CheckFileExists=true};
        if(dialog.ShowDialog(this)!=true)return;
        string temp=Path.Combine(VCVH.Core.Data.PortableStorage.TempDirectory,$"vcvh-framing-{Guid.NewGuid():N}.png");
        try
        {
            var targets=AccessoryEditService.ValidateGroup(group);
            var info=SafeImage.Identify(dialog.FileName);
            if((long)info.Width*info.Height>100_000_000)throw new InvalidDataException("Image exceeds the 100 megapixel editing limit.");
            using var source=SafeImage.Load<Rgba32>(dialog.FileName);
            if(CardCaseVariants.IsCardCase(group.Category))
            {
                await ReplaceCardCaseOrientationAsync(group,targets,source);
                return;
            }
            bool sleeve=group.Category.StartsWith("Sleeve ",StringComparison.Ordinal);
            var crop=new AccessoryCropWindow(this,source,sleeve,temp,cardCase:CardCaseVariants.IsCardCase(group.Category),
                nativeSleeveWidth:sleeve?targets[0].Width:0,nativeSleeveHeight:sleeve?targets[0].Height:0,caseOrientation:group.Category);
            if(crop.ShowDialog()!=true)return;
            string warning=CardCaseVariants.IsCardCase(group.Category)
                ? "\nOnly this orientation is replaced. Original sprite geometry is retained; artwork beyond the original silhouette can be clipped in the game." : "";
            if(MessageBox.Show(this,$"Replace {group.Label} ({group.Category}) in {group.Textures.Count} bundle(s)? Close the target application before continuing. Original bundles will be backed up."+warning,"Studio Art",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
            await EditAccessoryAsync(group,temp,crop.ReinterpretCardCase);
        }
        catch(Exception ex){AccessoryStatusText.Text="Image preparation failed: "+ex.Message;}
        finally{try{File.Delete(temp);}catch{}}
    }

    private async Task ReplaceCardCaseOrientationAsync(AccessoryGroup group,AccessoryTexture[] targets,
        SixLabors.ImageSharp.Image<Rgba32> source)
    {
        string player=GamePathBox.Text;
        string backup=Path.Combine(new VCVH.Core.Backup.BackupService().RootDirectory,"accessories");
        string folder=Path.Combine(VCVH.Core.Data.PortableStorage.TempDirectory,"vcvh-case-slots-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var images=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            _accessoryEditing=true;
            foreach(var target in targets.OrderBy(t=>CardCaseVariants.Slot(t.Category,t.Name,t.Width,t.Height)=="Small"?0:targetSlot(t)))
            {
                string slot=CardCaseVariants.Slot(target.Category,target.Name,target.Width,target.Height)!;
                string reference=Path.Combine(folder,target.Bundle+"-reference.png");
                string output=Path.Combine(folder,target.Bundle+".png");
                bool original;
                SetUiBusy(true);
                try{original=await Task.Run(()=>AccessoryEditService.ExtractCardCaseReference(player,target,backup,reference));}
                finally{SetUiBusy(false);}
                var bitmap=new System.Windows.Media.Imaging.BitmapImage();
                bitmap.BeginInit();bitmap.CacheOption=System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                using(var stream=File.OpenRead(reference)){bitmap.StreamSource=stream;bitmap.EndInit();}
                bitmap.Freeze();
                var crop=new AccessoryCropWindow(this,source,false,output,cardCase:true,
                    caseOrientation:$"{group.Category} / {slot} ({images.Count+1}/{targets.Length})",
                    caseWidth:target.Width,caseHeight:target.Height,caseReference:bitmap,originalReference:original);
                if(crop.ShowDialog()!=true)return;
                images.Add(target.Bundle,output);
            }
            if(MessageBox.Show(this,$"Apply {images.Count} individually framed native textures for {group.Label}? Close the game before continuing. Existing original backups are retained.",
                "Card case",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
            if(!string.Equals(player,GamePathBox.Text,StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Installation changed.");
            AccessoryEditButtons.IsEnabled=false;AccessoryList.IsEnabled=false;
            SetUiBusy(true);
            try
            {
                await Task.Run(()=>AccessoryEditService.ExecuteCardCaseOrientation(player,group,images,backup));
                AccessoryStatusText.Text="All selected native slots independently replaced and pixel-verified.";
            }
            finally{SetUiBusy(false);AccessoryEditButtons.IsEnabled=true;AccessoryList.IsEnabled=true;}
        }
        finally
        {
            _accessoryEditing=false;
            try{Directory.Delete(folder,true);}catch(IOException){}catch(UnauthorizedAccessException){}
            if(string.Equals(player,GamePathBox.Text,StringComparison.OrdinalIgnoreCase))
                AccessorySelection_Changed(AccessoryList,null!);
        }
        static int targetSlot(AccessoryTexture t)=>CardCaseVariants.Slot(t.Category,t.Name,t.Width,t.Height)=="Medium"?1:2;
    }

    private async void AccessoryAddFrame_Click(object sender,RoutedEventArgs e)
    {
        if(_accessoryEditing||_accessoryScan is not null||AccessoryList.SelectedItem is not AccessoryGroup group||
            !group.Category.StartsWith("Sleeve ",StringComparison.Ordinal))return;
        string temp=Path.Combine(VCVH.Core.Data.PortableStorage.TempDirectory,$"vcvh-sleeve-frame-{Guid.NewGuid():N}.png");
        string raw=Path.Combine(VCVH.Core.Data.PortableStorage.TempDirectory,$"vcvh-sleeve-source-{Guid.NewGuid():N}.png");
        try
        {
            var target=AccessoryEditService.ValidateGroup(group).Single();
            // Re-read the installed artwork; never use an old preview as the edit source.
            using(var reader=new CardArtBundleService())
                reader.ExtractTexturePng(target.Path,raw,target.Name,nativeSize:true);
            using var source=SafeImage.Load<Rgba32>(raw);
            var crop=new AccessoryCropWindow(this,source,true,temp,frameOnly:true);
            if(crop.ShowDialog()!=true)return;
            if(MessageBox.Show(this,$"Apply the frame to {group.Label}? Close the target application before continuing. Original backup will be retained.","Studio Art",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
            await EditAccessoryAsync(group,temp);
        }
        catch(Exception ex){AccessoryStatusText.Text="Frame preparation failed: "+ex.Message;}
        finally{try{File.Delete(temp);File.Delete(raw);}catch{}}
    }

    private async void AccessoryRestore_Click(object sender,RoutedEventArgs e)
    {
        if(_accessoryEditing||_accessoryScan is not null||AccessoryList.SelectedItem is not AccessoryGroup group)return;
        if(MessageBox.Show(this,$"Restore the verified backups for {group.Label}? Close the target application before continuing.","Studio Art",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
        await EditAccessoryAsync(group,null);
    }

    private async Task EditAccessoryAsync(AccessoryGroup group,string? image,bool reinterpretCardCase=false)
    {
        string player=GamePathBox.Text;
        string backup=Path.Combine(new VCVH.Core.Backup.BackupService().RootDirectory,"accessories");
        _accessoryEditing=true;
        ++_accessoryPreviewGeneration;_accessoryPreviewBytes=null;
        AccessoryEditButtons.IsEnabled=false;AccessoryList.IsEnabled=false;
        SetUiBusy(true);
        try
        {
            AccessoryStatusText.Text=image is null?"Restoring verified backups…":"Preparing and verifying replacement bundles…";
            await Task.Run(()=>AccessoryEditService.Execute(player,group,image,backup,reinterpretCardCase));
            AccessoryStatusText.Text=image is null?"Original backups restored.":"Replacement verified.";
        }
        catch(Exception ex){AccessoryStatusText.Text="Accessory edit failed: "+ex.Message;}
        finally
        {
            _accessoryEditing=false;AccessoryEditButtons.IsEnabled=true;AccessoryList.IsEnabled=true;
            SetUiBusy(false);
            if(string.Equals(player,GamePathBox.Text,StringComparison.OrdinalIgnoreCase))
                AccessorySelection_Changed(AccessoryList,null!);
        }
    }

    private async void AccessoryExtractFull_Click(object sender,RoutedEventArgs e)
    {
        if(_accessoryEditing||_accessoryScan is not null||_uiBusyDepth>0||
            AccessoryList.SelectedItem is not AccessoryGroup group||!CardCaseVariants.IsCardCase(group.Category))return;
        string player=GamePathBox.Text;
        var catalog=_accessories.ToArray();
        try{CardCaseExtractionService.Plan(group,catalog);}
        catch(Exception ex){AccessoryStatusText.Text="Full extraction unavailable: "+ex.Message;return;}
        string destination=Path.Combine(AppContext.BaseDirectory,"exports","original-deck-cases");
        Directory.CreateDirectory(destination);
        SetUiBusy(true);
        try
        {
            var progress=new Progress<string>(s=>{AccessoryStatusText.Text=s;Status(s);});
            string folder=await Task.Run(()=>CardCaseExtractionService.Extract(player,group,catalog,destination,progress));
            AccessoryStatusText.Text="Extracted 7 native PNGs, README and template information: "+folder;
            Status(AccessoryStatusText.Text);
            if(MessageBox.Show(this,"All seven textures extracted.\nOpen the folder now?\n\n"+folder,"Studio Art",MessageBoxButton.YesNo,MessageBoxImage.Information)==MessageBoxResult.Yes)
                try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(folder){UseShellExecute=true});}
                catch(Exception ex){AccessoryStatusText.Text="Extraction completed; could not open folder: "+ex.Message;}
        }
        catch(Exception ex){AccessoryStatusText.Text="Full extraction failed: "+ex.Message;Status(AccessoryStatusText.Text);}
        finally{SetUiBusy(false);}
    }

    private void AccessoryExport_Click(object sender,RoutedEventArgs e)
    {
        if(_accessoryPreviewBytes is null || AccessoryList.SelectedItem is not AccessoryGroup group)return;
        var dialog=new SaveFileDialog{Filter="PNG (*.png)|*.png",FileName=VCVH.Core.Imaging.ImagePreparation.Slugify(group.Label)+"-"+group.Id+".png"};
        if(dialog.ShowDialog(this)!=true)return;
        try{File.WriteAllBytes(dialog.FileName,_accessoryPreviewBytes);}
        catch(Exception ex){AccessoryStatusText.Text="Export failed: "+ex.Message;}
    }
}
