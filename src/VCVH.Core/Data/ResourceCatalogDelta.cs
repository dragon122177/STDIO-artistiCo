namespace VCVH.Core.Data;

public sealed record ResourceCatalogDelta(
    IReadOnlyList<(string Category,string Id)> Added,
    IReadOnlyList<(string Category,string Id)> Removed)
{
    public static ResourceCatalogDelta Compare(IEnumerable<(string Category,string Id)> before,
        IEnumerable<(string Category,string Id)> after)
    {
        var old=before.ToHashSet();var current=after.ToHashSet();
        return new(current.Except(old).OrderBy(x=>x.Category).ThenBy(x=>x.Id).ToArray(),
            old.Except(current).OrderBy(x=>x.Category).ThenBy(x=>x.Id).ToArray());
    }
}
