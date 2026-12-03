using System.Text;
using System.Text.Json;
using VCVH.Core.Assets;
using VCVH.Core.Data;
using VCVH.Core.Game;
using VCVH.Core.Imaging;

namespace VCVH.Core.Services;

public sealed record CardCaseExtractionFile(string Orientation,string Slot,string RelativePath,string Bundle,string TextureName,int Width,int Height);
public sealed record CardCaseExtractionPlan(string Name,string Id,IReadOnlyList<CardCaseExtractionFile> Files);

public static class CardCaseExtractionService
{
    private static readonly (string Category,string Folder)[] Orientations=
    {
        (CardCaseVariants.Normal,"Normal"),
        (CardCaseVariants.Reverse,"Reverse"),
        (CardCaseVariants.Open,"Open")
    };

    public static CardCaseExtractionPlan Plan(AccessoryGroup selected,IEnumerable<AccessoryGroup> catalog)
    {
        if(!CardCaseVariants.IsCardCase(selected.Category))throw new InvalidDataException("Select a card case first.");
        var related=catalog.Where(g=>g.Id==selected.Id&&CardCaseVariants.IsCardCase(g.Category)).ToArray();
        var files=new List<CardCaseExtractionFile>();
        var bundles=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var (category,folder) in Orientations)
        {
            var candidates=related.Where(g=>g.Category==category).ToArray();
            if(candidates.Length!=1)throw new InvalidDataException($"Missing or ambiguous {folder} orientation. Refresh discovery.");
            var group=candidates[0];
            var expected=category==CardCaseVariants.Normal?new[]{"Small","Medium","Large"}:new[]{"Medium","Large"};
            foreach(var slot in expected)
            {
                var matches=group.Textures.Where(t=>CardCaseVariants.Slot(category,t.Name,t.Width,t.Height)==slot).ToArray();
                if(matches.Length!=1)throw new InvalidDataException($"Missing or ambiguous {folder}/{slot} texture. Refresh discovery.");
            }
            var targets=AccessoryEditService.ValidateGroup(group);
            foreach(var slot in expected)
            {
                var t=targets.Single(t=>CardCaseVariants.Slot(category,t.Name,t.Width,t.Height)==slot);
                if(!bundles.Add(t.Bundle))throw new InvalidDataException("Ambiguous shared card case bundle: "+t.Bundle);
                var file=$"{folder}/{folder.ToLowerInvariant()}_{slot.ToLowerInvariant()}_{t.Width}.png";
                files.Add(new(folder,slot,file,t.Bundle,t.Name,t.Width,t.Height));
            }
        }
        return new(selected.Label,selected.Id,files);
    }

    public static string FolderName(CardCaseExtractionPlan plan)
    {
        var slug=ImagePreparation.Slugify(plan.Name);
        if(slug.Length>72)slug=slug[..72].TrimEnd('-','_');
        if(string.IsNullOrWhiteSpace(slug))slug="custom";
        // Only the numeric item ID produced by discovery may become part of a path.
        if(!System.Text.RegularExpressions.Regex.IsMatch(plan.Id,@"^108[0-9]{4}$"))
            throw new InvalidDataException("Invalid card case item ID.");
        return $"CardCase_{slug}_{plan.Id}";
    }

    public static string BuildReadme(CardCaseExtractionPlan plan)
    {
        var b=new StringBuilder();
        b.AppendLine(plan.Name).AppendLine("ID: "+plan.Id).AppendLine().AppendLine("Included textures");
        foreach(var f in plan.Files)
            b.AppendLine($"- {f.RelativePath} | {f.Width} x {f.Height} | Bundle: {f.Bundle} | Texture: {f.TextureName}");
        b.AppendLine().AppendLine("Edit the PNG files in their native dimensions and keep transparency and the original silhouette.")
            .AppendLine("Small and Medium are different textures, even when both are 256 x 256.")
            .AppendLine("The extracted files reflect the currently installed textures, not necessarily the original game artwork.")
            .AppendLine("Use Replace full set in Studio Art to import all seven PNGs, or Replace for a single orientation.")
            .AppendLine("Keep cardcase_info.json and the PNG filenames unchanged.")
            .AppendLine().AppendLine("VCVH mods");
        return b.ToString();
    }

    public static string Extract(string playerPath,AccessoryGroup selected,IEnumerable<AccessoryGroup> catalog,
        string destinationParent,IProgress<string>? progress=null)
    {
        var plan=Plan(selected,catalog);
        string parent=Path.GetFullPath(destinationParent);
        string final=Path.Combine(parent,FolderName(plan));
        // Never replace a folder that may contain the user's edited PNGs.
        for(int i=2;Directory.Exists(final)||File.Exists(final);i++)
            final=Path.Combine(parent,FolderName(plan)+"_"+i);
        Directory.CreateDirectory(parent);
        string stage=Path.Combine(parent,".vcvh-case-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        try
        {
            using var reader=new CardArtBundleService();
            var sources=new List<(string Path,long Length,long Modified)>();
            foreach(var f in plan.Files)
            {
                progress?.Report($"Extracting {f.Orientation} / {f.Slot}…");
                string live=BundlePathResolver.ResolveExistingBundlePath(playerPath,f.Bundle);
                var stamp=new FileInfo(live);
                long length=stamp.Length,modified=stamp.LastWriteTimeUtc.Ticks;
                var info=reader.ReadTextureInfo(live,f.TextureName);
                if(info.Name!=f.TextureName||info.Width!=f.Width||info.Height!=f.Height)
                    throw new InvalidDataException("Texture identity changed: "+f.RelativePath+". Refresh discovery.");
                string png=Path.Combine(stage,f.RelativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(png)!);
                reader.ExtractTexturePng(live,png,f.TextureName,nativeSize:true);
                var extracted=SafeImage.Identify(png);
                if(extracted.Width!=f.Width||extracted.Height!=f.Height)
                    throw new InvalidDataException("Unexpected PNG dimensions: "+f.RelativePath);
                sources.Add((live,length,modified));
            }
            foreach(var source in sources)
            {
                var stamp=new FileInfo(source.Path);
                if(!stamp.Exists||stamp.Length!=source.Length||stamp.LastWriteTimeUtc.Ticks!=source.Modified)
                    throw new IOException("A resource changed during extraction. Retry after the update finishes.");
            }
            File.WriteAllText(Path.Combine(stage,"README.txt"),BuildReadme(plan),new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(stage,"cardcase_info.json"),JsonSerializer.Serialize(
                new{formatVersion=1,name=plan.Name,id=plan.Id,files=plan.Files},
                new JsonSerializerOptions{WriteIndented=true,PropertyNamingPolicy=JsonNamingPolicy.CamelCase}),new UTF8Encoding(false));
            Directory.Move(stage,final);
            return final;
        }
        finally
        {
            if(Directory.Exists(stage))try{Directory.Delete(stage,true);}catch{}
        }
    }
}
