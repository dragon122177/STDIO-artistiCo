using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using VCVH.Core.Assets;
using VCVH.Core.Data;
using VCVH.Core.Game;

namespace VCVH.Core.Services;

public sealed class AccessoryEditService
{
    private sealed record Original(string Name,int Width,int Height,string Sha256);
    private sealed record Work(AccessoryTexture Texture,string Path,string Before,string Candidate,string Hash);
    public static AccessoryTexture[] ValidateGroup(AccessoryGroup group)
    {
        var targets=group.Textures.ToArray();
        if(targets.Length==0 || targets.Any(t=>t.Category!=group.Category||t.Id!=group.Id||
            !Regex.IsMatch(t.Bundle,@"^[0-9a-fA-F]{8}$")||string.IsNullOrWhiteSpace(t.Name)||
            t.Width<=0||t.Height<=0||t.Width>8192||t.Height>8192))
            throw new InvalidDataException("Invalid accessory identity.");
        if(targets.Select(t=>t.Bundle).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=targets.Length)
            throw new InvalidDataException("Ambiguous shared bundle; editing is disabled.");
        if(group.Category=="Profile icon")
        {
            if(targets.Length!=3||!targets.Select(t=>t.Width).Order().SequenceEqual(new[]{128,256,512})||
                targets.Any(t=>t.Width!=t.Height))
                throw new InvalidDataException("All three unique icon resolutions are required.");
        }
        else if(group.Category==CoinVariants.Category)
        {
            if(!CoinVariants.Complete(group.Id,targets))
                throw new InvalidDataException("All three uniquely identified coin resolutions (64, 128, 512) are required.");
        }
        else if(CardCaseVariants.IsCardCase(group.Category))
        {
            if(!CardCaseVariants.Complete(group.Category,group.Id,targets.Select(t=>(t.Name,t.Width,t.Height))))
                throw new InvalidDataException("All sizes of the selected card case orientation are required.");
        }
        else if(!group.Category.StartsWith("Sleeve ",StringComparison.Ordinal)||targets.Length!=1)
            throw new InvalidDataException("Select one uniquely identified sleeve.");
        return targets;
    }

