using VCVH.Core.Data;

namespace VCVH.Core.Tests;

public class ResourceCatalogDeltaTests
{
    [Fact]
    public void CountsNewAndRemovedByCategoryAndStableId()
    {
        var d=ResourceCatalogDelta.Compare(
            new[]{("Sleeve TCG","1"),("Profile icon","2"),("Sleeve OCG","3")},
            new[]{("Sleeve TCG","1"),("Profile icon","2"),("Sleeve TCG","3"),("Profile icon","4"),("Profile icon","4")});
        Assert.Equal(2,d.Added.Count);
        Assert.Contains(("Sleeve TCG","3"),d.Added);
        Assert.Contains(("Profile icon","4"),d.Added);
        Assert.Equal(("Sleeve OCG","3"),Assert.Single(d.Removed));
    }
}
