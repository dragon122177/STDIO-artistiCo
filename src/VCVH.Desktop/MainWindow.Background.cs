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
    private (long Length,long Modified)? _backgroundStamp;

    private void InvalidateBackground()
    {
        ++_backgroundGeneration;_background=null;_backgroundStamp=null;
        if(BackgroundPreview is not null)BackgroundPreview.Source=null;
        if(BackgroundExportButton is not null)BackgroundExportButton.IsEnabled=false;
        if(BackgroundReportButton is not null)BackgroundReportButton.IsEnabled=false;
        if(BackgroundApplyButton is not null)BackgroundApplyButton.IsEnabled=false;
        if(BackgroundRestoreButton is not null)BackgroundRestoreButton.IsEnabled=false;
        if(BackgroundStatus is not null)BackgroundStatus.Text="Read the installed background.";
        if(BackgroundDiagnostics is not null)BackgroundDiagnostics.Text="";
    }
    private async Task ReadBackgroundAsync(bool force=false)
    {
        if(_backgroundEditing||_backgroundLoading||BackgroundStatus is null||string.IsNullOrWhiteSpace(GamePathBox.Text))return;
        string player=GamePathBox.Text;
        int generation=++_backgroundGeneration;
        _backgroundLoading=true;
        try
        {
            var file=new FileInfo(GamePathLocator.ResolveUnity3dPath(player));
            var stamp=(file.Length,file.LastWriteTimeUtc.Ticks);
            if(BackgroundLibraryBox.ItemsSource is null)RefreshBackgroundLibrary();
            if(!force&&_background is not null&&_backgroundStamp==stamp)return;
            _background=null;_backgroundStamp=null;BackgroundPreview.Source=null;
            BackgroundExportButton.IsEnabled=BackgroundReportButton.IsEnabled=BackgroundApplyButton.IsEnabled=BackgroundRestoreButton.IsEnabled=false;
            BackgroundStatus.Text="Inspecting shared resource file…";
            var result=await Task.Run(()=>SharedBackgroundReader.Inspect(player));
            if(generation!=_backgroundGeneration||!string.Equals(player,GamePathBox.Text,StringComparison.OrdinalIgnoreCase))return;
            file.Refresh();
            if(stamp!=(file.Length,file.LastWriteTimeUtc.Ticks))throw new IOException("Resource changed during inspection.");
            using var stream=new MemoryStream(result.Png);
            var bitmap=new BitmapImage();bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;
            bitmap.StreamSource=stream;bitmap.EndInit();bitmap.Freeze();
            _background=result;_backgroundStamp=stamp;BackgroundPreview.Source=bitmap;
            BackgroundDiagnostics.Text=result.Report();
            BackgroundStatus.Text=$"{result.Background.Name} • {result.Background.Width} × {result.Background.Height} • Installed texture.";
            BackgroundExportButton.IsEnabled=BackgroundReportButton.IsEnabled=BackgroundRestoreButton.IsEnabled=true;
            BackgroundApplyButton.IsEnabled=(BackgroundLibraryBox.SelectedItem as BackgroundChoice)?.Path is not null;
        }
        catch(Exception ex)
        {
            if(generation==_backgroundGeneration)BackgroundStatus.Text="Background inspection failed: "+ex.Message;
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
        string backup=Path.Combine(new VCVH.Core.Backup.BackupService().RootDirectory,"background");
        _backgroundEditing=true;SetUiBusy(true);
        BackgroundApplyButton.IsEnabled=BackgroundRestoreButton.IsEnabled=false;
        try
        {
            var progress=new Progress<string>(s=>{BackgroundStatus.Text=s;Status(s);});
            await Task.Run(()=>SharedBackgroundEditor.Apply(player,image,backup,progress));
            InvalidateCardSymbols();InvalidateBackground();
            _backgroundEditing=false;
            BackgroundLibraryBox.SelectedIndex=0;
            await ReadBackgroundAsync(true);
            BackgroundStatus.Text=image is null?"Original background texture restored.":"Background replaced; unrelated resources verified.";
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
        try{File.WriteAllBytes(dialog.FileName,_background.Png);BackgroundStatus.Text="Native PNG exported.";}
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
