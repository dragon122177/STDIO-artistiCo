using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.RegularExpressions;
using AssetsTools.NET;
using AssetsTools.NET.Extra;
using VCVH.Core.Assets;
using VCVH.Core.Game;

namespace VCVH.Core.Data;

public sealed record AccessoryTexture(string Category, string Id, string Name, string Bundle,
    string Path, int Width, int Height);
public sealed record AccessoryGroup(string Category, string Id, IReadOnlyList<AccessoryTexture> Textures)
{
    public string Sizes => string.Join(", ", Textures.Select(x => $"{x.Width}×{x.Height}").Distinct());
    public string Bundles => string.Join(", ", Textures.Select(x => x.Bundle).Distinct());
    public IReadOnlyDictionary<string,string> Names { get; init; } = new Dictionary<string,string>();
    public string? DisplayName { get; init; }
    public string Label => DisplayName ?? $"{Category} {Id}";
    public AccessoryGroup InLanguage(string locale) => this with
    {
        DisplayName = Names.TryGetValue(locale,out var name) ? name :
            Names.TryGetValue("en-us",out var english) ? english : null
    };
    public bool Matches(string query) =>
        string.IsNullOrWhiteSpace(query) || Id.Contains(query,StringComparison.OrdinalIgnoreCase) ||
        Category.Contains(query,StringComparison.OrdinalIgnoreCase) ||
        Bundles.Contains(query,StringComparison.OrdinalIgnoreCase) ||
        Names.Values.Any(n=>n.Contains(query,StringComparison.OrdinalIgnoreCase));
    public string Status => CardCaseVariants.IsCardCase(Category)
        ? (CardCaseVariants.Complete(Category,Id,Textures.Select(t=>(t.Name,t.Width,t.Height)))?"Complete":"Partial")
        : Category == CoinVariants.Category ? (CoinVariants.Complete(Id,Textures) ? "3 sizes" : "Partial")
        : Category == "Profile icon" ? 
        (new[] {128,256,512}.All(n => Textures.Any(t=>t.Width==n && t.Height==n)) ? "3 sizes" : "Partial") : "Detected";
}
public sealed record AccessoryDiscoveryResult(IReadOnlyList<AccessoryGroup> Groups, int Scanned, int Cached, int Skipped,
    int NewSleeves = 0, int NewIcons = 0, int Removed = 0, bool HadBaseline = false, int NewCardCases = 0, int NewCoins = 0);
public sealed record AccessoryNameTable(string Locale, Dictionary<string,string> Items);
public sealed record AccessoryCacheEntry(long Length, long Modified, AccessoryTexture[] Textures, AccessoryNameTable[]? Names = null);

public sealed partial class CardCatalogExtractor
{
    // Match both the resource family and texture name. Never classify from dimensions alone.
    public static AccessoryTexture? IdentifyAccessory(string container, string name, string bundle,
        string path, int width, int height)
    {
        if (width<=0 || height<=0) return null;
        string key=container.Replace('\\','/').ToLowerInvariant();
        if (key.Contains("/protector/common/") || key.Contains("/protector/tcg/") || key.Contains("/protector/ocg/"))
        {
            var m=Regex.Match(name,@"^ProtectorIcon(?<id>[0-9]+)(?:$|[_-])",RegexOptions.IgnoreCase);
            if(!m.Success) return null;
            var category=key.Contains("/protector/ocg/")?"Sleeve OCG":
                key.Contains("/protector/tcg/")?"Sleeve TCG":"Sleeve common";
            return new(category,m.Groups["id"].Value,name,bundle,path,width,height);
        }
        if (key.Contains("assets/resourcesassetbundle/images/deckcase"))
            return CardCaseVariants.Identify(name,bundle,path,width,height);
        if (CoinVariants.IsContainer(key))
            return CoinVariants.Identify(name,bundle,path,width,height);
        if (key.Contains("images/profileicon/") && width==height)
        {
            var m=Regex.Match(name,@"^ProfileIcon[_-]?(?<id>[0-9]{7})(?![0-9])",RegexOptions.IgnoreCase);
            if(m.Success) return new("Profile icon",m.Groups["id"].Value,name,bundle,path,width,height);
        }
        return null;
    }

    public static IReadOnlyList<AccessoryGroup> GroupAccessories(IEnumerable<AccessoryTexture> items) =>
        items.GroupBy(x=>(x.Category,x.Id)).Select(g=>new AccessoryGroup(g.Key.Category,g.Key.Id,
            g.DistinctBy(x=>(x.Bundle,x.Name,x.Width,x.Height)).OrderBy(x=>x.Width).ToArray()))
        .OrderBy(g=>g.Category).ThenBy(g=>g.Id,StringComparer.Ordinal).ToArray();