    private static string Hash(string path)
    {
        using var file=File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(file));
    }
    public static string InstallationKey(string playerPath) =>
        Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(playerPath).ToUpperInvariant())));

    public static void Execute(string playerPath,AccessoryGroup group,string? imagePath,string backupRoot,bool reinterpretCardCase=false)
    {
        var targets=ValidateGroup(group);
        if(reinterpretCardCase&&(imagePath is null||!CardCaseVariants.IsCardCase(group.Category)))
            throw new InvalidOperationException("Reinterpretation is only available for card case replacement.");
        ExecuteTargets(playerPath,targets,imagePath is null?null:targets.ToDictionary(t=>t.Bundle,t=>imagePath,StringComparer.OrdinalIgnoreCase),backupRoot,verifyPixels:reinterpretCardCase,reinterpretCardCase:reinterpretCardCase);
    }

    // Each native slot has its own framing; never scale one prepared case
    // texture across the compact and large variants.
    public static void ExecuteCardCaseOrientation(string playerPath,AccessoryGroup group,
        IReadOnlyDictionary<string,string> images,string backupRoot)
    {
        if(!CardCaseVariants.IsCardCase(group.Category))throw new InvalidOperationException("Select a card case.");
        var targets=ValidateGroup(group);
        if(images.Count!=targets.Length)throw new InvalidDataException("One prepared image per native slot is required.");
        foreach(var target in targets)
        {
            if(!images.TryGetValue(target.Bundle,out var path))throw new InvalidDataException("Missing native slot.");
            var info=VCVH.Core.Imaging.SafeImage.Identify(path);
            if(info.Width!=target.Width||info.Height!=target.Height)
                throw new InvalidDataException("Prepared slot must match native dimensions.");
        }
        ExecuteTargets(playerPath,targets,images,backupRoot,verifyPixels:true);
    }

    public static bool ExtractCardCaseReference(string playerPath,AccessoryTexture target,string backupRoot,string output)
    {
        if(!CardCaseVariants.IsCardCase(target.Category)||CardCaseVariants.Slot(target.Category,target.Name,target.Width,target.Height) is null||
            !Regex.IsMatch(target.Bundle,@"\A[0-9a-fA-F]{8}\z"))throw new InvalidDataException("Invalid card case identity.");
        string root=Path.Combine(backupRoot,InstallationKey(playerPath));
        string original=Path.Combine(root,target.Bundle+".bundle"),meta=original+".json";
        bool backedUp=File.Exists(original)||File.Exists(meta);
        string path;
        if(backedUp)
        {
            if(!File.Exists(original)||!File.Exists(meta))throw new InvalidDataException("Original backup is incomplete.");
            var record=JsonSerializer.Deserialize<Original>(File.ReadAllText(meta));
            if(record is null||record.Name!=target.Name||record.Width!=target.Width||record.Height!=target.Height||record.Sha256!=Hash(original))
                throw new InvalidDataException("Original reference backup failed verification.");
            path=original;
        }
        else
        {
            path=BundlePathResolver.ResolveExistingBundlePath(playerPath,target.Bundle);
            if(!string.Equals(Path.GetFullPath(path),Path.GetFullPath(target.Path),StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Asset location changed. Sync resources.");
        }
        using var reader=new CardArtBundleService();
        var info=reader.ReadTextureInfo(path,target.Name);
        if(info.Name!=target.Name||info.Width!=target.Width||info.Height!=target.Height)
            throw new InvalidDataException("Reference texture identity changed.");
        reader.ExtractTexturePng(path,output,target.Name,nativeSize:true);
        return backedUp;
    }

    // All seven candidates share one staging, verification and rollback boundary.
    public static void ExecuteCardCaseSet(string playerPath,AccessoryGroup selected,IEnumerable<AccessoryGroup> catalog,
        string? folder,string backupRoot,IProgress<string>? progress=null,bool reinterpretCardCase=false)
    {
        var groups=catalog.ToArray();
        var plan=CardCaseExtractionService.Plan(selected,groups);
        var targets=groups.Where(g=>g.Id==plan.Id&&CardCaseVariants.IsCardCase(g.Category))
            .SelectMany(ValidateGroup).ToArray();
        if(folder is null)
        {
            if(reinterpretCardCase)throw new InvalidOperationException("Restore cannot reinterpret pixels.");
            ExecuteTargets(playerPath,targets,null,backupRoot,progress);
            return;
        }
        string stage=Path.Combine(VCVH.Core.Data.PortableStorage.TempDirectory,"vcvh-case-input-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        try
        {
            var input=CardCaseImportService.Validate(plan,folder);
            var images=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach(var file in plan.Files)
            {
                string destination=Path.Combine(stage,file.Bundle+".png");
                using(var source=File.OpenRead(input[file.Bundle]))
                using(var output=File.Create(destination))
                {
                    if(source.Length>16*1024*1024)throw new InvalidDataException("PNG exceeds 16 MiB: "+file.RelativePath);
                    source.CopyTo(output);
                }
                CardCaseImportService.ValidatePng(file,destination);
                images.Add(file.Bundle,destination);
            }
            ExecuteTargets(playerPath,targets,images,backupRoot,progress,verifyPixels:true,reinterpretCardCase:reinterpretCardCase);
        }
        finally{try{Directory.Delete(stage,true);}catch{}}
    }

    // Reuse the same atomic install/rollback and original-only backup mechanism.
    public static void ExecuteWallpaper(string playerPath,WallpaperTexture item,string? imagePath,string backupRoot)
    {
        WallpaperPack.ValidateEditable(item);
        if(imagePath is not null)
        {
            var info=VCVH.Core.Imaging.SafeImage.Identify(imagePath);
            if(info.Width!=item.Width||info.Height!=item.Height)
                throw new InvalidDataException("Prepared PNG must match native dimensions.");
        }
        var target=new AccessoryTexture("Wallpaper",item.Id+"/"+item.Region,item.Name,item.Bundle,item.Path,item.Width,item.Height);
        void Validate(string path)
        {
            // Transaction filenames are not bundle IDs, so compare the actual asset identity.
            var rows=CardCatalogExtractor.InspectWallpaperBundle(path);
            if(rows.Length!=1||!rows[0].Editable||rows[0].Id!=item.Id||rows[0].Region!=item.Region||
                rows[0].Name!=item.Name||rows[0].Width!=item.Width||rows[0].Height!=item.Height)
                throw new InvalidDataException("Wallpaper identity changed or bundle is not isolated.");
        }
        ExecuteTargets(playerPath,new[]{target},imagePath is null?null:new Dictionary<string,string>{{item.Bundle,imagePath}},
            backupRoot,verifyPixels:true,validateBundle:Validate);
    }

    private static void ExecuteTargets(string playerPath,AccessoryTexture[] targets,
        IReadOnlyDictionary<string,string>? images,string backupRoot,IProgress<string>? progress=null,bool verifyPixels=false,bool reinterpretCardCase=false,Action<string>? validateBundle=null)
    {
        bool restore=images is null;
        if(!restore&&targets.Any(t=>!images!.TryGetValue(t.Bundle,out var p)||!File.Exists(p)))
            throw new FileNotFoundException("One or more replacement images are missing.");
        if(targets.Select(t=>t.Bundle).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=targets.Length)
            throw new InvalidDataException("Ambiguous shared bundle.");
        string root=Path.Combine(backupRoot,InstallationKey(playerPath));
        Directory.CreateDirectory(root);
        string recovery=Path.Combine(root,"transaction-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(recovery);
        var work=new List<Work>();var written=new List<Work>();
        var effectiveImages=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        bool keepRecovery=false;
        var integrity=new InstalledModIntegrity(playerPath,backupRoot,accessory:true);
        using var reader=new CardArtBundleService();
        try
        {
            // Stage each replacement before touching any installed bundle.
            foreach(var t in targets)
            {
                progress?.Report("Preparing "+t.Category+" / "+t.Name+" / "+t.Width+"…");
                var path=BundlePathResolver.ResolveExistingBundlePath(playerPath,t.Bundle);
                if(!string.Equals(Path.GetFullPath(path),Path.GetFullPath(t.Path),StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Asset location changed; refresh discovery.");
                var info=reader.ReadTextureInfo(path,t.Name);
                if(info.Name!=t.Name||info.Width!=t.Width||info.Height!=t.Height)
                    throw new InvalidDataException("Texture identity changed; refresh discovery.");
                var before=Path.Combine(recovery,t.Bundle+".before");
                var candidate=Path.Combine(recovery,t.Bundle+".candidate");
                File.Copy(path,before);string hash=Hash(before);
                validateBundle?.Invoke(before);
                var original=Path.Combine(root,t.Bundle+".bundle");
                var meta=original+".json";
                if(!restore&&!File.Exists(original)&&!File.Exists(meta))
                {
                    File.Copy(before,original,false);
                    File.WriteAllText(meta,JsonSerializer.Serialize(new Original(t.Name,t.Width,t.Height,hash)));
                }
                if(!File.Exists(original)||!File.Exists(meta))
                    throw new InvalidDataException("Complete original backup is missing.");
                var record=JsonSerializer.Deserialize<Original>(File.ReadAllText(meta));
                if(record is null||record.Name!=t.Name||record.Width!=t.Width||record.Height!=t.Height||record.Sha256!=Hash(original))
                    throw new InvalidDataException("Original backup failed identity/integrity verification.");
                if(restore)integrity.AssertRestoreAllowed(t.Bundle,original);
                File.Copy(restore?original:before,candidate);
                if(!restore)
                {
                    string image=images![t.Bundle];
                    if(reinterpretCardCase)
                    {
                        if(!CardCaseVariants.IsCardCase(t.Category))throw new InvalidOperationException("Not a card case texture.");
                        string filtered=Path.Combine(recovery,t.Bundle+".reinterpreted.png");
                        CardCaseImportService.PrepareReinterpreted(image,t.Width,t.Height,filtered);
                        image=filtered;
                    }
                    effectiveImages.Add(t.Bundle,image);
                    reader.ReplaceTexture(candidate,image,new TextureReplaceOptions{Width=t.Width,Height=t.Height},t.Name);
                }
                validateBundle?.Invoke(candidate);
                var verify=reader.ReadTextureInfo(candidate,t.Name);
                if(verify.Width!=t.Width||verify.Height!=t.Height||verify.Name!=t.Name)
                    throw new InvalidDataException("Candidate texture failed verification.");
                if(!restore&&verifyPixels)
                {
                    string decoded=Path.Combine(recovery,t.Bundle+".png");
                    reader.ExtractTexturePng(candidate,decoded,t.Name,nativeSize:true);
                    CardCaseImportService.VerifyPixels(effectiveImages[t.Bundle],decoded);
                }
                work.Add(new(t,path,before,candidate,hash));
            }
            foreach(var w in work)
                if(Hash(w.Path)!=w.Hash)throw new IOException("Installed files changed during preparation; no edits applied.");
            foreach(var w in work)
            {
                // A same-directory temporary file allows replace by rename instead of truncating the live file.
                if(Hash(w.Path)!=w.Hash)throw new IOException("Installed file changed during transaction.");
                progress?.Report("Applying "+w.Texture.Category+" / "+w.Texture.Name+"…");
                Install(w.Candidate,w.Path);
                written.Add(w);
                if(Hash(w.Path)!=Hash(w.Candidate))throw new IOException("Written bundle did not match candidate.");
            }
            if(restore) integrity.MarkRestored(work.Select(w=>w.Texture.Bundle));
            else integrity.RecordBatch(work.Select(w=>new InstalledModIntegrity.Applied(
                CardCaseVariants.IsCardCase(w.Texture.Category)?"Card case":w.Texture.Category,
                w.Texture.Id,w.Texture.Id,w.Texture.Bundle,Hash(w.Candidate),w.Hash,
                Hash(Path.Combine(root,w.Texture.Bundle+".bundle")),effectiveImages[w.Texture.Bundle])));
        }
        catch(Exception ex)
        {
            foreach(var w in written.AsEnumerable().Reverse())
                try
                {
                    // Do not overwrite an unrelated external edit made after our write.
                    if(Hash(w.Path)!=Hash(w.Candidate))throw new IOException("Installed resource changed after write.");
                    Install(w.Before,w.Path);
                    if(Hash(w.Path)!=w.Hash)throw new IOException("Rollback verification failed.");
                }
                catch{keepRecovery=true;}
            if(keepRecovery)throw new IOException($"Rollback incomplete. Recovery files: {recovery}",ex);
            throw;
        }
        finally
        {
            if(!keepRecovery)try{Directory.Delete(recovery,true);}catch{}
        }
    }
    private static void Install(string source,string destination)
    {
        string temp=destination+".vcvh-"+Guid.NewGuid().ToString("N")+".tmp";
        try{File.Copy(source,temp);File.Move(temp,destination,true);}
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
}
