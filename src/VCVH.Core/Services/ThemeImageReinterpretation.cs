namespace VCVH.Core.Services;

/// <summary>Rewrite every raster reference of a cloned theme, exactly once per unique asset.
/// No modification of the source theme, layout, palette or sequence timing.</summary>
public static class ThemeImageReinterpretation
{
    public static IReadOnlyList<string> Assets(PersonalTheme theme)
    {
        theme.Validate();
        var result=new HashSet<string>(StringComparer.Ordinal);
        void Add(string? value){if(value is not null)result.Add(value);}
        Add(theme.HeaderImage);Add(theme.BackgroundImage);
        foreach(var b in theme.Buttons.Values)
        {
            Add(b.Normal);Add(b.Hover);Add(b.Selected);Add(b.Backdrop);
            foreach(var f in b.IdleFrames)Add(f);
            foreach(var f in b.HoverFrames)Add(f);
        }
        return result.OrderBy(x=>x,StringComparer.Ordinal).ToArray();
    }
    public static PersonalTheme Rewrite(PersonalTheme source,Func<string,string> transform)
    {
        source.Validate();var copy=source.Clone();
        var map=new Dictionary<string,string>(StringComparer.Ordinal);
        string? Replace(string? old)
        {
            if(old is null)return null;
            if(map.TryGetValue(old,out var cached))return cached;
            string next=transform(old);
            if(next is null||!PersonalTheme.ValidAsset(next))throw new InvalidDataException("Invalid rewritten theme image.");
            map.Add(old,next);return next;
        }
        copy.HeaderImage=Replace(copy.HeaderImage);copy.BackgroundImage=Replace(copy.BackgroundImage);
        foreach(var b in copy.Buttons.Values)
        {
            b.Normal=Replace(b.Normal);b.Hover=Replace(b.Hover);b.Selected=Replace(b.Selected);b.Backdrop=Replace(b.Backdrop);
            b.IdleFrames=b.IdleFrames.Select(x=>Replace(x)!).ToList();
            b.HoverFrames=b.HoverFrames.Select(x=>Replace(x)!).ToList();
        }
        copy.Validate();return copy;
    }
}
