using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.RegularExpressions;
using AssetsTools.NET.Extra;
using VCVH.Core.Assets;
using VCVH.Core.Game;

namespace VCVH.Core.Data;

public sealed record UnifiedResourceScan(Dictionary<string,CardBundleIndexEntry> Cards,
    AccessoryGroup[] Accessories,WallpaperTexture[] Wallpapers,int Scanned,int Cached,int Skipped,
    bool CardDataReadFailed);

public sealed partial class CardCatalogExtractor
{
    // Keep the existing on-disk schemas so an upgrade does not discard a baseline.
    // Only open a bundle if one of its required family classifications is missing or stale.
    public static UnifiedResourceScan ScanUnified(string player,string cardCache,string accessoryCache,string wallpaperCache,
        IProgress<string>? progress=null,CancellationToken token=default)
    {
        if(!GamePathLocator.IsValidGamePath(player,out var error))throw new InvalidDataException(error);
        var files=EnumerateBundleFiles(player).Where(p=>Regex.IsMatch(Path.GetFileName(p),@"\A[0-9a-fA-F]{8}\z"))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if(files.Length==0)throw new InvalidDataException("No resource bundles; existing indexes preserved.");
        var primary=files.DistinctBy(p=>Path.GetFileName(p).ToLowerInvariant()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var oldCards=CardBundleIndex.Load(cardCache);
        var oldAccessories=LoadFamily<AccessoryCacheEntry>(accessoryCache);
        var oldWallpapers=LoadFamily<WallpaperCacheEntry>(wallpaperCache);
        var cards=new ConcurrentDictionary<string,CardBundleIndexEntry>(StringComparer.OrdinalIgnoreCase);
        var accessories=new ConcurrentDictionary<string,AccessoryCacheEntry>(StringComparer.OrdinalIgnoreCase);
        var wallpapers=new ConcurrentDictionary<string,WallpaperCacheEntry>(StringComparer.OrdinalIgnoreCase);
        int scanned=0,cached=0,skipped=0,done=0,cardDataFailed=0;
        string classData=ClassDataLocator.FindClassDataPath();
        Parallel.ForEach(files,new ParallelOptions{CancellationToken=token,MaxDegreeOfParallelism=Math.Clamp(Environment.ProcessorCount/2,1,4)},
            ()=>new ScanWorker(classData),(path,_,worker)=>
            {
                bool active=primary.Contains(path);
                oldCards.TryGetValue(path,out var pc);
                oldAccessories.TryGetValue(path,out var pa);
                oldWallpapers.TryGetValue(path,out var pw);
                try
                {
                    var stamp=new FileInfo(path);long length=stamp.Length,modified=stamp.LastWriteTimeUtc.Ticks;
                    bool needCard=!CardBundleIndex.Matches(pc,length,modified);
                    bool needAccessory=active&&!(pa is not null&&pa.Length==length&&pa.Modified==modified&&pa.Textures is not null);
                    bool needWallpaper=active&&!(pw is not null&&CacheMatches(pw,path,length,modified));
                    if(!needCard)cards[path]=pc!;
                    if(active&&!needAccessory)accessories[path]=pa!;
                    if(active&&!needWallpaper)wallpapers[path]=pw!;
                    if(!needCard&&!needAccessory&&!needWallpaper){Interlocked.Increment(ref cached);}
                    else
                    {
                        var payload=new CardDataPayloads();
                        var arts=new ConcurrentDictionary<int,string>();var artPaths=new ConcurrentDictionary<int,string>();
                        var textures=new List<AccessoryTexture>();var names=new List<AccessoryNameTable>();
                        var layers=new List<WallpaperTexture>();
                        bool data=needCard&&IsCardDataSizeCandidate(length),illust=needCard&&IsIllustrationSizeCandidate(length);
                        if(data||illust||needAccessory||needWallpaper)
                        {
                            void Collect(AssetsFileInstance asset,bool isolated)
                            {
                                if(data||illust)CollectFromAssetsFile(worker,asset,Path.GetFileName(path),path,data,illust,payload,arts,artPaths);
                                if(needAccessory)CollectAccessories(worker,asset,path,textures,names);
                                if(needWallpaper)CollectWallpaper(worker,asset,path,layers,isolated);
                            }
                            try
                            {
                                IReadOnlyList<BundleSerializedFile>? serialized=null;
                                try{serialized=worker.Reader.Read(path);}
                                catch(UnsupportedBundleCompressionException){}
                                if(serialized is not null)
                                {
                                    foreach(var file in serialized)
                                    {
                                        using var stream=file.OpenRead();
                                        var asset=new AssetsFileInstance(stream,path+"/"+file.Name);
                                        Collect(asset,serialized.Count==1);
                                    }
                                }
                                else
                                {
                                    var bundle=worker.Manager.LoadBundleFile(path,unpackIfPacked:true);
                                    if(bundle?.file is null)throw new InvalidDataException("Unreadable bundle.");
                                    for(int i=0;i<bundle.file.BlockAndDirInfo.DirectoryInfos.Count;i++)
                                    {
                                        if(!bundle.file.IsAssetsFile(i))continue;
                                        var asset=worker.Manager.LoadAssetsFileFromBundle(bundle,i,false);
                                        if(asset?.file is null)throw new InvalidDataException("Unreadable serialized resource.");
                                        Collect(asset,false);
                                    }
                                }
                            }
                            finally{worker.Manager.UnloadAll(unloadClassData:false);}
                            Interlocked.Increment(ref scanned);
                        }
                        stamp.Refresh();
                        if(stamp.Length!=length||stamp.LastWriteTimeUtc.Ticks!=modified)throw new IOException("Bundle changed during sync.");
                        if(needCard)cards[path]=new(length,modified,arts.Keys.Order().ToArray(),payload.Indx,payload.Name,payload.Desc,payload.Prop);
                        if(needAccessory)accessories[path]=new(length,modified,textures.Distinct().ToArray(),names.ToArray());
                        if(needWallpaper)wallpapers[path]=new(length,modified,layers.Distinct().ToArray());
                    }
                }
                catch(Exception ex) when(ex is not OperationCanceledException and not OutOfMemoryException)
                {
                    Interlocked.Increment(ref skipped);
                    if(pc is not null&&pc.ArtIds is not null)
                    {
                        cards.TryAdd(path,pc);
                        if(pc.Indx is not null||pc.Name is not null||pc.Desc is not null||pc.Prop is not null)
                            Interlocked.Exchange(ref cardDataFailed,1);
                    }
                    if(active&&pa is not null&&pa.Textures is not null)accessories.TryAdd(path,pa);
                    if(active&&pw is not null&&pw.Rows is not null)wallpapers.TryAdd(path,pw);
                }
                int n=Interlocked.Increment(ref done);
                if(n%1000==0||n==files.Length)progress?.Report($"Unified index {n:N0}/{files.Length:N0} · opened {scanned:N0} · reused {cached:N0} · unreadable {skipped:N0}");
                return worker;
            },worker=>worker.Dispose());
        token.ThrowIfCancellationRequested();
        var grouped=BuildAccessoryGroups(accessories,files.Where(primary.Contains));
        var rows=wallpapers.Values.SelectMany(x=>x.Rows).Distinct().OrderBy(x=>x.Id).ThenBy(x=>x.Region).ThenBy(x=>x.Name).ToArray();
        SaveFamily(accessoryCache,accessories);
        SaveFamily(wallpaperCache,wallpapers);
        // Card index is committed only after successful decryption/catalog construction.
        return new(new(cards,StringComparer.OrdinalIgnoreCase),grouped,rows,scanned,cached,skipped,cardDataFailed!=0);
    }

    private static Dictionary<string,T> LoadFamily<T>(string path) where T:class
    {
        try
        {
            if(File.Exists(path))
            {
                using var stream=File.OpenRead(path);
                if(stream.Length<=256L*1024*1024)
                {
                    var saved=JsonSerializer.Deserialize<Dictionary<string,T>>(stream);
                    if(saved is not null)return new(saved,StringComparer.OrdinalIgnoreCase);
                }
            }
        }
        catch(IOException){}catch(JsonException){}catch(UnauthorizedAccessException){}
        return new(StringComparer.OrdinalIgnoreCase);
    }
    private static void SaveFamily<T>(string path,ConcurrentDictionary<string,T> entries)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            using(var stream=new FileStream(temp,FileMode.CreateNew))JsonSerializer.Serialize(stream,entries);
            File.Move(temp,path,true);
        }
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
}
