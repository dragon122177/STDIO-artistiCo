using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using VCVH.Core.Assets;
using VCVH.Core.Backup;
using VCVH.Core.Data;
using VCVH.Core.Game;
using VCVH.Core.Imaging;
using VCVH.Core.Models;

namespace VCVH.Core.Services;

// Import only identified standard texture resources. Reconstruct candidates from the
// current installed bundle, never copy foreign serialized objects into the game.
public sealed class StandardModImport : IDisposable
{
    private const long MaxBundle=128L*1024*1024,MaxTotal=2L*1024*1024*1024;
    private const int MaxBundles=1024;
    private sealed record Original(string Name,int Width,int Height,string Sha256);
    private sealed record Target(StandardModItem Item,StandardModFile File,string Path,string Root,bool Accessory);
    private sealed record Work(Target Target,string Before,string Candidate,string BeforeHash,string CandidateHash,TextureInfo Info);
    private readonly string _player,_stage;
    private readonly List<Work> _work=new();
    private bool _preserveRecovery,_applied;
    public bool HasManifest {get;private set;}
    public StandardModItem[] Items {get;private set;}=Array.Empty<StandardModItem>();
    public int ChangedCount=>_work.Count(w=>w.BeforeHash!=w.CandidateHash);
    public int UnchangedCount=>_work.Count-ChangedCount;
    private StandardModImport(string player,string stage){_player=player;_stage=stage;}

    public static string? BundleCode(string path)
    {
        // Do not normalize slashes, dot segments, prefixes, or absolute paths.
        var m=Regex.Match(path,@"\A0000/(?<prefix>[0-9a-fA-F]{2})/(?<code>[0-9a-fA-F]{8})\z",RegexOptions.CultureInvariant);
        if(!m.Success||!m.Groups["code"].Value.StartsWith(m.Groups["prefix"].Value,StringComparison.OrdinalIgnoreCase))return null;
        return m.Groups["code"].Value.ToLowerInvariant();
    }
    private static bool IsDirectory(string path)=>path=="0000/"||Regex.IsMatch(path,@"\A0000/[0-9a-fA-F]{2}/\z");
    private static string Hash(string path)=>InstalledModIntegrity.Hash(path);
    private static void CopyBounded(Stream source,Stream output,long expected,long limit)
    {
        if(expected<0||expected>limit)throw new InvalidDataException("ZIP entry exceeds limit.");
        byte[] buffer=new byte[81920];long total=0;int n;
        while((n=source.Read(buffer,0,buffer.Length))>0)
        {
            total+=n;if(total>expected||total>limit)throw new InvalidDataException("ZIP entry exceeded declared size.");
            output.Write(buffer,0,n);
        }
        if(total!=expected)throw new InvalidDataException("ZIP entry length mismatch.");
    }

