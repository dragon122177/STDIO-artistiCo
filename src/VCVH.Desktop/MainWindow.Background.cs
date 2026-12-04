using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using VCVH.Core.Assets;
using VCVH.Core.Game;
using VCVH.Core.Imaging;
using SixLabors.ImageSharp.Formats.Png;

namespace VCVH.Desktop;

public partial class MainWindow
{
    private BackgroundInspection? _background;
    private readonly BackgroundLibrary _backgroundLibrary=new();
    private bool _backgroundEditing;
    private sealed record BackgroundChoice(string Name,string? Path);
    private bool _backgroundLoading;
    private int _backgroundGeneration;
    private BackgroundFileStamp? _backgroundStamp;
    private string? _backgroundLoadedPath;
    private bool _backgroundVerified;
    private string BackgroundCachePath(string player)=>BackgroundPreviewCache.PathFor(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"VCVH","BackgroundCache"),player);

    private void InvalidateBackground()
    {
        ++_backgroundGeneration;_background=null;_backgroundStamp=null;_backgroundLoadedPath=null;_backgroundVerified=false;
        if(BackgroundPreview is not null)BackgroundPreview.Source=null;
        if(BackgroundExportButton is not null)BackgroundExportButton.IsEnabled=false;
        if(BackgroundReportButton is not null)BackgroundReportButton.IsEnabled=false;
        if(BackgroundApplyButton is not null)BackgroundApplyButton.IsEnabled=false;
        if(BackgroundRestoreButton is not null)BackgroundRestoreButton.IsEnabled=false;
        if(BackgroundStatus is not null)BackgroundStatus.Text="Load saved preview or refresh installed background manually.";
        if(BackgroundDiagnostics is not null)BackgroundDiagnostics.Text="";
    }
    private void DisplayBackground(SavedBackgroundPreview saved,string player,bool verified)
    {
        using var stream=new MemoryStream(saved.Inspection.Png);
        var bitmap=new BitmapImage();bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;
        bitmap.StreamSource=stream;bitmap.DecodePixelWidth=Math.Min(1200,saved.Inspection.Background.Width);bitmap.EndInit();bitmap.Freeze();
        _background=saved.Inspection;_backgroundStamp=saved.Stamp;_backgroundLoadedPath=player;_backgroundVerified=verified;
        BackgroundPreview.Source=bitmap;
        BackgroundDiagnostics.Text=(verified?"Verified installed resource.":"Saved inspection — not rechecked against the current game file.")+"\n\n"+_background.Report();
        BackgroundStatus.Text=$"{_background.Background.Name} • {_background.Background.Width} × {_background.Background.Height} • "+(verified?"Verified installed texture.":"Saved preview. No game scan. Refresh manually after a game update.");
        BackgroundExportButton.IsEnabled=BackgroundReportButton.IsEnabled=BackgroundRestoreButton.IsEnabled=true;
        BackgroundApplyButton.IsEnabled=(BackgroundLibraryBox.SelectedItem as BackgroundChoice)?.Path is not null;
    }

    private async Task LoadSavedBackgroundAsync()
    {
        if(_backgroundEditing||_backgroundLoading||BackgroundStatus is null||string.IsNullOrWhiteSpace(GamePathBox.Text))return;
        string player=GamePathBox.Text;
        if(string.Equals(_backgroundLoadedPath,player,StringComparison.OrdinalIgnoreCase))return;
        int generation=++_backgroundGeneration;
        bool initialize=false;
        _backgroundLoading=true;
        try
        {
            if(BackgroundLibraryBox.ItemsSource is null)RefreshBackgroundLibrary();
            var saved=await Task.Run(()=>BackgroundPreviewCache.Load(BackgroundCachePath(player)));
            if(generation!=_backgroundGeneration||!string.Equals(player,GamePathBox.Text,StringComparison.OrdinalIgnoreCase))return;
            _backgroundLoadedPath=player;
            if(saved is null){initialize=true;BackgroundStatus.Text="Initializing background preview once…";}
            else DisplayBackground(saved,player,false);
        }
        catch(Exception ex){if(generation==_backgroundGeneration){initialize=true;BackgroundStatus.Text="Saved preview unavailable; reading background once: "+ex.Message;}}
        finally{_backgroundLoading=false;}
        if(initialize&&generation==_backgroundGeneration)await ReadBackgroundAsync(true);
    }
    private async Task ReadBackgroundAsync(bool force=false,bool sync=false)
    {
        if(!force){await LoadSavedBackgroundAsync();return;}
        if(_backgroundEditing||_backgroundLoading||BackgroundStatus is null||string.IsNullOrWhiteSpace(GamePathBox.Text))return;
        string player=GamePathBox.Text;
        int generation=++_backgroundGeneration;
        _backgroundLoading=true;
        try
        {
            if(BackgroundLibraryBox.ItemsSource is null)RefreshBackgroundLibrary();
            BackgroundApplyButton.IsEnabled=BackgroundRestoreButton.IsEnabled=false;
            BackgroundStatus.Text="Refreshing installed background…";
            var memory=_background is not null&&_backgroundStamp is not null?new SavedBackgroundPreview(_backgroundStamp,_background):null;
            var result=await Task.Run(()=>
            {
                string file=GamePathLocator.ResolveUnity3dPath(player);
                var stamp=BackgroundFileStamp.Read(file);
                if(sync)
                {
                    var cached=memory;
                    if(cached is null)
                    {
                        try{cached=BackgroundPreviewCache.Load(BackgroundCachePath(player));}
                        catch(IOException){}catch(System.Text.Json.JsonException){}catch(UnauthorizedAccessException){}
                    }
                    if(cached is not null&&cached.Stamp==stamp)return (Saved:cached,Warning:(string?)null,Reused:true);
                }
                var inspection=SharedBackgroundReader.Inspect(player);
                if(stamp!=BackgroundFileStamp.Read(file))throw new IOException("Resource changed during inspection.");
                var saved=new SavedBackgroundPreview(stamp,inspection);
                string? warning=null;
                try{BackgroundPreviewCache.Save(BackgroundCachePath(player),saved);}
                catch(Exception ex){warning=ex.Message;}
                return (Saved:saved,Warning:warning,Reused:false);
            });
            if(generation!=_backgroundGeneration||!string.Equals(player,GamePathBox.Text,StringComparison.OrdinalIgnoreCase))return;
            BackgroundLibraryBox.SelectedIndex=0;
            DisplayBackground(result.Saved,player,true);
            if(result.Reused)BackgroundStatus.Text+=" Unchanged; reused saved preview without opening data.unity3d.";
            if(result.Warning is not null)BackgroundStatus.Text+=" Preview cache could not be saved: "+result.Warning;
        }
        catch(Exception ex)
        {
            if(generation==_backgroundGeneration)
            {
                _backgroundVerified=false;
                BackgroundStatus.Text="Refresh failed; previous preview may be stale. "+ex.Message;
                BackgroundDiagnostics.Text="Previous inspection is not verified. Refresh manually.";
            }
            if(sync)throw;
        }
        finally{_backgroundLoading=false;}
    }
    private void RefreshBackgroundLibrary(string? preferred=null)
    {
        try
        {
            var previous=preferred??(BackgroundLibraryBox.SelectedItem as BackgroundChoice)?.Path;
            var choices=new List<BackgroundChoice>{new("Installed background",null)};
            choices.AddRange(_backgroundLibrary.List().Select(p=>new BackgroundChoice(Path.GetFileNameWithoutExtension(p),p)));
            BackgroundLibraryBox.ItemsSource=choices;
            BackgroundLibraryBox.SelectedItem=choices.FirstOrDefault(x=>string.Equals(x.Path,previous,StringComparison.OrdinalIgnoreCase))??choices[0];
        }
        catch(Exception ex){BackgroundStatus.Text="Library: "+ex.Message;}
    }
    private void BackgroundFolder_Click(object sender,RoutedEventArgs e)
    {
        try{_backgroundLibrary.List();System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(_backgroundLibrary.DirectoryPath){UseShellExecute=true});}
        catch(Exception ex){BackgroundStatus.Text=ex.Message;}
    }
    private void BackgroundRefresh_Click(object sender,RoutedEventArgs e)=>RefreshBackgroundLibrary();
    private void BackgroundImport_Click(object sender,RoutedEventArgs e)
    {
        if(_backgroundEditing||_backgroundLoading)return;
        var dialog=new OpenFileDialog{Filter="Images|*.png;*.jpg;*.jpeg;*.webp;*.bmp",Multiselect=true};
        if(dialog.ShowDialog(this)!=true)return;
        string? last=null;var errors=new List<string>();
        foreach(var file in dialog.FileNames)
            try{last=_backgroundLibrary.Import(file);}catch(Exception ex){errors.Add(Path.GetFileName(file)+": "+ex.Message);}
        RefreshBackgroundLibrary(last);
        if(errors.Count>0)BackgroundStatus.Text=string.Join(Environment.NewLine,errors);
    }
    private void BackgroundLibrary_Changed(object sender,System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if(BackgroundPreview is null||BackgroundApplyButton is null||_backgroundEditing)return;
        var selected=(BackgroundLibraryBox.SelectedItem as BackgroundChoice)?.Path;
        BackgroundApplyButton.IsEnabled=_background is not null&&selected is not null&&!_backgroundLoading;
        try
        {
            byte[]? bytes=_background?.Png;
            if(selected is not null)
            {
                using var pixels=BackgroundLibrary.Load(selected);
                double scale=Math.Min(1,1000d/Math.Max(pixels.Width,pixels.Height));
                using var preview=AccessoryFraming.Render(pixels,Math.Max(1,(int)Math.Round(pixels.Width*scale)),Math.Max(1,(int)Math.Round(pixels.Height*scale)),AccessoryFit.Stretch);
                using var buffer=new MemoryStream();preview.Save(buffer,new PngEncoder());bytes=buffer.ToArray();
            }
            if(bytes is null){BackgroundPreview.Source=null;return;}
            using var stream=new MemoryStream(bytes);
            var bitmap=new BitmapImage();bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;
            bitmap.StreamSource=stream;bitmap.EndInit();bitmap.Freeze();BackgroundPreview.Source=bitmap;
        }
        catch(Exception ex){BackgroundApplyButton.IsEnabled=false;BackgroundStatus.Text="Preview failed: "+ex.Message;}
    }
    private async void BackgroundApply_Click(object sender,RoutedEventArgs e)
    {
        if(_backgroundEditing||_backgroundLoading||_uiBusyDepth>0||_background is null||
            (BackgroundLibraryBox.SelectedItem as BackgroundChoice)?.Path is not string path)return;
        string temp=Path.Combine(Path.GetTempPath(),"vcvh-background-"+Guid.NewGuid().ToString("N")+".png");
        try
        {
            using var pixels=BackgroundLibrary.Load(path);
            var info=_background.Background;
            var window=new AccessoryCropWindow(this,pixels,false,temp,backgroundWidth:info.Width,backgroundHeight:info.Height);
            if(window.ShowDialog()!=true)return;
            if(MessageBox.Show(this,"Replace only the shared background texture? Close the game before continuing. Other resources will be verified.","Studio Art",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
            await EditBackgroundAsync(temp);
        }
        catch(Exception ex){BackgroundStatus.Text="Background preparation failed: "+ex.Message;}
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
    private async void BackgroundRestore_Click(object sender,RoutedEventArgs e)
    {
        if(_backgroundEditing||_backgroundLoading||_uiBusyDepth>0||_background is null)return;
        if(MessageBox.Show(this,"Restore only the backed-up background texture? Close the game before continuing.","Studio Art",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
        await EditBackgroundAsync(null);
    }
    private async Task EditBackgroundAsync(string? image)
    {
        string player=GamePathBox.Text;
        var expectedStamp=_backgroundStamp;
        var expectedTarget=_background?.Background;
        string backup=Path.Combine(new VCVH.Core.Backup.BackupService().RootDirectory,"background");
        _backgroundEditing=true;SetUiBusy(true);
        BackgroundApplyButton.IsEnabled=BackgroundRestoreButton.IsEnabled=false;
        try
        {
            var progress=new Progress<string>(s=>{BackgroundStatus.Text=s;Status(s);});
            var result=await Task.Run(()=>SharedBackgroundEditor.Apply(player,image,backup,progress,expectedStamp,expectedTarget));
            string? warning=null;
            try{await Task.Run(()=>BackgroundPreviewCache.Save(BackgroundCachePath(player),result));}
            catch(Exception ex){warning=ex.Message;}
            InvalidateCardSymbols();InvalidateBackground();
            _backgroundEditing=false;
            BackgroundLibraryBox.SelectedIndex=0;
            DisplayBackground(result,player,true);
            BackgroundStatus.Text=image is null?"Original background texture restored.":"Background replaced; unrelated resources verified.";
            if(warning is not null)BackgroundStatus.Text+=" Preview cache could not be saved: "+warning;
        }
        catch(Exception ex){BackgroundStatus.Text="Background edit failed: "+ex.Message;}
        finally
        {
            _backgroundEditing=false;SetUiBusy(false);
            BackgroundRestoreButton.IsEnabled=_background is not null;
            BackgroundApplyButton.IsEnabled=_background is not null&&(BackgroundLibraryBox.SelectedItem as BackgroundChoice)?.Path is not null;
        }
    }
    private async void BackgroundRead_Click(object sender,RoutedEventArgs e)=>await ReadBackgroundAsync(true);
    private void BackgroundExport_Click(object sender,RoutedEventArgs e)
    {
        if(_background is null)return;
        var dialog=new SaveFileDialog{Filter="PNG (*.png)|*.png",FileName=SharedBackgroundReader.TargetName+".png"};
        if(dialog.ShowDialog(this)!=true)return;
        try{File.WriteAllBytes(dialog.FileName,_background.Png);BackgroundStatus.Text=_backgroundVerified?"Native PNG exported.":"Saved native PNG exported (not rechecked against the game).";}
        catch(Exception ex){BackgroundStatus.Text="Export failed: "+ex.Message;}
    }
    private void BackgroundReport_Click(object sender,RoutedEventArgs e)
    {
        if(_background is null)return;
        var dialog=new SaveFileDialog{Filter="Text (*.txt)|*.txt",FileName="background-diagnostics.txt"};
        if(dialog.ShowDialog(this)!=true)return;
        try{File.WriteAllText(dialog.FileName,_background.Report());BackgroundStatus.Text="Diagnostics exported.";}
        catch(Exception ex){BackgroundStatus.Text="Export failed: "+ex.Message;}
    }
}
