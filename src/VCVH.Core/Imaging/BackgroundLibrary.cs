using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Formats.Png;

namespace VCVH.Core.Imaging;

public sealed class BackgroundLibrary
{
    public string DirectoryPath { get; }
    public BackgroundLibrary(string? directory=null)=>DirectoryPath=directory??Path.Combine(AppContext.BaseDirectory,"Backgrounds");
    public string[] List()
    {
        Directory.CreateDirectory(DirectoryPath);
        return Directory.EnumerateFiles(DirectoryPath).Where(p=>IsSupported(p)).OrderBy(p=>Path.GetFileName(p),StringComparer.OrdinalIgnoreCase).ToArray();
    }
    public static bool IsSupported(string path)=>Path.GetExtension(path).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".webp" or ".bmp";
    public static Image<Rgba32> Load(string path)
    {
        if(!IsSupported(path))throw new InvalidDataException("Choose a static PNG, JPG, WebP or BMP.");
        var info=SafeImage.Identify(path);
        if(info.Width<=0||info.Height<=0||(long)info.Width*info.Height>40_000_000)
            throw new InvalidDataException("Image exceeds the 40 megapixel limit.");
        var pixels=SafeImage.Load<Rgba32>(path);
        if(pixels.Frames.Count!=1){pixels.Dispose();throw new InvalidDataException("Animated images are not supported in this phase.");}
        return pixels;
    }
    public string Import(string path)
    {
        using var pixels=Load(path);
        Directory.CreateDirectory(DirectoryPath);
        string name=Path.GetFileNameWithoutExtension(path),dest=Path.Combine(DirectoryPath,name+".png");
        if(string.Equals(Path.GetFullPath(path),Path.GetFullPath(dest),StringComparison.OrdinalIgnoreCase))return dest;
        for(int i=2;File.Exists(dest);i++)dest=Path.Combine(DirectoryPath,$"{name} ({i}).png");
        string temp=dest+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{pixels.Save(temp,new PngEncoder());File.Move(temp,dest,false);return dest;}
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
}