    public static StandardModImport Prepare(string player,string archive,Func<string,CardRecord?> findCard,
        IReadOnlyList<AccessoryGroup> accessories,IReadOnlyList<WallpaperTexture> wallpapers,
        string cardBackupRoot,string accessoryBackupRoot,string wallpaperBackupRoot,IProgress<string>? progress=null)
    {
        if(!GamePathLocator.IsValidGamePath(player,out var error))throw new InvalidDataException(error);
        string stage=Path.Combine(VCVH.Core.Data.PortableStorage.TempDirectory,"vcvh-standard-import-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        var plan=new StandardModImport(player,stage);
        try
        {
            var codes=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            StandardModItem[]? declared=null;
            Dictionary<string,string>? hashes=null;
            using(var zip=ZipFile.OpenRead(archive))
            {
                if(zip.Entries.Count>MaxBundles*2+16)throw new InvalidDataException("Too many ZIP entries.");
                long total=0;var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach(var entry in zip.Entries)
                {
                    string name=entry.FullName;
                    if(!seen.Add(name))throw new InvalidDataException("Duplicate ZIP entry: "+name);
                    if(IsDirectory(name)&&entry.Length==0)continue;
                    if(name.Equals("README.txt",StringComparison.OrdinalIgnoreCase))
                    {
                        if(entry.Length>1024*1024)throw new InvalidDataException("README too large.");
                        continue;
                    }
                    if(name.Equals("manifest.json",StringComparison.OrdinalIgnoreCase))
                    {
                        using var buffer=new MemoryStream();
                        using(var input=entry.Open())CopyBounded(input,buffer,entry.Length,4*1024*1024);
                        buffer.Position=0;using var doc=JsonDocument.Parse(buffer);
                        var root=doc.RootElement;
                        if(root.GetProperty("formatVersion").GetInt32()!=1)throw new InvalidDataException("Unsupported manifest version.");
                        declared=root.GetProperty("resources").Deserialize<StandardModItem[]>()??throw new InvalidDataException("Empty manifest.");
                        StandardModZip.ValidateSelection(declared);
                        var map=root.GetProperty("sha256").Deserialize<Dictionary<string,string>>()??throw new InvalidDataException("Missing manifest hashes.");
                        hashes=new(map,StringComparer.OrdinalIgnoreCase);plan.HasManifest=true;
                        continue;
                    }
                    if(name.Equals(StandardModZip.VFrameEntry,StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Mixed ZIP: extract Overframes.vframe and import it with Overframe import. Standard resources are in 0000; follow the included README. No files were installed.");
                    string code=BundleCode(name)??throw new InvalidDataException("Unsupported ZIP entry: "+name);
                    if(!codes.Add(code)||codes.Count>MaxBundles||entry.Length<=0||entry.Length>MaxBundle||
                        (total+=entry.Length)>MaxTotal)throw new InvalidDataException("Duplicate or oversized bundle payload.");
                    using var inputBundle=entry.Open();
                    using var destination=new FileStream(Path.Combine(stage,code),FileMode.CreateNew);
                    CopyBounded(inputBundle,destination,entry.Length,MaxBundle);
                }
            }
            if(codes.Count==0)throw new InvalidDataException("ZIP contains no standard resource bundles.");
            if(plan.HasManifest)
            {
                if(declared is null||hashes is null||!codes.SetEquals(hashes.Keys)||
                    !codes.SetEquals(declared.SelectMany(x=>x.Files).Select(f=>f.Bundle)))
                    throw new InvalidDataException("Manifest and ZIP bundle lists differ.");
                foreach(var code in codes)
                    if(!string.Equals(hashes[code],Hash(Path.Combine(stage,code)),StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Manifest SHA-256 mismatch: "+code);
            }

            var items=new List<StandardModItem>();
            var targets=new List<Target>();
            var remaining=new HashSet<string>(codes,StringComparer.OrdinalIgnoreCase);
            void Add(StandardModItem item,string root,bool accessory,Func<string,string?> expectedPath)
            {
                foreach(var f in item.Files)
                {
                    if(!remaining.Remove(f.Bundle))throw new InvalidDataException("Ambiguous or incomplete resource: "+item.Name);
                    string path=BundlePathResolver.ResolveExistingBundlePath(player,f.Bundle);
                    string? expected=expectedPath(f.Bundle);
                    if(expected is not null&&!string.Equals(Path.GetFullPath(path),Path.GetFullPath(expected),StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Resource location changed. Sync all resources: "+item.Name);
                    targets.Add(new(item,f,path,root,accessory));
                }
                items.Add(item);
            }
            foreach(var group in accessories.Where(g=>g.Textures.Any(t=>codes.Contains(t.Bundle))))
            {
                var item=StandardModItem.Accessory(group);
                if(!item.Files.All(f=>codes.Contains(f.Bundle)))
                    throw new InvalidDataException("Incomplete accessory sizes: "+group.Label);
                Add(item,accessoryBackupRoot,true,b=>group.Textures.Single(t=>t.Bundle.Equals(b,StringComparison.OrdinalIgnoreCase)).Path);
            }
            foreach(var wallpaper in wallpapers.Where(t=>codes.Contains(t.Bundle)))
            {
                var item=StandardModItem.Wallpaper(wallpaper);
                Add(item,wallpaperBackupRoot,true,_=>wallpaper.Path);
            }
            foreach(var code in remaining.ToArray())
            {
                var card=findCard(code)??throw new InvalidDataException("Unidentified bundle "+code+". Sync all resources first. Overframes, cut-ins and arbitrary bundles are not standard imports.");
                Add(StandardModItem.Card(card),cardBackupRoot,false,_=>null);
            }
            StandardModZip.ValidateSelection(items);
            if(declared is not null)
            {
                var expected=declared.SelectMany(i=>i.Files.Select(f=>(Item:i,File:f))).ToDictionary(x=>x.File.Bundle,StringComparer.OrdinalIgnoreCase);
                foreach(var t in targets)
                {
                    var d=expected[t.File.Bundle];
                    if(d.Item.Category!=t.Item.Category||!string.Equals(d.Item.Id,t.Item.Id,StringComparison.OrdinalIgnoreCase)||
                        (d.File.TextureName is not null&&!string.Equals(d.File.TextureName,t.File.TextureName,StringComparison.Ordinal))||
                        (d.File.Width!=0&&d.File.Width!=t.File.Width)||(d.File.Height!=0&&d.File.Height!=t.File.Height))
                        throw new InvalidDataException("Manifest does not match local resource identity: "+t.Item.Name);
                }
            }
            using var reader=new CardArtBundleService();
            foreach(var t in targets)
            {
                progress?.Report("Validating "+t.Item.Name+" / "+t.File.Bundle);
                string code=t.File.Bundle.ToLowerInvariant(),source=Path.Combine(stage,code);
                string before=Path.Combine(stage,code+".before"),candidate=Path.Combine(stage,code+".candidate");
                File.Copy(t.Path,before);string beforeHash=Hash(before);
                if(Hash(t.Path)!=beforeHash)throw new IOException("Live resource changed: "+t.Item.Name);
                string? name=t.Item.Category=="Card"?null:t.File.TextureName;
                var old=reader.ReadTextureInfo(before,name);
                var incoming=reader.ReadTextureInfo(source,name);
                if(old.Name!=incoming.Name||old.Width!=incoming.Width||old.Height!=incoming.Height||
                    old.Width<=0||old.Height<=0||old.Width>8192||old.Height>8192||(long)old.Width*old.Height>32_000_000||
                    (t.File.TextureName is not null&&old.Name!=t.File.TextureName)||
                    (t.File.Width!=0&&(old.Width!=t.File.Width||old.Height!=t.File.Height)))
                    throw new InvalidDataException("Incoming texture does not match live native identity: "+t.Item.Name);
                if(t.Item.Category=="Card"&&(CardArtModService.IsLiveOverFrameTexture(false,old.Width,old.Height)||
                    !CardArtTextureSizes.IsSupportedCardArtSize(old.Width,old.Height)))
                    throw new InvalidDataException("Not a standard card illustration.");
                if(t.Item.Category=="Wallpaper")
                {
                    var parts=t.Item.Id.Split('/');
                    void ValidateWallpaper(string path)
                    {
                        var rows=CardCatalogExtractor.InspectWallpaperBundle(path);
                        if(rows.Length!=1||!rows[0].Editable||rows[0].Id!=parts[0]||rows[0].Region!=parts[1]||
                            rows[0].Name!=old.Name||rows[0].Width!=old.Width||rows[0].Height!=old.Height)
                            throw new InvalidDataException("Wallpaper is no longer isolated or matching.");
                    }
                    ValidateWallpaper(before);ValidateWallpaper(source);
                }
                // Exact bundle matches need no rewrite. Otherwise decode only the
                // requested texture and insert it into a clone of the current game bundle.
                if(Hash(source)==beforeHash){File.Copy(before,candidate);}
                else
                {
                    string png=Path.Combine(stage,code+".png"),verified=Path.Combine(stage,code+".verified.png");
                    try
                    {
                        reader.ExtractTexturePng(source,png,name,nativeSize:true);
                        File.Copy(before,candidate);
                        reader.ReplaceTexture(candidate,png,new TextureReplaceOptions{Width=old.Width,Height=old.Height},name);
                        reader.ExtractTexturePng(candidate,verified,name,nativeSize:true);
                        CardCaseImportService.VerifyPixels(png,verified);
                    }
                    finally{if(File.Exists(png))File.Delete(png);if(File.Exists(verified))File.Delete(verified);}
                }
                plan._work.Add(new(t,before,candidate,beforeHash,Hash(candidate),old));
            }
            plan.Items=items.ToArray();return plan;
        }
        catch{plan.Dispose();throw;}
    }

    private static string BackupPath(string player,Work w)
    {
        var t=w.Target;
        return t.Accessory?Path.Combine(t.Root,AccessoryEditService.InstallationKey(player),t.File.Bundle+".bundle"):
            new BackupService(t.Root).GetBundleBackupPath(t.File.Bundle);
    }
    private void EnsureBackup(Work w)
    {
        string path=BackupPath(_player,w);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if(w.Target.Accessory)
        {
            string meta=path+".json";
            if(!File.Exists(path)&&!File.Exists(meta))
            {
                File.Copy(w.Before,path,false);
                File.WriteAllText(meta,JsonSerializer.Serialize(new Original(w.Info.Name,w.Info.Width,w.Info.Height,w.BeforeHash)));
            }
            if(!File.Exists(path)||!File.Exists(meta))throw new InvalidDataException("Incomplete original backup: "+w.Target.Item.Name);
            var saved=JsonSerializer.Deserialize<Original>(File.ReadAllText(meta));
            if(saved is null||saved.Name!=w.Info.Name||saved.Width!=w.Info.Width||saved.Height!=w.Info.Height||saved.Sha256!=Hash(path))
                throw new InvalidDataException("Original backup verification failed: "+w.Target.Item.Name);
        }
        else if(!File.Exists(path))File.Copy(w.Before,path,false);
    }
    private static void Install(string source,string destination)
    {
        string temp=destination+".vcvh-"+Guid.NewGuid().ToString("N")+".tmp";
        try{File.Copy(source,temp,false);File.Move(temp,destination,true);}
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
    public string[] Apply(IProgress<string>? progress=null)
    {
        if(_applied)throw new InvalidOperationException("Import plan was already used.");
        _applied=true;
        var changed=_work.Where(w=>w.BeforeHash!=w.CandidateHash).ToArray();
        foreach(var w in _work)
            if(!string.Equals(BundlePathResolver.ResolveExistingBundlePath(_player,w.Target.File.Bundle),w.Target.Path,StringComparison.OrdinalIgnoreCase)||
                Hash(w.Target.Path)!=w.BeforeHash)throw new IOException("Game resource changed since preview; import again.");
        foreach(var w in changed)EnsureBackup(w);
        var written=new List<Work>();
        try
        {
            foreach(var w in changed)
            {
                progress?.Report("Installing "+w.Target.Item.Name);
                if(Hash(w.Target.Path)!=w.BeforeHash)throw new IOException("Live resource changed during import.");
                Install(w.Candidate,w.Target.Path);written.Add(w);
                if(Hash(w.Target.Path)!=w.CandidateHash)throw new IOException("Installed bundle verification failed.");
            }
        }
        catch(Exception ex)
        {
            foreach(var w in written.AsEnumerable().Reverse())
            {
                try
                {
                    if(Hash(w.Target.Path)!=w.CandidateHash)throw new IOException("External edit after import.");
                    Install(w.Before,w.Target.Path);
                    if(Hash(w.Target.Path)!=w.BeforeHash)throw new IOException("Rollback verification failed.");
                }
                catch{_preserveRecovery=true;}
            }
            if(_preserveRecovery)throw new IOException("Rollback incomplete; preserve recovery files at "+_stage,ex);
            throw;
        }
        // Game-file transaction committed. Separate registries cannot be committed
        // atomically together; report tracking failures explicitly rather than claim rollback.
        var warnings=new List<string>();
        foreach(var group in changed.GroupBy(w=>(w.Target.Root,w.Target.Accessory)))
        {
            try
            {
                new InstalledModIntegrity(_player,group.Key.Root,group.Key.Accessory).RecordBatch(group.Select(w=>
                {
                    var t=w.Target;var i=t.Item;
                    string category=i.Category=="Card"?"Card art":CardCaseVariants.IsCardCase(i.Category)?"Card case":i.Category;
                    string id=i.Category=="Card"?t.File.Bundle:i.Category=="Wallpaper"?string.Join("/",i.Id.Split('/').Take(2)):i.Id;
                    return new InstalledModIntegrity.Applied(category,id,i.Name,t.File.Bundle,w.CandidateHash,w.BeforeHash,Hash(BackupPath(_player,w)),"");
                }));
            }
            catch(Exception ex){warnings.Add("Installed, but tracking failed for "+group.Key.Root+": "+ex.Message);}
        }
        return warnings.ToArray();
    }
    public void Dispose()
    {
        if(!_preserveRecovery)try{Directory.Delete(_stage,true);}catch(IOException){}catch(UnauthorizedAccessException){}
    }
}
