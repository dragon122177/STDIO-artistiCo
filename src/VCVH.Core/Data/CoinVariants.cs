using System.Text.RegularExpressions;

namespace VCVH.Core.Data;

/// <summary>Cosmetic duel coin icons, not currency or coin-toss behavior.</summary>
public static class CoinVariants
{
    public const string Category="Coin";
    private static readonly int[] Sizes={64,128,512};
    public static bool IsContainer(string container)
    {
        string key=container.Replace('\\','/').ToLowerInvariant();
        return key.Contains("cointoss",StringComparison.Ordinal)&&!key.Contains(".fbx",StringComparison.Ordinal);
    }
    public static AccessoryTexture? Identify(string name,string bundle,string path,int width,int height)
    {
        if(width!=height||!Sizes.Contains(width))return null;
        const string prefix="CoinTossIcon";
        if(!name.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))return null;
        string id=name[prefix.Length..].Replace("_","");
        if(!Regex.IsMatch(id,@"\A[0-9]{1,12}\z"))return null;
        return new(Category,id,name,bundle,path,width,height);
    }
    public static bool Complete(string id,IEnumerable<AccessoryTexture> textures)
    {
        var items=textures.ToArray();
        return items.Length==3&&items.Select(t=>t.Bundle).Distinct(StringComparer.OrdinalIgnoreCase).Count()==3
            &&items.Select(t=>t.Width).Order().SequenceEqual(Sizes)
            &&items.All(t=>t.Category==Category&&t.Id==id&&Identify(t.Name,t.Bundle,t.Path,t.Width,t.Height)?.Id==id);
    }
}
