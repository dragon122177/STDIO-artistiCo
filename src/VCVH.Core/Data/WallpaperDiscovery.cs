using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using System.Text.Json;
using AssetsTools.NET;
using AssetsTools.NET.Extra;
using VCVH.Core.Assets;
using VCVH.Core.Game;

namespace VCVH.Core.Data;

public sealed record WallpaperTexture(string Id,string Region,string Name,string Bundle,string Path,int Width,int Height,bool Editable)
{
    public string Size => $"{Width} × {Height}";
    public string Role => WallpaperGrouping.RoleOf(Name);
    public string TreeLabel => $"{Role} · {Name} · {Size} · {Bundle}"+(Editable?"":" (read only)");
}
public sealed record WallpaperScanResult(WallpaperTexture[] Rows,int Scanned,int Skipped,int Cached=0);
public sealed record WallpaperCacheEntry(long Length,long Modified,WallpaperTexture[] Rows);

public sealed partial class CardCatalogExtractor
{
    // Container identity, never card ID or dimensions alone. Shared wallpaper/common is excluded.
    public static (string Id,string Region)? WallpaperIdentity(string container)
    {
        if(string.IsNullOrWhiteSpace(container))return null;
        var match=Regex.Match(container.Replace('\\','/'),
            @"^assets/resourcesassetbundle/wallpaper/wallpaper(?<id>[0-9]{4,8})/(?<region>tcg|ocg|common)/",
            RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        return match.Success?(match.Groups["id"].Value,match.Groups["region"].Value.ToUpperInvariant()):null;
    }

    public static WallpaperScanResult DiscoverWallpapers(string player,IProgress<string>? progress=null,CancellationToken token=default,string? cachePath=null,bool fullScan=false)
    {
        var files=EnumerateBundleFiles(player).Where(p=>Regex.IsMatch(Path.GetFileName(p),@"\A[0-9a-fA-F]{8}\z"))
            .DistinctBy(p=>Path.GetFileName(p).ToLowerInvariant()).ToArray();
        if(files.Length==0)throw new InvalidDataException("No local resource bundles found.");
        var rows=new ConcurrentBag<WallpaperTexture>();
        var old=new Dictionary<string,WallpaperCacheEntry>(StringComparer.OrdinalIgnoreCase);
        if(!fullScan&&cachePath is not null&&File.Exists(cachePath))
        {
            try
            {
                var saved=JsonSerializer.Deserialize<Dictionary<string,WallpaperCacheEntry>>(File.ReadAllText(cachePath));
                if(saved is not null)old=new(saved,StringComparer.OrdinalIgnoreCase);
            }
            catch(JsonException){}
            catch(IOException){}
            catch(UnauthorizedAccessException){}
        }
        var next=new ConcurrentDictionary<string,WallpaperCacheEntry>(StringComparer.OrdinalIgnoreCase);
        int scanned=0,skipped=0,done=0,cached=0;
        string classData=ClassDataLocator.FindClassDataPath();
        Parallel.ForEach(files,new ParallelOptions{CancellationToken=token,MaxDegreeOfParallelism=Math.Clamp(Environment.ProcessorCount/2,1,4)},
            ()=>new ScanWorker(classData),(path,_,worker)=>
            {
                try
                {
                    var stamp=new FileInfo(path);
                    long length=stamp.Length,ticks=stamp.LastWriteTimeUtc.Ticks;
                    if(old.TryGetValue(path,out var prior)&&CacheMatches(prior,path,length,ticks))
                    {
                        next[path]=prior;
                        foreach(var item in prior.Rows)rows.Add(item);
                        Interlocked.Increment(ref cached);
                    }
                    else
                    {
                        var found=ReadWallpaper(worker,path);
                        stamp.Refresh();
                        if(stamp.Length!=length||stamp.LastWriteTimeUtc.Ticks!=ticks)throw new IOException("Bundle changed during scan.");
                        next[path]=new(length,ticks,found);
                        foreach(var item in found)rows.Add(item);
                        Interlocked.Increment(ref scanned);
                    }
                }
                catch(Exception ex) when(ex is not OperationCanceledException){Interlocked.Increment(ref skipped);}
                int n=Interlocked.Increment(ref done);
                if(n%250==0||n==files.Length)progress?.Report($"Checking wallpaper metadata: {n:N0}/{files.Length:N0}");
                return worker;
            },worker=>worker.Dispose());
        token.ThrowIfCancellationRequested();
        if(cachePath is not null)
        {
            string temp=cachePath+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(cachePath))!);
                File.WriteAllText(temp,JsonSerializer.Serialize(next));
                token.ThrowIfCancellationRequested();
                File.Move(temp,cachePath,true);
            }
            catch(IOException){}
            catch(UnauthorizedAccessException){}
            finally{try{if(File.Exists(temp))File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
        }
        return new(rows.Distinct().OrderBy(t=>t.Id).ThenBy(t=>t.Region).ThenBy(t=>t.Name).ThenBy(t=>t.Bundle).ToArray(),scanned,skipped,cached);
    }

