using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
using VCVH.Core.Game;

namespace VCVH.Core.Assets;

// One replace-in-place preview per shared data file; not a game backup.
public sealed record BackgroundFileStamp(long Length,long Modified)
{
    public static BackgroundFileStamp Read(string path)
    {
        var info=new FileInfo(path);
        return new(info.Length,info.LastWriteTimeUtc.Ticks);
    }
}
public sealed record SavedBackgroundPreview(BackgroundFileStamp Stamp,BackgroundInspection Inspection);
public static class BackgroundPreviewCache
{
    private const long MaxBytes=192L*1024*1024;
    public static string PathFor(string cacheRoot,string player)
    {
        var shared=Path.GetFullPath(GamePathLocator.ResolveUnity3dPath(player)).ToUpperInvariant();
        string key=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(shared)));
        return Path.Combine(cacheRoot,key+".json");
    }
    private static void Validate(SavedBackgroundPreview saved)
    {
        var info=saved.Inspection?.Background;
        if(saved.Stamp is null||saved.Stamp.Length<=0||info is null||
            !SharedBackgroundReader.IsTarget(info.Name)||info.Width<=0||info.Height<=0||
            (long)info.Width*info.Height>32_000_000||saved.Inspection!.Png is null||
            saved.Inspection.Png.Length<8||saved.Inspection.Png.Length>128*1024*1024||
            saved.Inspection.NearbyTextures is null||saved.Inspection.ClassCounts is null||
            saved.Inspection.NamedAnimationCandidates is null)
            throw new InvalidDataException("Invalid saved background preview. Refresh manually.");
    }
    public static SavedBackgroundPreview? Load(string path)
    {
        if(!File.Exists(path))return null;
        if(new FileInfo(path).Length>MaxBytes)throw new InvalidDataException("Saved background preview is too large.");
        using var stream=File.OpenRead(path);
        var saved=JsonSerializer.Deserialize<SavedBackgroundPreview>(stream)??throw new InvalidDataException("Empty background preview.");
        Validate(saved);return saved;
    }
    public static void Save(string path,SavedBackgroundPreview saved)
    {
        Validate(saved);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            using(var stream=new FileStream(temp,FileMode.CreateNew))JsonSerializer.Serialize(stream,saved);
            if(new FileInfo(temp).Length>MaxBytes)throw new InvalidDataException("Saved background preview is too large.");
            File.Move(temp,path,true);
        }
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
}
