using VCVH.Core.Data;
namespace VCVH.Core.Tests;
public class CardBundleIndexTests
{
    [Fact]
    public void EmptyClassificationsAndArtIdsSurviveAndChangedStampsMiss()
    {
        string root=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        try
        {
            string path=Path.Combine(root,"cards.json");
            var entries=new Dictionary<string,CardBundleIndexEntry>{
                {"a",new(100,200,new[]{123})},{"b",new(50,60,Array.Empty<int>())}};
            CardBundleIndex.Save(path,entries);
            var loaded=CardBundleIndex.Load(path);
            Assert.True(CardBundleIndex.Matches(loaded["a"],100,200));
            Assert.Equal(123,Assert.Single(loaded["a"].ArtIds));
            Assert.False(CardBundleIndex.Matches(loaded["a"],100,201));
            Assert.True(CardBundleIndex.Matches(loaded["b"],50,60));
            entries.Remove("b");CardBundleIndex.Save(path,entries);
            Assert.Single(CardBundleIndex.Load(path));Assert.Single(Directory.GetFiles(root));
        }
        finally{if(Directory.Exists(root))Directory.Delete(root,true);}
    }
}
