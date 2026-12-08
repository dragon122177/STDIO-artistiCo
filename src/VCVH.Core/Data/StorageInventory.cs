namespace VCVH.Core.Data;

public sealed record StorageFolder(string Name,string Path,long Bytes,long Files,int Skipped,string Policy,bool CanOpen);
public sealed record StorageInventoryResult(StorageFolder[] Folders,long? AvailableBytes,long? VolumeBytes,long ExpiredBytes,long ExpiredFiles,int RootSkipped)
{
    public long TotalBytes=>Folders.Sum(x=>x.Bytes);
    public long TotalFiles=>Folders.Sum(x=>x.Files);
    public bool Incomplete=>RootSkipped>0||Folders.Any(x=>x.Skipped>0);
}

/// <summary>Read-only inventory of the portable installation. Reparse points are never followed.
/// Byte counts are logical file sizes, not allocated disk blocks; inaccessible entries are reported.</summary>
public static class StorageInventory
{
    private static readonly Dictionary<string,string> Policies=new(StringComparer.OrdinalIgnoreCase)
    {
        ["models"]="AI models / Modelos IA · Protected",
        ["backups"]="Originals / Respaldos · Protected",
        ["projects"]="Projects and recovery / Proyectos · Protected",
        ["exports"]="Exports / Exportaciones · Protected",
        ["cache"]="Indexes and runtime / Indices · Protected",
        ["temp"]="Temporary files / Temporales · Expired previews only",
        [".vcvh-updates"]="Updates and recovery / Actualizaciones · Protected",
        ["Appearance"]="Appearance / Apariencia · Protected",
        ["cutins"]="Animations / Animaciones · Protected",
        ["tools"]="Tools / Herramientas · Protected",
        ["frames"]="Frames / Marcos · Protected",
        ["locales"]="Languages / Idiomas · Protected",
        ["licenses"]="Licenses / Licencias · Protected",
        ["logs"]="Diagnostics / Registros · Protected"
    };
    public static bool IsSafeDirectory(string path)
    {
        try
        {
            string? current=System.IO.Path.GetFullPath(path);
            if(!Directory.Exists(current))return false;
            for(;current is not null;current=System.IO.Path.GetDirectoryName(current))
                if((File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0)return false;
            return true;
        }
        catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
    }
    public static StorageInventoryResult Scan(string root,DateTime utcNow,CancellationToken token=default)
    {
        root=System.IO.Path.GetFullPath(root);
        if(!IsSafeDirectory(root))throw new IOException("Program directory is inaccessible or redirected.");
        var folders=new List<StorageFolder>();
        long rootBytes=0,rootFiles=0,expiredBytes=0,expiredFiles=0;
        int rootSkipped=0;
        foreach(var entry in Directory.EnumerateFileSystemEntries(root))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var attrs=File.GetAttributes(entry);
                bool directory=(attrs&FileAttributes.Directory)!=0;
                string name=System.IO.Path.GetFileName(entry);
                if((attrs&FileAttributes.ReparsePoint)!=0)
                {
                    if(directory)folders.Add(new(name,entry,0,0,1,"Linked folder / Not scanned",false));
                    else rootSkipped++;
                    continue;
                }
                if(!directory){rootBytes+=new FileInfo(entry).Length;rootFiles++;continue;}
                var result=Measure(entry,name.Equals("temp",StringComparison.OrdinalIgnoreCase),utcNow,token);
                expiredBytes+=result.ExpiredBytes;expiredFiles+=result.ExpiredFiles;
                folders.Add(new(name,entry,result.Bytes,result.Files,result.Skipped,
                    Policies.TryGetValue(name,out var policy)?policy:"Other local folder / Protected",true));
            }
            catch(IOException){rootSkipped++;}catch(UnauthorizedAccessException){rootSkipped++;}
        }
        folders.Add(new("(root files)",root,rootBytes,rootFiles,rootSkipped,"Executable, databases and other root files / Protected",true));
        long? available=null,total=null;
        try
        {
            var drive=new DriveInfo(System.IO.Path.GetPathRoot(root)!);
            if(drive.IsReady){available=drive.AvailableFreeSpace;total=drive.TotalSize;}
        }
        catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
        return new(folders.OrderByDescending(x=>x.Bytes).ThenBy(x=>x.Name,StringComparer.OrdinalIgnoreCase).ToArray(),
            available,total,expiredBytes,expiredFiles,rootSkipped);
    }
    private static (long Bytes,long Files,int Skipped,long ExpiredBytes,long ExpiredFiles) Measure(string root,bool temporary,DateTime utcNow,CancellationToken token)
    {
        long bytes=0,files=0,expiredBytes=0,expiredFiles=0;int skipped=0;
        var pending=new Stack<string>();pending.Push(root);
        while(pending.Count>0)
        {
            token.ThrowIfCancellationRequested();
            string folder=pending.Pop();
            try
            {
                if((File.GetAttributes(folder)&FileAttributes.ReparsePoint)!=0){skipped++;continue;}
                foreach(string entry in Directory.EnumerateFileSystemEntries(folder))
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        var attrs=File.GetAttributes(entry);
                        if((attrs&FileAttributes.ReparsePoint)!=0){skipped++;continue;}
                        if((attrs&FileAttributes.Directory)!=0){pending.Push(entry);continue;}
                        var info=new FileInfo(entry);
                        long length=info.Length;
                        bytes+=length;files++;
                        if(temporary&&string.Equals(folder,root,StringComparison.OrdinalIgnoreCase)&&
                            TemporaryPreviewCleanup.IsExpiredPreview(info,utcNow))
                        {expiredBytes+=length;expiredFiles++;}
                    }
                    catch(IOException){skipped++;}catch(UnauthorizedAccessException){skipped++;}
                }
            }
            catch(IOException){skipped++;}catch(UnauthorizedAccessException){skipped++;}
        }
        return (bytes,files,skipped,expiredBytes,expiredFiles);
    }
}
