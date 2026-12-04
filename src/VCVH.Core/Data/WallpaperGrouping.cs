using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using VCVH.Core.Game;

namespace VCVH.Core.Data;

public sealed record WallpaperVariant(string Region,WallpaperTexture[] Layers)
{
    public string Label=>$"{Region} · {Layers.Length} resource(s)";
}
public sealed record WallpaperGroup(string Id,string Name,WallpaperVariant[] Variants)
{
    public string Label=>$"{Name} [{Id}] · {Variants.Sum(v=>v.Layers.Length)} resources";
}
public static class WallpaperGrouping
{
    public static string? ItemId(string id)=>int.TryParse(id,NumberStyles.None,CultureInfo.InvariantCulture,out int n)&&n>=0&&n<10000
        ?(1130000+n).ToString(CultureInfo.InvariantCulture):null;
    public static string RoleOf(string name)
    {
        if(name.Contains("icon",StringComparison.OrdinalIgnoreCase))return "Icon";
        if(Regex.IsMatch(name,@"(?:^|[_-])1(?:$|[_-])"))return "Foreground candidate";
        if(Regex.IsMatch(name,@"(?:^|[_-])2(?:$|[_-])"))return "Background candidate";
        return "Other layer";
    }
    public static WallpaperGroup[] Group(IEnumerable<WallpaperTexture> rows,IReadOnlyDictionary<string,string> names)
        =>rows.GroupBy(t=>t.Id,StringComparer.Ordinal).Select(g=>new WallpaperGroup(g.Key,
            names.TryGetValue(g.Key,out var name)?name:"Wallpaper "+g.Key,
            g.GroupBy(t=>t.Region,StringComparer.Ordinal).OrderBy(r=>r.Key,StringComparer.Ordinal)
                .Select(r=>new WallpaperVariant(r.Key,r.OrderBy(t=>t.Role=="Background candidate"?0:t.Role=="Foreground candidate"?1:t.Role=="Icon"?3:2)
                    .ThenBy(t=>t.Name,StringComparer.Ordinal).ThenBy(t=>t.Bundle,StringComparer.Ordinal).ToArray())).ToArray()))
            .OrderBy(g=>g.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(g=>g.Id,StringComparer.Ordinal).ToArray();
    // Use the local IDS_ITEM names already indexed by the accessory scanner.
    // A wallpaper number is an item index, never a card ID.
    public static Dictionary<string,string> LoadNames(string player,string cache,string locale,IEnumerable<string> ids)
    {
        var result=new Dictionary<string,string>(StringComparer.Ordinal);
        if(!File.Exists(cache))return result;
        var saved=JsonSerializer.Deserialize<Dictionary<string,AccessoryCacheEntry>>(File.ReadAllText(cache));
        if(saved is null)return result;
        string local=Path.GetFullPath(BundlePathResolver.GetLocalDataRoot(player)).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
        var wanted=ids.Distinct().Select(id=>(Id:id,Item:ItemId(id))).Where(x=>x.Item is not null)
            .ToDictionary(x=>AccessoryNames.ItemKey(x.Item!),x=>x.Id,StringComparer.OrdinalIgnoreCase);
        var ranks=new Dictionary<string,int>(StringComparer.Ordinal);
        foreach(var entry in saved.OrderBy(p=>p.Key.StartsWith(local,StringComparison.OrdinalIgnoreCase)?0:1).ThenBy(p=>p.Key,StringComparer.OrdinalIgnoreCase))
        foreach(var table in entry.Value?.Names??Array.Empty<AccessoryNameTable>())
        {
            if(table is null||table.Items is null)continue;
            int lang=string.Equals(table.Locale,locale,StringComparison.OrdinalIgnoreCase)?0:
                string.Equals(table.Locale,"en-us",StringComparison.OrdinalIgnoreCase)?1:2;
            int rank=lang*2+(entry.Key.StartsWith(local,StringComparison.OrdinalIgnoreCase)?0:1);
            foreach(var item in table.Items)
            {
                if(!wanted.TryGetValue(item.Key,out var id)||string.IsNullOrWhiteSpace(item.Value))continue;
                if(!ranks.TryGetValue(id,out int previous)||rank<previous){ranks[id]=rank;result[id]=item.Value;}
            }
        }
        return result;
    }
    public static (WallpaperTexture Back,WallpaperTexture Front)? Pair(WallpaperVariant variant)
    {
        var back=variant.Layers.Where(t=>t.Role=="Background candidate").ToArray();
        var front=variant.Layers.Where(t=>t.Role=="Foreground candidate").ToArray();
        return back.Length==1&&front.Length==1&&back[0].Id==front[0].Id&&back[0].Region==front[0].Region
            ?(back[0],front[0]):null;
    }
}
