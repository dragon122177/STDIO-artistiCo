using System.IO.Compression;
using System.Text.RegularExpressions;
using SixLabors.ImageSharp.PixelFormats;
using VCVH.Core.Assets;
using VCVH.Core.Data;
using VCVH.Core.Game;
using VCVH.Core.Imaging;

namespace VCVH.Core.Services;

public static class WallpaperPack
{
    private static string Resolve(string player,WallpaperTexture item)
    {
        if(!Regex.IsMatch(item.Bundle,@"\A[0-9a-fA-F]{8}\z"))throw new InvalidDataException("Invalid wallpaper bundle code.");
        string path=BundlePathResolver.ResolveExistingBundlePath(player,item.Bundle);
        if(!string.Equals(Path.GetFullPath(path),Path.GetFullPath(item.Path),StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Active resource moved; refresh wallpaper discovery.");
        return path;
    }
    public static void ValidateEditable(WallpaperTexture item)
    {
        if(!item.Editable||!Regex.IsMatch(item.Bundle,@"\A[0-9a-fA-F]{8}\z")||
            !Regex.IsMatch(item.Id,@"\A[0-9]{4,8}\z")||item.Region is not ("TCG" or "OCG" or "COMMON")||
            string.IsNullOrWhiteSpace(item.Name)||item.Width<=0||item.Height<=0||item.Width>8192||item.Height>8192)
            throw new InvalidDataException("Only isolated, identified wallpaper textures can be changed.");
    }

    public static string ExtractionPath(string root,WallpaperTexture item)
    {
        if(!Regex.IsMatch(item.Bundle,@"\A[0-9a-fA-F]{8}\z")||
            !Regex.IsMatch(item.Id,@"\A[0-9]{4,8}\z")||item.Region is not ("TCG" or "OCG" or "COMMON"))
            throw new InvalidDataException("Invalid wallpaper identity.");
        string name=ImagePreparation.Slugify(item.Name);
        if(string.IsNullOrWhiteSpace(name))name="texture";
        if(name.Length>80)name=name[..80];
        return Path.Combine(root,item.Id,item.Region,item.Bundle+"-"+name+".png");
    }

    public static void ExtractSaved(string player,WallpaperTexture item,string output,bool overwrite=false)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
        string temp=output+"."+Guid.NewGuid().ToString("N")+".png";
        try
        {
            Extract(player,item,temp);
            File.Move(temp,output,overwrite);
        }
        finally{if(File.Exists(temp))File.Delete(temp);}
    }

    public static void Extract(string player,WallpaperTexture item,string output)
    {
        var path=Resolve(player,item);
        var live=CardCatalogExtractor.InspectWallpaperBundle(path).Where(t=>t==item).ToArray();
        if(live.Length!=1)throw new InvalidDataException("Wallpaper metadata changed; refresh.");
        using var reader=new CardArtBundleService();
        reader.ExtractTexturePng(path,output,item.Name,nativeSize:true);
    }

    public static void ExportEdited(string player,WallpaperTexture item,string png,string output)
    {
        if(!item.Editable)throw new InvalidDataException("Complex or shared wallpaper is read-only.");
        if(!string.Equals(Path.GetExtension(output),".zip",StringComparison.OrdinalIgnoreCase)||File.Exists(output))
            throw new IOException("Choose a new ZIP filename.");
        var path=Resolve(player,item);
        var live=CardCatalogExtractor.InspectWallpaperBundle(path);
        if(live.Length!=1||live[0]!=item)throw new InvalidDataException("Wallpaper identity changed; refresh.");
        using(var image=SafeImage.Load<Rgba32>(png))
            if(image.Frames.Count!=1||image.Width!=item.Width||image.Height!=item.Height)
                throw new InvalidDataException("Prepared PNG must have the native dimensions.");
        var hash=InstalledModIntegrity.Hash(path);
        string folder=Path.Combine(VCVH.Core.Data.PortableStorage.TempDirectory,"vcvh-wallpaper-"+Guid.NewGuid().ToString("N"));
        string temporary=Path.GetFullPath(output)+"."+Guid.NewGuid().ToString("N")+".tmp";
        Directory.CreateDirectory(folder);
        try
        {
            string candidate=Path.Combine(folder,item.Bundle);
            File.Copy(path,candidate);
            if(InstalledModIntegrity.Hash(candidate)!=hash)throw new IOException("Source bundle changed.");
            using var reader=new CardArtBundleService();
            reader.ReplaceTexture(candidate,png,new TextureReplaceOptions{Width=item.Width,Height=item.Height},item.Name);
            var verified=CardCatalogExtractor.InspectWallpaperBundle(candidate);
            if(verified.Length!=1||!verified[0].Editable||verified[0].Id!=item.Id||
               verified[0].Region!=item.Region||verified[0].Name!=item.Name||
               verified[0].Width!=item.Width||verified[0].Height!=item.Height)
                throw new IOException("Edited wallpaper failed identity verification.");
            string decoded=Path.Combine(folder,"verified.png");
            reader.ExtractTexturePng(candidate,decoded,item.Name,nativeSize:true);
            CardCaseImportService.VerifyPixels(png,decoded);
            if(InstalledModIntegrity.Hash(path)!=hash)throw new IOException("Game resource changed during export.");
            using(var archive=ZipFile.Open(temporary,ZipArchiveMode.Create))
            {
                archive.CreateEntryFromFile(candidate,$"0000/{item.Bundle[..2]}/{item.Bundle}",CompressionLevel.Optimal);
                using var text=new StreamWriter(archive.CreateEntry("README.txt").Open());
                text.WriteLine($"VCVH mods — Wallpaper {item.Id} ({item.Region}) / {item.Name}");
                text.WriteLine("One selected texture bundle only. Close Master Duel, back up the current bundle and merge 0000 into the active player folder. No shared background or effects are included. Validate placement and animation in game.");
            }
            File.Move(temporary,output,false);
        }
        finally
        {
            if(File.Exists(temporary))File.Delete(temporary);
            Directory.Delete(folder,true);
        }
    }
}
