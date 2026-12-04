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

    private void InvalidateWallpapers()
    {
        ++_wallpaperGeneration;
        _wallpaperScan?.Cancel();
        _wallpapers=Array.Empty<WallpaperTexture>();
        if(WallpaperList is null)return;
        WallpaperList.ItemsSource=_wallpapers;
        WallpaperPreview.Source=null;WallpaperDetail.Text="";
        WallpaperExtractButton.IsEnabled=WallpaperEditButton.IsEnabled=false;
        WallpaperStatus.Text="Find wallpapers in the selected installation.";
    }
    private async void WallpaperScan_Click(object sender,RoutedEventArgs e)
    {
        if(_wallpaperScan is not null||_wallpaperWorking||_uiBusyDepth>0)return;
        string player=GamePathBox.Text;
        if(string.IsNullOrWhiteSpace(player)){WallpaperStatus.Text="Select an installation.";return;}
        InvalidateWallpapers();
        using var cts=new CancellationTokenSource();
        _wallpaperScan=cts;
        WallpaperStatus.Text="Reading wallpaper bundle metadata…";
        try
        {
            var progress=new Progress<string>(s=>{if(!cts.IsCancellationRequested)WallpaperStatus.Text=s;});
            var result=await Task.Run(()=>CardCatalogExtractor.DiscoverWallpapers(player,progress,cts.Token),cts.Token);
            if(cts.IsCancellationRequested||!string.Equals(player,GamePathBox.Text,StringComparison.OrdinalIgnoreCase))return;
            _wallpapers=result.Rows;FilterWallpapers();
            WallpaperStatus.Text=$"{result.Rows.Length} layers · {result.Rows.Select(r=>(r.Id,r.Region)).Distinct().Count()} wallpaper variants · {result.Skipped} unreadable bundles. Only isolated layers are editable.";
        }
        catch(OperationCanceledException){WallpaperStatus.Text="Scan cancelled.";}
        catch(Exception ex){WallpaperStatus.Text="Scan failed: "+ex.Message;}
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
        int generation=++_wallpaperGeneration;
        if(WallpaperPreview is null)return;
        WallpaperPreview.Source=null;
        WallpaperExtractButton.IsEnabled=WallpaperEditButton.IsEnabled=false;
        if(WallpaperList.SelectedItem is not WallpaperTexture item)return;
        string player=GamePathBox.Text;
        WallpaperDetail.Text=$"Wallpaper {item.Id} / {item.Region}\n{item.Name}\n{item.Size}\n{item.Bundle}\n"+(item.Editable?"Isolated texture candidate":"Inspection only");
        string temp=Path.Combine(Path.GetTempPath(),"vcvh-wallpaper-preview-"+Guid.NewGuid().ToString("N")+".png");
        try
        {
            await Task.Run(()=>WallpaperPack.Extract(player,item,temp));
            if(generation!=_wallpaperGeneration)return;
            var bitmap=new BitmapImage();bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;
            using(var stream=File.OpenRead(temp)){bitmap.StreamSource=stream;bitmap.DecodePixelWidth=Math.Min(1200,item.Width);bitmap.EndInit();}
            bitmap.Freeze();WallpaperPreview.Source=bitmap;
            WallpaperExtractButton.IsEnabled=true;WallpaperEditButton.IsEnabled=item.Editable;
        }
        catch(Exception ex){if(generation==_wallpaperGeneration)WallpaperDetail.Text+="\nPreview unavailable: "+ex.Message;}
        finally{if(File.Exists(temp))File.Delete(temp);}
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
            var crop=new AccessoryCropWindow(this,source,false,temp,backgroundWidth:item.Width,backgroundHeight:item.Height){Title="Adjust wallpaper texture"};
            if(crop.ShowDialog()!=true)return;
            var save=new SaveFileDialog{Filter="ZIP (*.zip)|*.zip",FileName=$"VCVH-wallpaper-{item.Id}-{item.Region}-{item.Bundle}.zip"};
            if(save.ShowDialog(this)!=true)return;
            _wallpaperWorking=true;SetUiBusy(true);
            try
            {
                await Task.Run(()=>WallpaperPack.ExportEdited(player,item,temp,save.FileName));
                WallpaperStatus.Text="Verified wallpaper ZIP exported. No game files changed.";
            }
            finally{_wallpaperWorking=false;SetUiBusy(false);}
        }
        catch(Exception ex){WallpaperStatus.Text="Wallpaper export failed: "+ex.Message;}
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
}