    public static AccessoryDiscoveryResult DiscoverAccessories(string playerPath, string cachePath,
        IProgress<string>? progress=null, CancellationToken token=default, bool fullScan=false)
    {
        var files=EnumerateBundleFiles(playerPath)
            .Where(p=>Regex.IsMatch(Path.GetFileName(p),@"^[0-9a-fA-F]{8}$"))
            .DistinctBy(p=>Path.GetFileName(p).ToLowerInvariant()).ToArray(); // local before base
        var saved=ResourceIndexStorage.Load<AccessoryCacheEntry>(cachePath);
        bool hadBaseline=saved is not null;
        var old=saved??new(StringComparer.OrdinalIgnoreCase);
        var next=new ConcurrentDictionary<string,AccessoryCacheEntry>(StringComparer.OrdinalIgnoreCase);
        int scanned=0,cached=0,skipped=0,done=0;
        var classData=ClassDataLocator.FindClassDataPath();
        Parallel.ForEach(files,new ParallelOptions{CancellationToken=token,MaxDegreeOfParallelism=Math.Clamp(Environment.ProcessorCount/2,1,4)},
            ()=>new ScanWorker(classData),
            (path,_,worker)=>
            {
                try
                {
                    var fi=new FileInfo(path);
                    long length=fi.Length,modified=fi.LastWriteTimeUtc.Ticks;
                    if(!fullScan&&old.TryGetValue(path,out var prior)&&AccessoryCacheMatches(prior,path,length,modified))
                    { next[path]=prior; Interlocked.Increment(ref cached); }
                    else
                    {
                        var found=ReadAccessoryBundle(worker,path);
                        fi.Refresh();
                        if(fi.Length!=length||fi.LastWriteTimeUtc.Ticks!=modified)
                            throw new IOException("Resource changed during discovery; retry after update.");
                        next[path]=new(length,modified,found.Textures,found.Names);
                        Interlocked.Increment(ref scanned);
                    }
                }
                catch(Exception ex) when(ex is not OperationCanceledException)
                {
                    Interlocked.Increment(ref skipped);
                    // Preserve last successful metadata without stamping the new version;
                    // the next incremental pass retries the unreadable changed bundle.
                    if(old.TryGetValue(path,out var previous)&&AccessoryCacheMatches(previous,path,previous.Length,previous.Modified))next[path]=previous;
                }
                int completed=Interlocked.Increment(ref done);
                if(completed%250==0 || completed==files.Length)
                    progress?.Report($"Discovering assets: {completed:N0}/{files.Length:N0}");
                return worker;
            },
            worker=>worker.Dispose());
        token.ThrowIfCancellationRequested();
        if(files.Length==0)throw new InvalidDataException("No local resource bundles found; existing cache preserved.");
        var folder=Path.GetDirectoryName(Path.GetFullPath(cachePath))!;
        Directory.CreateDirectory(folder);
        string temp=cachePath+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            File.WriteAllText(temp,JsonSerializer.Serialize(next));
            File.Move(temp,cachePath,true);
        }
        finally { if(File.Exists(temp)) File.Delete(temp); }
        var groups=BuildAccessoryGroups(next,files);
        var delta=ResourceCatalogDelta.Compare(
            GroupAccessories(old.Where(p=>AccessoryCacheMatches(p.Value,p.Key,p.Value.Length,p.Value.Modified)).SelectMany(p=>p.Value.Textures)).Select(g=>(g.Category,g.Id)),
            groups.Select(g=>(g.Category,g.Id)));
        return new(groups,scanned,cached,skipped,
            delta.Added.Count(x=>x.Category.StartsWith("Sleeve ",StringComparison.Ordinal)),
            delta.Added.Count(x=>x.Category=="Profile icon"),delta.Removed.Count,hadBaseline,
            delta.Added.Where(x=>CardCaseVariants.IsCardCase(x.Category)).Select(x=>x.Id).Distinct().Except(old.Where(p=>AccessoryCacheMatches(p.Value,p.Key,p.Value.Length,p.Value.Modified)).SelectMany(p=>p.Value.Textures).Where(t=>CardCaseVariants.IsCardCase(t.Category)).Select(t=>t.Id)).Count(),
            delta.Added.Count(x=>x.Category==CoinVariants.Category));
    }

    // Reads only the saved JSON index. Never enumerates or opens game bundles.
    public static IReadOnlyList<AccessoryGroup>? LoadAccessoryCatalog(string playerPath,string cachePath)
    {
        var saved=ResourceIndexStorage.Load<AccessoryCacheEntry>(cachePath);
        if(saved is null)return null;
        if(saved.Values.Any(e=>e is null||e.Textures is null))
            throw new InvalidDataException("Invalid accessory index. Run Find new resources.");
        string local=Path.GetFullPath(BundlePathResolver.GetLocalDataRoot(playerPath)).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
        var order=saved.Keys.OrderBy(k=>k.StartsWith(local,StringComparison.OrdinalIgnoreCase)?0:1)
            .ThenBy(k=>k,StringComparer.OrdinalIgnoreCase);
        return BuildAccessoryGroups(saved,order);
    }

    public static bool AccessoryCacheMatches(AccessoryCacheEntry? entry,string path,long length,long modified) =>
        entry is not null&&entry.Length==length&&entry.Modified==modified&&entry.Textures is not null&&
        entry.Textures.All(t=>t is not null&&string.Equals(t.Path,path,StringComparison.OrdinalIgnoreCase)&&
            string.Equals(t.Bundle,Path.GetFileName(path),StringComparison.OrdinalIgnoreCase)&&
            t.Width>0&&t.Height>0&&!string.IsNullOrWhiteSpace(t.Name)&&!string.IsNullOrWhiteSpace(t.Id));

    private static AccessoryGroup[] BuildAccessoryGroups(IReadOnlyDictionary<string,AccessoryCacheEntry> entries,IEnumerable<string> orderedPaths)
    {
        var names=new Dictionary<string,Dictionary<string,string>>(StringComparer.OrdinalIgnoreCase);
        // A local table wins over a shipped table. Deterministic within the same tier.
        foreach(var path in orderedPaths)
        {
            if(!entries.TryGetValue(path,out var entry))continue;
            foreach(var table in entry.Names ?? Array.Empty<AccessoryNameTable>())
            {
                if(!names.TryGetValue(table.Locale,out var map))
                    names[table.Locale]=map=new(StringComparer.OrdinalIgnoreCase);
                foreach(var item in table.Items)map.TryAdd(item.Key,item.Value);
            }
        }
        return GroupAccessories(entries.Values.SelectMany(e=>e.Textures)).Select(g=>
        {
            string key=AccessoryNames.ItemKey(g.Id);
            var localized=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach(var pair in names)
                if(pair.Value.TryGetValue(key,out var label))localized[pair.Key]=label;
            return (g with { Names=localized }).InLanguage("en-us");
        }).ToArray();
    }

    private static (AccessoryTexture[] Textures, AccessoryNameTable[] Names) ReadAccessoryBundle(ScanWorker worker,string path)
    {
        var result=new List<AccessoryTexture>();
        var names=new List<AccessoryNameTable>();
        try
        {
            foreach(var file in worker.Reader.Read(path))
            {
                using var stream=file.OpenRead();
                var assets=new AssetsFileInstance(stream,path+"/"+file.Name);
                CollectAccessories(worker,assets,path,result,names);
            }
        }
        catch(UnsupportedBundleCompressionException)
        {
            result.Clear(); names.Clear();
            var bundle=worker.Manager.LoadBundleFile(path,unpackIfPacked:true);
            if(bundle?.file is null) throw new InvalidDataException("Unreadable bundle");
            for(int i=0;i<bundle.file.BlockAndDirInfo.DirectoryInfos.Count;i++)
            {
                if(!bundle.file.IsAssetsFile(i)) continue;
                var assets=worker.Manager.LoadAssetsFileFromBundle(bundle,i,false);
                if(assets?.file is not null) CollectAccessories(worker,assets,path,result,names);
            }
        }
        finally { worker.Manager.UnloadAll(unloadClassData:false); }
        return (result.Distinct().ToArray(),names.ToArray());
    }

    private static void CollectAccessories(ScanWorker worker,AssetsFileInstance assets,string path,List<AccessoryTexture> result,List<AccessoryNameTable> names)
    {
        worker.EnsureTypesFor(assets);
        var manager=worker.Manager;
        var containers=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var locales=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var info in assets.file.GetAssetsOfType(AssetClassID.AssetBundle))
        {
            var field=manager.GetBaseField(assets,info);
            var container=field["m_Container"];
            if(container.IsDummy) continue;
            var list=container["Array"]; if(list.IsDummy) list=container;
            foreach(var entry in list)
            {
                var key=entry["first"].AsString;
                if(string.IsNullOrWhiteSpace(key)) continue;
                var lower=key.Replace('\\','/').ToLowerInvariant();
                var locale=Regex.Match(lower, @"/texts/(?<lang>[a-z]{2}(?:-[a-z]{2})?)/ids_item\.bytes$");
                if(locale.Success)locales.Add(locale.Groups["lang"].Value);
                if(lower.Contains("/protector/")||lower.Contains("images/profileicon/")||lower.Contains("assets/resourcesassetbundle/images/deckcase")||CoinVariants.IsContainer(lower)) containers.Add(key);
            }
        }
        if(locales.Count==1)
        {
            foreach(var info in assets.file.GetAssetsOfType(AssetClassID.TextAsset))
            {
                var field=manager.GetBaseField(assets,info);
                if(!string.Equals(field["m_Name"].AsString,"IDS_ITEM",StringComparison.OrdinalIgnoreCase))continue;
                names.Add(new(locales.Single(),AccessoryNames.Decode(ReadTextAssetBytes(field))));
            }
        }
        if(containers.Count==0) return;
        foreach(var info in assets.file.GetAssetsOfType(AssetClassID.Texture2D))
        {
            var field=manager.GetBaseField(assets,info);
            var name=field["m_Name"].AsString ?? "";
            foreach(var key in containers)
            {
                var item=IdentifyAccessory(key,name,Path.GetFileName(path),path,
                    field["m_Width"].AsInt,field["m_Height"].AsInt);
                if(item is not null) result.Add(item);
            }
        }
    }
}
