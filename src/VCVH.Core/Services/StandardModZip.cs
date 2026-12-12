using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using VCVH.Core.Assets;
using VCVH.Core.Data;
using VCVH.Core.Game;
using VCVH.Core.Imaging;
using VCVH.Core.Models;

namespace VCVH.Core.Services;

public sealed record StandardModFile(string Bundle,string? TextureName,int Width,int Height);
public sealed record StandardModItem(string Category,string Id,string Name,IReadOnlyList<StandardModFile> Files)
{
    public string Codes=>string.Join(", ",Files.Select(f=>f.Bundle));
    public static StandardModItem Overframe(int id,string name,string bundle)=>
        new("Overframe",id.ToString(System.Globalization.CultureInfo.InvariantCulture),name,
            new[]{new StandardModFile(bundle,null,704,1024)});
    public static StandardModItem Card(CardRecord card)
    {
        if(card.IsOverframe)throw new InvalidDataException("Use the separate over-frame exporter.");
        return new("Card",card.Id.ToString(System.Globalization.CultureInfo.InvariantCulture),card.Name,
            new[]{new StandardModFile(card.Bundle,card.ArtId?.ToString(System.Globalization.CultureInfo.InvariantCulture),0,0)});
    }
    public static StandardModItem Wallpaper(WallpaperTexture texture,string? label=null)
    {
        WallpaperPack.ValidateEditable(texture);
        return new("Wallpaper",$"{texture.Id}/{texture.Region}/{texture.Bundle.ToLowerInvariant()}",
            $"{(string.IsNullOrWhiteSpace(label)?"Wallpaper "+texture.Id:label)} · {texture.Region} · {texture.Name}",
            new[]{new StandardModFile(texture.Bundle.ToLowerInvariant(),texture.Name,texture.Width,texture.Height)});
    }
    public static StandardModItem Accessory(AccessoryGroup group)
    {
        var textures=AccessoryEditService.ValidateGroup(group);
        return new(group.Category,group.Id,group.Label,textures.Select(t=>new StandardModFile(t.Bundle,t.Name,t.Width,t.Height)).ToArray());
    }
}

public enum StandardZipMode { WithoutManifest, WithManifest, Both }

public static class StandardModZip
{
    public static string[] OutputPaths(string output,StandardZipMode mode)
    {
        if(!Enum.IsDefined(mode))throw new ArgumentOutOfRangeException(nameof(mode));
        string path=Path.GetFullPath(output);
        if(!path.EndsWith(".zip",StringComparison.OrdinalIgnoreCase))path+=".zip";
        return mode==StandardZipMode.Both
            ? new[]{path,Path.Combine(Path.GetDirectoryName(path)!,Path.GetFileNameWithoutExtension(path)+"-with-manifest.zip")}
            : new[]{path};
    }

    public const string VFrameEntry="Overframes.vframe";

    public static void ValidateMixedSelection(IReadOnlyList<StandardModItem> items)
    {
        if(items.Count==0)throw new InvalidDataException("Select at least one resource.");
        var standard=items.Where(x=>x.Category!="Overframe").ToArray();
        if(standard.Length>0)ValidateSelection(standard);
        var codes=standard.SelectMany(x=>x.Files).Select(x=>x.Bundle).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var ids=standard.Where(x=>x.Category=="Card").Select(x=>x.Id).ToHashSet(StringComparer.Ordinal);
        foreach(var item in items.Where(x=>x.Category=="Overframe"))
        {
            if(!int.TryParse(item.Id,out int id)||id<=0||!ids.Add(item.Id)||
                string.IsNullOrWhiteSpace(item.Name)||item.Files.Count!=1||
                !Regex.IsMatch(item.Files[0].Bundle,@"\A[0-9a-fA-F]{8}\z")||!codes.Add(item.Files[0].Bundle))
                throw new InvalidDataException("Invalid or duplicate Overframe: "+item.Name);
        }
    }

    public static string BuildReadme(string description,IReadOnlyList<StandardModItem> items,string notes="")
    {
        static string Line(string s)=>s.Replace("\r"," ").Replace("\n"," ");
        var b=new StringBuilder();
        b.AppendLine(string.IsNullOrWhiteSpace(description)?"VCVH mods":description.Trim()).AppendLine();
        if(!string.IsNullOrWhiteSpace(notes))b.AppendLine(notes.Trim()).AppendLine();
        b.AppendLine("Included resources").AppendLine("==================");
        foreach(var group in items.GroupBy(x=>x.Category).OrderBy(g=>g.Key,StringComparer.Ordinal))
        {
            b.AppendLine().AppendLine($"{group.Key} ({group.Count()})");
            foreach(var item in group.OrderBy(x=>x.Name,StringComparer.OrdinalIgnoreCase))
            {
                b.AppendLine($"- {Line(item.Name)} | ID: {Line(item.Id)}");
                foreach(var f in item.Files)
                    b.AppendLine($"  Bundle: {f.Bundle}"+(f.Width>0?$" ({f.Width} x {f.Height})":""));
            }
        }
        b.AppendLine().AppendLine($"Total resources: {items.Count}").AppendLine($"Total bundles: {items.SelectMany(i=>i.Files).Select(f=>f.Bundle).Distinct(StringComparer.OrdinalIgnoreCase).Count()}");
        b.AppendLine().AppendLine("Installation")
            .AppendLine("Close the game. Back up the existing files before installing.");
        if(items.Any(x=>x.Category!="Overframe"))
            b.AppendLine("Merge the included 0000 folder into the parent of your active 0000 folder. Do not create a nested 0000/0000 folder.");
        if(items.Any(x=>x.Category=="Overframe"))
            b.AppendLine("Extract Overframes.vframe and import it using VCVH Studio Art's Overframe import. The final canvases are lossless; no editable layers or private backups are included.");
        else
            b.AppendLine("This pack contains standard resource bundles only; no over-frame gate or editable layers.");
        b.AppendLine().AppendLine("VCVH mods");
        return b.ToString();
    }

