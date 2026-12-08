namespace VCVH.Core.Data;

/// <summary>Immutable, staged project snapshots. Retention applies only to the current session, not other projects.</summary>
public static class RecoverySnapshots
{
    private static bool PlainDirectory(string path)=>Directory.Exists(path)&&(File.GetAttributes(path)&FileAttributes.ReparsePoint)==0;
    private static void EnsureSafe(string root)
    {
        for(string? p=Path.GetFullPath(root);p is not null;p=Path.GetDirectoryName(p))
            if(Directory.Exists(p)&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)
                throw new IOException("Recovery storage cannot use linked directories.");
        Directory.CreateDirectory(root);
    }
    public static string Save(string root,IReadOnlyCollection<string> allowed,Action<string> write)
    {
        EnsureSafe(root);
        string id=Guid.NewGuid().ToString("N"),stage=Path.Combine(root,".staging-"+id);
        string final=Path.Combine(root,"snapshot-"+DateTime.UtcNow.ToString("yyyyMMddHHmmssfff")+"-"+id);
        Directory.CreateDirectory(stage);
        try
        {
            write(stage);
            if(!File.Exists(Path.Combine(stage,"deckcase_project.json"))||!Known(stage,allowed))
                throw new InvalidDataException("Incomplete recovery snapshot.");
            Directory.Move(stage,final);
        }
        finally{if(PlainDirectory(stage)&&Known(stage,allowed))Directory.Delete(stage,true);}
        try{Prune(root,allowed,2);}catch(IOException){}catch(UnauthorizedAccessException){}
        return final;
    }
    private static bool Known(string directory,IReadOnlyCollection<string> allowed)=>PlainDirectory(directory)&&
        Directory.EnumerateFileSystemEntries(directory).All(p=>File.Exists(p)&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)==0&&allowed.Contains(Path.GetFileName(p)));
    public static void Prune(string root,IReadOnlyCollection<string> allowed,int keep)
    {
        if(!Directory.Exists(root))return;
        EnsureSafe(root);
        var snapshots=Directory.EnumerateDirectories(root,"snapshot-*").OrderByDescending(x=>Path.GetFileName(x),StringComparer.Ordinal).ToArray();
        foreach(var path in snapshots.Skip(Math.Max(0,keep)))
            if(Known(path,allowed))Directory.Delete(path,true);
        if(!Directory.EnumerateFileSystemEntries(root).Any())Directory.Delete(root);
    }
}
