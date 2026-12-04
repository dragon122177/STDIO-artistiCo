using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using SixLabors.ImageSharp.Formats.Png;
using VCVH.Core.Imaging;

namespace VCVH.Desktop;

public partial class MainWindow
{
    private bool _applicationBackgroundBusy;
    private static string ApplicationBackgroundPath=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"VCVH","Appearance","background.png");
    private static BitmapSource ReadApplicationBackground(string path)
    {
        var bmp=new BitmapImage();bmp.BeginInit();bmp.CacheOption=BitmapCacheOption.OnLoad;
        using(var stream=File.OpenRead(path)){bmp.StreamSource=stream;bmp.EndInit();}
        bmp.Freeze();return bmp;
    }
    private void DisplayApplicationBackground(BitmapSource? bitmap)
    {
        ApplicationBackgroundImage.Source=bitmap;
        ApplicationBackgroundDim.Visibility=bitmap is null?Visibility.Collapsed:Visibility.Visible;
        MainTabs.Background=bitmap is null?(Brush)FindResource("BgBrush"):Brushes.Transparent;
    }
    private async Task LoadApplicationBackgroundAsync()
    {
        if(_applicationBackgroundBusy)return;
        _applicationBackgroundBusy=true;
        try
        {
            string path=ApplicationBackgroundPath;
            if(File.Exists(path))DisplayApplicationBackground(await Task.Run(()=>ReadApplicationBackground(path)));
        }
        catch(Exception ex){Status("App background unavailable: "+ex.Message);}
        finally{_applicationBackgroundBusy=false;}
    }
    private async void ChangeApplicationBackground_Click(object sender,RoutedEventArgs e)
    {
        if(_applicationBackgroundBusy||_uiBusyDepth>0)return;
        if(_personalTheme is not null){PersonalThemeStudio_Click(sender,e);return;}
        var dialog=new OpenFileDialog{Filter="Images|*.png;*.jpg;*.jpeg;*.webp;*.bmp",CheckFileExists=true};
        if(dialog.ShowDialog(this)!=true)return;
        _applicationBackgroundBusy=true;
        try
        {
            var bitmap=await Task.Run(()=>
            {
                var info=SafeImage.Identify(dialog.FileName);
                if(info.Width<=0||info.Height<=0||(long)info.Width*info.Height>32_000_000)
                    throw new InvalidDataException("Choose an image up to 32 megapixels.");
                using var source=SafeImage.Load<Rgba32>(dialog.FileName);
                if(source.Frames.Count!=1)throw new InvalidDataException("Choose a static image.");
                if(source.Width>2560||source.Height>1440)
                    source.Mutate(ctx=>ctx.Resize(new SixLabors.ImageSharp.Processing.ResizeOptions
                    {Size=new SixLabors.ImageSharp.Size(2560,1440),Mode=SixLabors.ImageSharp.Processing.ResizeMode.Max}));
                string path=ApplicationBackgroundPath;
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
                try
                {
                    using(var stream=new FileStream(temp,FileMode.CreateNew))source.Save(stream,new PngEncoder());
                    var preview=ReadApplicationBackground(temp);
                    File.Move(temp,path,true);
                    return preview;
                }
                finally{if(File.Exists(temp))File.Delete(temp);}
            });
            DisplayApplicationBackground(bitmap);
            Status("Studio Art background updated. Game files unchanged.");
        }
        catch(Exception ex){Status("App background failed: "+ex.Message);}
        finally{_applicationBackgroundBusy=false;}
    }
    private void ResetApplicationBackground_Click(object sender,RoutedEventArgs e)
    {
        if(_applicationBackgroundBusy||_uiBusyDepth>0)return;
        if(_personalTheme is not null){PersonalThemeStudio_Click(sender,e);return;}
        try
        {
            if(File.Exists(ApplicationBackgroundPath))File.Delete(ApplicationBackgroundPath);
            DisplayApplicationBackground(null);
            Status("Default Studio Art background restored.");
        }
        catch(Exception ex){Status("Reset failed: "+ex.Message);}
    }
}
