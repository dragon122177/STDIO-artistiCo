using System.Text.RegularExpressions;
namespace VCVH.Core.Data;

/// <summary>Delete only known, expired, regenerable preview PNGs. Never traverse subdirectories or delete rollback bundles.</summary>
public static class TemporaryPreviewCleanup
{
    private static readonly Regex Name=new(@"\A(?:floowan-preview|floowan-of-preview|vcvh-accessory|vcvh-wallpaper-preview)-[0-9a-f]{32}\.png\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    public static bool IsExpiredPreview(FileInfo info,DateTime utcNow) =>
        Name.IsMatch(info.Name)&&(info.Attributes&FileAttributes.ReparsePoint)==0&&
        info.LastWriteTimeUtc<utcNow.AddDays(-7);

    public static (int Files,long Bytes,int Skipped) Clean(string directory,DateTime utcNow)
    {
        if(!Directory.Exists(directory)||(File.GetAttributes(directory)&FileAttributes.ReparsePoint)!=0)return (0,0,0);
        int files=0,skipped=0;long bytes=0;
        foreach(string path in Directory.EnumerateFiles(directory,"*.png",SearchOption.TopDirectoryOnly))
        {
            if(!Name.IsMatch(Path.GetFileName(path)))continue;
            try
            {
                var info=new FileInfo(path);
                if(!IsExpiredPreview(info,utcNow))continue;
                long length=info.Length;
                using(var probe=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.None))
                {if(probe.Length!=length)continue;}
                File.Delete(path);files++;bytes+=length;
            }
            catch(IOException){skipped++;}catch(UnauthorizedAccessException){skipped++;}
        }
        return (files,bytes,skipped);
    }
}