    public static void ValidateSelection(IReadOnlyList<StandardModItem> items)
    {
        if(items.Count==0)throw new InvalidDataException("Select at least one resource.");
        var bundles=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var item in items)
        {
            if(string.IsNullOrWhiteSpace(item.Name)||string.IsNullOrWhiteSpace(item.Id)||item.Files.Count==0)
                throw new InvalidDataException("Resource metadata missing.");
            if(item.Category=="Card" && item.Files.Count!=1)throw new InvalidDataException("Invalid card bundle count.");
            if(item.Category=="Profile icon" && (item.Files.Count!=3||
                !item.Files.Select(f=>f.Width).Order().SequenceEqual(new[]{128,256,512})||
                item.Files.Any(f=>f.Width!=f.Height)))throw new InvalidDataException("All three profile icon sizes are required.");
            if(item.Category.StartsWith("Sleeve ",StringComparison.Ordinal)&&item.Files.Count!=1)
                throw new InvalidDataException("Invalid sleeve bundle count.");
            if(CardCaseVariants.IsCardCase(item.Category)&&!CardCaseVariants.Complete(item.Category,item.Id,
                item.Files.Select(f=>(f.TextureName??"",f.Width,f.Height))))
                throw new InvalidDataException("Incomplete card case orientation.");
            if(item.Category=="Wallpaper")
            {
                var parts=item.Id.Split('/');
                if(parts.Length!=3||item.Files.Count!=1||
                    !Regex.IsMatch(parts[0],@"\A[0-9]{4,8}\z")||
                    parts[1] is not ("TCG" or "OCG" or "COMMON")||
                    !string.Equals(parts[2],item.Files[0].Bundle,StringComparison.OrdinalIgnoreCase)||
                    string.IsNullOrWhiteSpace(item.Files[0].TextureName)||
                    item.Files[0].Width is <=0 or >8192||item.Files[0].Height is <=0 or >8192)
                    throw new InvalidDataException("Invalid wallpaper layer metadata.");
            }
            if(item.Category!="Card"&&item.Category!="Profile icon"&&item.Category!="Wallpaper"&&!item.Category.StartsWith("Sleeve ",StringComparison.Ordinal)&&!CardCaseVariants.IsCardCase(item.Category))
                throw new InvalidDataException("Unsupported resource category.");
            foreach(var f in item.Files)
                if(!Regex.IsMatch(f.Bundle,@"^[0-9a-fA-F]{8}$")||!bundles.Add(f.Bundle))
                    throw new InvalidDataException("Invalid or duplicate bundle code: "+f.Bundle);
        }
    }

    // Export copies the currently installed bundles, never the backups or source PNGs.
    public static IReadOnlyList<string> Export(string playerPath,IReadOnlyList<StandardModItem> items,
        string output,string description,string notes="",IProgress<string>? progress=null,
        StandardZipMode mode=StandardZipMode.WithoutManifest,string? vframePath=null)
    {
        if(items.Any(x=>x.Category=="Overframe"))
            throw new InvalidDataException("Pass Overframes as a verified VFrame package, not native bundles.");
        using var vframe=vframePath is null?null:new FileStream(vframePath,FileMode.Open,FileAccess.Read,FileShare.Read);
        var overframes=vframePath is null?Array.Empty<StandardModItem>():
            VFramePackage.Read(vframePath).Cards.Select(c=>StandardModItem.Overframe(c.CardId,c.Name,c.Bundle!)).ToArray();
        var allItems=items.Concat(overframes).ToArray();
        ValidateMixedSelection(allItems);
        var outputs=OutputPaths(output,mode);
        string parent=Path.GetDirectoryName(outputs[0])!;
        Directory.CreateDirectory(parent);
        // Never overwrite an unconfirmed second destination.
        if(outputs.Length==2&&File.Exists(outputs[1]))
            throw new IOException("The with-manifest ZIP already exists. Choose a different base filename.");
        string temp=Path.Combine(parent,".vcvh-"+Guid.NewGuid().ToString("N")+".zip");
        string? secondTemp=null;
        using var reader=items.Count>0?new CardArtBundleService():null;
        var hashes=new Dictionary<string,string>();
        try
        {
            using(var zip=ZipFile.Open(temp,ZipArchiveMode.Create))
            {
                foreach(var item in items)
                foreach(var f in item.Files)
                {
                    progress?.Report("Packing "+item.Name+" / "+f.Bundle);
                    string path=BundlePathResolver.ResolveExistingBundlePath(playerPath,f.Bundle);
                    var stamp=new FileInfo(path);long length=stamp.Length,modified=stamp.LastWriteTimeUtc.Ticks;
                    if(item.Category=="Wallpaper")
                    {
                        var parts=item.Id.Split('/');
                        var live=CardCatalogExtractor.InspectWallpaperBundle(path);
                        if(live.Length!=1||!live[0].Editable||live[0].Id!=parts[0]||live[0].Region!=parts[1]||
                            !string.Equals(live[0].Bundle,f.Bundle,StringComparison.OrdinalIgnoreCase)||
                            live[0].Name!=f.TextureName||live[0].Width!=f.Width||live[0].Height!=f.Height)
                            throw new InvalidDataException("Wallpaper resource changed or is no longer isolated: "+item.Name);
                    }
                    var info=reader!.ReadTextureInfo(path,item.Category=="Card"?null:f.TextureName);
                    if(item.Category=="Card")
                    {
                        if(CardArtModService.IsLiveOverFrameTexture(false,info.Width,info.Height)||
                            !CardArtTextureSizes.IsSupportedCardArtSize(info.Width,info.Height)||
                            (f.TextureName is not null&&f.TextureName!=info.Name))
                            throw new InvalidDataException("Not a verified standard illustration: "+item.Name);
                    }
                    else if(info.Name!=f.TextureName||info.Width!=f.Width||info.Height!=f.Height)
                        throw new InvalidDataException("Resource changed; refresh discovery: "+item.Name);
                    string code=f.Bundle.ToLowerInvariant();
                    var entry=zip.CreateEntry($"0000/{code[..2]}/{code}",CompressionLevel.Optimal);
                    using(var source=File.OpenRead(path))
                    using(var dest=entry.Open())
                    using(var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
                    {
                        byte[] buffer=new byte[81920];int n;
                        while((n=source.Read(buffer,0,buffer.Length))>0){dest.Write(buffer,0,n);hash.AppendData(buffer,0,n);}
                        hashes.Add(code,Convert.ToHexString(hash.GetHashAndReset()));
                    }
                    stamp.Refresh();
                    if(stamp.Length!=length||stamp.LastWriteTimeUtc.Ticks!=modified)
                        throw new IOException("Resource changed during export: "+item.Name);
                }
                string? vframeHash=null;
                if(vframe is not null)
                {
                    progress?.Report("Packing "+VFrameEntry+" without recompression…");
                    using var dest=zip.CreateEntry(VFrameEntry,CompressionLevel.NoCompression).Open();
                    using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    byte[] buffer=new byte[81920];int n;
                    while((n=vframe.Read(buffer,0,buffer.Length))>0){dest.Write(buffer,0,n);hash.AppendData(buffer,0,n);}
                    vframeHash=Convert.ToHexString(hash.GetHashAndReset());
                }
                WriteText(zip,"README.txt",BuildReadme(description,allItems,notes));
                if(mode!=StandardZipMode.WithoutManifest)
                {
                    var options=new JsonSerializerOptions{WriteIndented=true};
                    var manifest=vframeHash is null
                        ?JsonSerializer.Serialize(new{formatVersion=1,description,notes,resources=items,sha256=hashes},options)
                        :JsonSerializer.Serialize(new{formatVersion=1,description,notes,resources=items,sha256=hashes,
                            overframes=new{file=VFrameEntry,sha256=vframeHash,cards=overframes}},options);
                    WriteText(zip,"manifest.json",manifest);
                }
            }
            if(mode==StandardZipMode.Both)
            {
                progress?.Report("Creating matching public and manifest ZIPs…");
                secondTemp=Path.Combine(parent,".vcvh-"+Guid.NewGuid().ToString("N")+".zip");
                File.Copy(temp,secondTemp,false);
                // Use the same captured bundles and README; remove only the manifest from the public variant.
                using(var clean=ZipFile.Open(temp,ZipArchiveMode.Update))
                    (clean.GetEntry("manifest.json")??throw new InvalidDataException("Manifest missing.")).Delete();
                File.Move(secondTemp,outputs[1],false);
                try{File.Move(temp,outputs[0],true);}
                catch
                {
                    try{File.Delete(outputs[1]);}
                    catch(Exception ex){throw new IOException("Public ZIP could not be published; the manifest ZIP remains at "+outputs[1],ex);}
                    throw;
                }
            }
            else File.Move(temp,outputs[0],true);
            return outputs;
        }
        finally
        {
            if(File.Exists(temp))File.Delete(temp);
            if(secondTemp is not null&&File.Exists(secondTemp))File.Delete(secondTemp);
        }
    }
    private static void WriteText(ZipArchive zip,string name,string content)
    {
        using var writer=new StreamWriter(zip.CreateEntry(name,CompressionLevel.Optimal).Open(),new UTF8Encoding(false));
        writer.Write(content);
    }
}
