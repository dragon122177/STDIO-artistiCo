using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using VCVH.Core.Assets;
using VCVH.Core.Data;

namespace VCVH.Desktop;

public partial class MainWindow
{
    private IReadOnlyList<AccessoryGroup> _accessories=Array.Empty<AccessoryGroup>();
    private CancellationTokenSource? _accessoryScan;
    private string? _discoveredAccessoryPath;
    private int _accessoryPreviewGeneration;
    private byte[]? _accessoryPreviewBytes;

    private void CancelAccessoryDiscovery() => _accessoryScan?.Cancel();

    private void InvalidateAccessoryDiscovery()
    {
        CancelAccessoryDiscovery();
        _discoveredAccessoryPath=null;
        _accessories=Array.Empty<AccessoryGroup>();
        ++_accessoryPreviewGeneration;
        _accessoryPreviewBytes=null;
        if(AccessoryList is not null) AccessoryList.ItemsSource=_accessories;
        if(AccessoryPreviewImage is not null) AccessoryPreviewImage.Source=null;
    }

    private async Task DiscoverAccessoriesAsync(bool refresh=false)
    {
        if(_accessoryScan is not null) return;
        string path=GamePathBox.Text;
        if(string.IsNullOrWhiteSpace(path)) { AccessoryStatusText.Text="Select an installation first.";return; }
        if(!refresh && string.Equals(path,_discoveredAccessoryPath,StringComparison.OrdinalIgnoreCase)) return;
        using var cts=new CancellationTokenSource();
        _accessoryScan=cts;
        AccessoryStatusText.Text="Reading installed resource metadata…";
        var progress=new Progress<string>(s=>{if(!cts.IsCancellationRequested)AccessoryStatusText.Text=s;});
        try
        {
            string key=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(path).ToUpperInvariant())));
            string cache=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"VCVH","AccessoryCache","v1-"+key+".json");
            var result=await Task.Run(()=>CardCatalogExtractor.DiscoverAccessories(path,cache,progress,cts.Token),cts.Token);
            if(cts.IsCancellationRequested || !string.Equals(path,GamePathBox.Text,StringComparison.OrdinalIgnoreCase))return;
            _accessories=result.Groups;_discoveredAccessoryPath=path;
            FilterAccessories();
            AccessoryStatusText.Text=$"{result.Groups.Count:N0} resources • {result.Scanned:N0} scanned • {result.Cached:N0} cached • {result.Skipped:N0} unreadable. Read-only discovery.";
        }
        catch(OperationCanceledException){AccessoryStatusText.Text="Discovery cancelled.";}
        catch(Exception ex){AccessoryStatusText.Text="Discovery failed: "+ex.Message;}
        finally{_accessoryScan=null;}
    }

    private async void AccessoryRefresh_Click(object sender,RoutedEventArgs e)=>await DiscoverAccessoriesAsync(true);
    private void AccessoryCancel_Click(object sender,RoutedEventArgs e)=>CancelAccessoryDiscovery();
    private void AccessoryFilter_Changed(object sender,RoutedEventArgs e)=>FilterAccessories();
    private void FilterAccessories()
    {
        if(AccessoryList is null||AccessoryTypeBox is null||AccessorySearchBox is null)return;
        var query=AccessorySearchBox.Text.Trim();
        int type=AccessoryTypeBox.SelectedIndex;
        AccessoryList.ItemsSource=_accessories.Where(x=>
            (type==0 || (type==1 && x.Category.StartsWith("Sleeve")) || (type==2 && x.Category=="Profile icon"))
            && (query.Length==0 || x.Label.Contains(query,StringComparison.OrdinalIgnoreCase)
                || x.Bundles.Contains(query,StringComparison.OrdinalIgnoreCase))).ToArray();
    }

    private async void AccessorySelection_Changed(object sender,SelectionChangedEventArgs e)
    {
        int generation=++_accessoryPreviewGeneration;
        _accessoryPreviewBytes=null;
        if(AccessoryPreviewImage is null || AccessoryDetailText is null)return;
        AccessoryPreviewImage.Source=null;
        if(AccessoryList.SelectedItem is not AccessoryGroup group)return;
        AccessoryDetailText.Text=$"{group.Label}\n{group.Sizes}\n{group.Bundles}\nLoading preview…";
        var target=group.Textures.OrderByDescending(x=>x.Width).First();
        string temp=Path.Combine(Path.GetTempPath(),$"vcvh-accessory-{Guid.NewGuid():N}.png");
        try
        {
            var bytes=await Task.Run(()=>{
                using var reader=new CardArtBundleService();
                var info=reader.ReadTextureInfo(target.Path);
                if(info.Name!=target.Name)throw new InvalidOperationException("Bundle contains multiple textures; exact preview selection is not available yet.");
                reader.ExtractTexturePng(target.Path,temp);
                return File.ReadAllBytes(temp);
            });
            if(generation!=_accessoryPreviewGeneration)return;
            var image=new System.Windows.Media.Imaging.BitmapImage();
            image.BeginInit(); image.CacheOption=System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            using var stream=new MemoryStream(bytes); image.StreamSource=stream;image.EndInit();image.Freeze();
            _accessoryPreviewBytes=bytes;AccessoryPreviewImage.Source=image;
            AccessoryDetailText.Text=$"{group.Label}\n{group.Sizes}\n{group.Bundles}";
        }
        catch(Exception ex){if(generation==_accessoryPreviewGeneration)AccessoryDetailText.Text=$"{group.Label}\nPreview unavailable: {ex.Message}";}
        finally{try{File.Delete(temp);}catch{}}
    }

    private void AccessoryExport_Click(object sender,RoutedEventArgs e)
    {
        if(_accessoryPreviewBytes is null || AccessoryList.SelectedItem is not AccessoryGroup group)return;
        var dialog=new SaveFileDialog{Filter="PNG (*.png)|*.png",FileName=group.Label+".png"};
        if(dialog.ShowDialog(this)!=true)return;
        try{File.WriteAllBytes(dialog.FileName,_accessoryPreviewBytes);}
        catch(Exception ex){AccessoryStatusText.Text="Export failed: "+ex.Message;}
    }
}
