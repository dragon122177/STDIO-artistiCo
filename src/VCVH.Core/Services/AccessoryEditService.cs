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

    public static void Execute(string playerPath,AccessoryGroup group,string? imagePath,string backupRoot)
    {
        var targets=ValidateGroup(group);
        bool restore=imagePath is null;
        if(!restore&&!File.Exists(imagePath))throw new FileNotFoundException("Select an image.",imagePath);
        string root=Path.Combine(backupRoot,InstallationKey(playerPath));
        Directory.CreateDirectory(root);
        string recovery=Path.Combine(root,"transaction-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(recovery);
        var work=new List<Work>();var written=new List<Work>();
        bool keepRecovery=false;
        using var reader=new CardArtBundleService();
        try
        {
            // Stage each replacement before touching any installed bundle.
            foreach(var t in targets)
            {
                var path=BundlePathResolver.ResolveExistingBundlePath(playerPath,t.Bundle);
                if(!string.Equals(Path.GetFullPath(path),Path.GetFullPath(t.Path),StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Asset location changed; refresh discovery.");
                var info=reader.ReadTextureInfo(path,t.Name);
                if(info.Name!=t.Name||info.Width!=t.Width||info.Height!=t.Height)
                    throw new InvalidDataException("Texture identity changed; refresh discovery.");
                var before=Path.Combine(recovery,t.Bundle+".before");
                var candidate=Path.Combine(recovery,t.Bundle+".candidate");
                File.Copy(path,before);string hash=Hash(before);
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
                File.Copy(restore?original:before,candidate);
                if(!restore)
                    reader.ReplaceTexture(candidate,imagePath!,new TextureReplaceOptions{Width=t.Width,Height=t.Height},t.Name);
                var verify=reader.ReadTextureInfo(candidate,t.Name);
                if(verify.Width!=t.Width||verify.Height!=t.Height||verify.Name!=t.Name)
                    throw new InvalidDataException("Candidate texture failed verification.");
                work.Add(new(t,path,before,candidate,hash));
            }
            foreach(var w in work)
                if(Hash(w.Path)!=w.Hash)throw new IOException("Installed files changed during preparation; no edits applied.");
            foreach(var w in work)
            {
                // A same-directory temporary file allows replace by rename instead of truncating the live file.
                if(Hash(w.Path)!=w.Hash)throw new IOException("Installed file changed during transaction.");
                written.Add(w);
                Install(w.Candidate,w.Path);
                if(Hash(w.Path)!=Hash(w.Candidate))throw new IOException("Written bundle did not match candidate.");
            }
        }
        catch(Exception ex)
        {
            foreach(var w in written.AsEnumerable().Reverse())
                try{Install(w.Before,w.Path);}catch{keepRecovery=true;}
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
