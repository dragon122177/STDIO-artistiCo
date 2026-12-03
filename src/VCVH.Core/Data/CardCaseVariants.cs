using System.Globalization;
using System.Text.RegularExpressions;

namespace VCVH.Core.Data;

public static class CardCaseVariants
{
    public const string Normal="Card case / Normal";
    public const string Reverse="Card case / Reverse";
    public const string Open="Card case / Open";
    public static bool IsCardCase(string category)=>category is Normal or Reverse or Open;

    public static AccessoryTexture? Identify(string name,string bundle,string path,int width,int height)
    {
        if(width!=height || width is not (256 or 512))return null;
        // The numeric part is the case index. Localized item IDs use the 1080000 range.
        var number=Regex.Match(name,@"[0-9]+");
        if(!number.Success||Regex.Matches(name,@"[0-9]+").Count!=1||
            !int.TryParse(number.Value,NumberStyles.None,CultureInfo.InvariantCulture,out int index)||
            index<0||index>=10000)return null;
        string stem=Regex.Replace(name,@"[0-9]+","").ToLowerInvariant();
        string? category=stem switch
        {
            "deckcase" when width==256=>Normal,
            "deckcase_l"=>Normal,
            "deckcase_l_reverse"=>Reverse,
            "deckcase_open_l"=>Open,
            _=>null
        };
        return category is null?null:new AccessoryTexture(category,
            (1080000+index).ToString(CultureInfo.InvariantCulture),name,bundle,path,width,height);
    }

    public static string? Slot(string category,string name,int width,int height)
    {
        var t=Identify(name,"","",width,height);
        if(t is null||t.Category!=category)return null;
        string stem=Regex.Replace(name,@"[0-9]+","").ToLowerInvariant();
        return stem=="deckcase"?"Small":width==256?"Medium":"Large";
    }
    public static bool Complete(string category,string id,IEnumerable<(string Name,int Width,int Height)> textures)
    {
        if(!IsCardCase(category))return false;
        var list=textures.ToArray();
        var expected=category==Normal?new[]{"Large","Medium","Small"}:new[]{"Large","Medium"};
        if(list.Length!=expected.Length)return false;
        var slots=new List<string>();
        foreach(var t in list)
        {
            var item=Identify(t.Name,"","",t.Width,t.Height);
            var slot=Slot(category,t.Name,t.Width,t.Height);
            if(item is null||item.Id!=id||slot is null)return false;
            slots.Add(slot);
        }
        return slots.OrderBy(x=>x,StringComparer.Ordinal).SequenceEqual(expected);
    }
}
