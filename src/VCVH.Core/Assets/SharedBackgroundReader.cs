using System.Text;
using AssetsTools.NET;
using AssetsTools.NET.Extra;
using AssetsTools.NET.Texture;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using VCVH.Core.Game;

namespace VCVH.Core.Assets;

public sealed record BackgroundTextureInfo(string Name,string SerializedFile,long PathId,int Width,int Height);
public sealed record BackgroundInspection(BackgroundTextureInfo Background,byte[] Png,
    IReadOnlyList<BackgroundTextureInfo> NearbyTextures,IReadOnlyDictionary<string,int> ClassCounts,
    IReadOnlyList<string> NamedAnimationCandidates)
{
    public string Report()
    {
        var b=new StringBuilder();
        b.AppendLine("Shared background inspection (read only)")
            .AppendLine($"Target: {Background.Name} | {Background.Width} x {Background.Height}")
            .AppendLine($"Serialized file: {Background.SerializedFile} | PathID: {Background.PathId}")
            .AppendLine().AppendLine("Other named background textures (not verified layers):");
        foreach(var t in NearbyTextures)b.AppendLine($"{t.Name} | {t.Width} x {t.Height} | {t.SerializedFile} | {t.PathId}");
        if(NearbyTextures.Count==0)b.AppendLine("None matched.");
        b.AppendLine().AppendLine("Object counts across serialized files (not background-specific):");
        foreach(var c in ClassCounts)b.AppendLine($"{c.Key}: {c.Value}");
        b.AppendLine().AppendLine("Named animation/video candidates (name match only):");
        foreach(var c in NamedAnimationCandidates)b.AppendLine(c);
        if(NamedAnimationCandidates.Count==0)b.AppendLine("None matched.");
        b.AppendLine().AppendLine("Counts and names do not prove playback or a layer connection. No live wallpaper support is established by this report.")
            .AppendLine("Monster wallpapers are separate resources and are not included.");
        return b.ToString();
    }
}

public static class SharedBackgroundReader
{
    public const string TargetName="ShopBGBase02";
    public static bool IsTarget(string? name)=>string.Equals(name,TargetName,StringComparison.Ordinal);
    public static bool IsBackgroundCandidate(string? name)=>!string.IsNullOrWhiteSpace(name)&&
        (name.Contains("ShopBG",StringComparison.OrdinalIgnoreCase)||
         name.Contains("Background",StringComparison.OrdinalIgnoreCase)||
         name.Contains("Wallpaper",StringComparison.OrdinalIgnoreCase)||
         name.Contains("HomeBG",StringComparison.OrdinalIgnoreCase)||
         name.Contains("MenuBG",StringComparison.OrdinalIgnoreCase));

    // Unity native class IDs. Inspect counts without assuming these objects belong to the menu.
    private static readonly (int Id,string Name,bool ReadName)[] Classes=
    {
        (74,"AnimationClip",true),(95,"Animator",false),(91,"AnimatorController",true),
        (111,"Animation",false),(198,"ParticleSystem",false),(21,"Material",false),
        (328,"VideoPlayer",false),(329,"VideoClip",true),(213,"Sprite",false)
    };

    public static BackgroundInspection Inspect(string playerPath)=>InspectFile(GamePathLocator.ResolveUnity3dPath(playerPath));

    public static BackgroundInspection InspectFile(string path)
    {
        var stamp=new FileInfo(path);
        long length=stamp.Length,modified=stamp.LastWriteTimeUtc.Ticks;
        var am=new AssetsManager();
        try
        {
            am.LoadClassPackage(ClassDataLocator.FindClassDataPath());
            var bundle=am.LoadBundleFile(path,unpackIfPacked:true);
            var matches=new List<(AssetsFileInstance File,AssetFileInfo Info,BackgroundTextureInfo Meta)>();
            var nearby=new List<BackgroundTextureInfo>();
            var counts=Classes.ToDictionary(c=>c.Name,c=>0);
            var animations=new List<string>();
            for(int i=0;i<bundle.file.BlockAndDirInfo.DirectoryInfos.Count;i++)
            {
                if(!bundle.file.IsAssetsFile(i))continue;
                var file=am.LoadAssetsFileFromBundle(bundle,i,false);
                if(file?.file is null)continue;
                string cab=bundle.file.BlockAndDirInfo.DirectoryInfos[i].Name;
                am.LoadClassDatabaseFromPackage(file.file.Metadata.UnityVersion);
                foreach(var info in file.file.GetAssetsOfType(AssetClassID.Texture2D))
                {
                    var f=am.GetBaseField(file,info);
                    string name=f["m_Name"].AsString??"";
                    if(!IsTarget(name)&&!IsBackgroundCandidate(name))continue;
                    var meta=new BackgroundTextureInfo(name,cab,info.PathId,f["m_Width"].AsInt,f["m_Height"].AsInt);
                    if(IsTarget(name))matches.Add((file,info,meta));
                    else nearby.Add(meta);
                }
                foreach(var kind in Classes)
                {
                    var objects=file.file.GetAssetsOfType((AssetClassID)kind.Id);
                    counts[kind.Name]+=objects.Count;
                    if(!kind.ReadName)continue;
                    foreach(var obj in objects)
                    {
                        try
                        {
                            var f=am.GetBaseField(file,obj);
                            var n=f["m_Name"];
                            if(!n.IsDummy&&IsBackgroundCandidate(n.AsString))
                                animations.Add($"{kind.Name}: {n.AsString} | {cab} | {obj.PathId}");
                        }
                        catch(Exception ex) when(ex is not OutOfMemoryException)
                        {
                            // Some class layouts may not be available in the local type package.
                            // A missing name is not evidence of a missing resource.
                        }
                    }
                }
            }
            if(matches.Count!=1)throw new InvalidDataException($"Expected one exact {TargetName} texture; found {matches.Count}. No file was changed.");
            var target=matches[0];
            if(target.Meta.Width<=0||target.Meta.Height<=0||target.Meta.Width>8192||target.Meta.Height>8192||
                (long)target.Meta.Width*target.Meta.Height>32_000_000)
                throw new InvalidDataException("Unexpected background dimensions.");
            am.LoadClassDatabaseFromPackage(target.File.file.Metadata.UnityVersion);
            var texture=TextureFile.ReadTextureFile(am.GetBaseField(target.File,target.Info));
            texture.FillPictureData(target.File);
            var bytes=texture.DecodeTextureRaw(texture.pictureData)??throw new InvalidDataException("Cannot decode background texture.");
            using var bgra=Image.LoadPixelData<Bgra32>(bytes,texture.m_Width,texture.m_Height);
            using var pixels=bgra.CloneAs<Rgba32>();
            pixels.Mutate(ctx=>ctx.Flip(FlipMode.Vertical));
            using var output=new MemoryStream();pixels.Save(output,new PngEncoder());
            stamp.Refresh();
            if(stamp.Length!=length||stamp.LastWriteTimeUtc.Ticks!=modified)
                throw new IOException("Shared resource file changed during inspection. Try again after the update.");
            return new(target.Meta,output.ToArray(),nearby.OrderBy(t=>t.Name,StringComparer.Ordinal).ToArray(),counts,animations);
        }
        finally{am.UnloadAll();}
    }
}
