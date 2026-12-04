using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using VCVH.Core.Assets;
using VCVH.Core.Game;

namespace VCVH.Desktop;

public partial class MainWindow
{
    private BackgroundInspection? _background;
    private bool _backgroundLoading;
    private int _backgroundGeneration;
    private (long Length,long Modified)? _backgroundStamp;

    private void InvalidateBackground()
    {
        ++_backgroundGeneration;_background=null;_backgroundStamp=null;
        if(BackgroundPreview is not null)BackgroundPreview.Source=null;
        if(BackgroundExportButton is not null)BackgroundExportButton.IsEnabled=false;
        if(BackgroundReportButton is not null)BackgroundReportButton.IsEnabled=false;
        if(BackgroundStatus is not null)BackgroundStatus.Text="Read the installed background.";
        if(BackgroundDiagnostics is not null)BackgroundDiagnostics.Text="";
    }
    private async Task ReadBackgroundAsync(bool force=false)
    {
        if(_backgroundLoading||BackgroundStatus is null||string.IsNullOrWhiteSpace(GamePathBox.Text))return;
        string player=GamePathBox.Text;
        int generation=++_backgroundGeneration;
        _backgroundLoading=true;
        try
        {
            var file=new FileInfo(GamePathLocator.ResolveUnity3dPath(player));
            var stamp=(file.Length,file.LastWriteTimeUtc.Ticks);
            if(!force&&_background is not null&&_backgroundStamp==stamp)return;
            _background=null;_backgroundStamp=null;BackgroundPreview.Source=null;
            BackgroundExportButton.IsEnabled=BackgroundReportButton.IsEnabled=false;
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
            BackgroundStatus.Text=$"{result.Background.Name} • {result.Background.Width} × {result.Background.Height} • Read-only.";
            BackgroundExportButton.IsEnabled=BackgroundReportButton.IsEnabled=true;
        }
        catch(Exception ex)
        {
            if(generation==_backgroundGeneration)BackgroundStatus.Text="Background inspection failed: "+ex.Message;
        }
        finally{_backgroundLoading=false;}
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