    // Saved metadata only; no enumeration of the installation or asset reads.
    public static WallpaperTexture[]? LoadWallpaperCatalog(string cachePath)
    {
        if(!File.Exists(cachePath))return null;
        var saved=JsonSerializer.Deserialize<Dictionary<string,WallpaperCacheEntry>>(File.ReadAllText(cachePath));
        if(saved is null||saved.Values.Any(e=>e is null||e.Rows is null))throw new InvalidDataException("Invalid wallpaper index. Refresh manually.");
        return saved.Where(pair=>CacheMatches(pair.Value,pair.Key,pair.Value.Length,pair.Value.Modified))
            .SelectMany(pair=>pair.Value.Rows).Distinct().OrderBy(t=>t.Id).ThenBy(t=>t.Region).ThenBy(t=>t.Name).ThenBy(t=>t.Bundle).ToArray();
    }

    public static bool CacheMatches(WallpaperCacheEntry entry,string path,long length,long modified) =>
        entry is not null&&entry.Length==length&&entry.Modified==modified&&entry.Rows is not null&&
        entry.Rows.All(row=>row is not null&&string.Equals(row.Path,path,StringComparison.OrdinalIgnoreCase)&&
            string.Equals(row.Bundle,Path.GetFileName(path),StringComparison.OrdinalIgnoreCase)&&row.Width>0&&row.Height>0&&
            !string.IsNullOrWhiteSpace(row.Name)&&!string.IsNullOrWhiteSpace(row.Id)&&
            row.Region is "TCG" or "OCG" or "COMMON");

    public static WallpaperTexture[] InspectWallpaperBundle(string path)
    {
        using var worker=new ScanWorker(ClassDataLocator.FindClassDataPath());
        return ReadWallpaper(worker,path);
    }

    private static WallpaperTexture[] ReadWallpaper(ScanWorker worker,string path)
    {
        var rows=new List<WallpaperTexture>();
        try
        {
            var files=worker.Reader.Read(path);
            foreach(var file in files)
            {
                using var stream=file.OpenRead();
                var assets=new AssetsFileInstance(stream,path+"/"+file.Name);
                CollectWallpaper(worker,assets,path,rows,files.Count==1);
            }
        }
        catch(UnsupportedBundleCompressionException)
        {
            rows.Clear();
            var bundle=worker.Manager.LoadBundleFile(path,unpackIfPacked:true);
            if(bundle?.file is null)throw new InvalidDataException("Unreadable wallpaper bundle.");
            for(int i=0;i<bundle.file.BlockAndDirInfo.DirectoryInfos.Count;i++)
            {
                if(!bundle.file.IsAssetsFile(i))continue;
                var assets=worker.Manager.LoadAssetsFileFromBundle(bundle,i,false);
                if(assets?.file is not null)CollectWallpaper(worker,assets,path,rows,false);
            }
        }
        finally{worker.Manager.UnloadAll(unloadClassData:false);}
        return rows.Distinct().ToArray();
    }

    private static void CollectWallpaper(ScanWorker worker,AssetsFileInstance assets,string path,List<WallpaperTexture> rows,bool singleFile)
    {
        worker.EnsureTypesFor(assets);
        var manager=worker.Manager;
        var keys=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var info in assets.file.GetAssetsOfType(AssetClassID.AssetBundle))
        {
            var field=manager.GetBaseField(assets,info);
            var container=field["m_Container"];
            if(container.IsDummy)continue;
            var list=container["Array"];if(list.IsDummy)list=container;
            foreach(var entry in list)
            {
                string key=entry["first"].AsString;
                if(!string.IsNullOrWhiteSpace(key))keys.Add(key);
            }
        }
        var identities=keys.Select(WallpaperIdentity).Where(x=>x.HasValue).Select(x=>x!.Value).Distinct().ToArray();
        if(identities.Length!=1)return; // ambiguous associations deliberately omitted
        var identity=identities[0];
        var textures=assets.file.GetAssetsOfType(AssetClassID.Texture2D);
        bool isolated=singleFile&&keys.All(k=>WallpaperIdentity(k)==identity)&&textures.Count==1;
        foreach(var info in textures)
        {
            var field=manager.GetBaseField(assets,info);
            string name=field["m_Name"].AsString??"";
            int w=field["m_Width"].AsInt,h=field["m_Height"].AsInt;
            if(string.IsNullOrWhiteSpace(name)||w<=0||h<=0)continue;
            // Editing only an isolated single-texture resource. Other layers are inspection-only.
            rows.Add(new(identity.Id,identity.Region,name,Path.GetFileName(path),path,w,h,
                isolated&&w<=8192&&h<=8192));
        }
    }
}
