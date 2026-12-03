using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace VCVH.Core.Imaging;

public sealed class SleeveFrameLibrary
{
    public string DirectoryPath { get; }
    public SleeveFrameLibrary(string? directory=null)
    {
        DirectoryPath=directory??Path.Combine(AppContext.BaseDirectory,"SleeveFrames");
    }
    public string[] List()
    {
        Directory.CreateDirectory(DirectoryPath);
        return Directory.EnumerateFiles(DirectoryPath).Where(p=>string.Equals(Path.GetExtension(p),".png",StringComparison.OrdinalIgnoreCase))
            .OrderBy(Path.GetFileName,StringComparer.OrdinalIgnoreCase).ToArray();
    }
    public static Image<Rgba32> LoadFrame(string path)
    {
        if(!string.Equals(Path.GetExtension(path),".png",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Choose a transparent PNG frame.");
        using(var file=File.OpenRead(path))
        {
            Span<byte> signature=stackalloc byte[8];
            file.ReadExactly(signature);
            if(!signature.SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}))
                throw new InvalidDataException("The selected file is not PNG.");
        }
        var info=SafeImage.Identify(path);
        if(info.Width<=0||info.Height<=0||(long)info.Width*info.Height>16_000_000)
            throw new InvalidDataException("Frame exceeds the 16 megapixel limit.");
        var image=SafeImage.Load<Rgba32>(path);
        if(image.Frames.Count!=1){image.Dispose();throw new InvalidDataException("Use a static PNG frame.");}
        return image;
    }
    public string Import(string path)
    {
        using var validated=LoadFrame(path);
        Directory.CreateDirectory(DirectoryPath);
        string name=Path.GetFileNameWithoutExtension(path);
        string dest=Path.Combine(DirectoryPath,name+".png");
        if(string.Equals(Path.GetFullPath(path),Path.GetFullPath(dest),StringComparison.OrdinalIgnoreCase))return dest;
        for(int i=2;File.Exists(dest);i++)dest=Path.Combine(DirectoryPath,$"{name} ({i}).png");
        // Copy without replacing an existing library asset.
        File.Copy(path,dest,false);
        return dest;
    }
}
