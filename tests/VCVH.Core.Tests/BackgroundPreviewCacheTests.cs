using VCVH.Core.Assets;

namespace VCVH.Core.Tests;

public class BackgroundPreviewCacheTests
{
    [Fact]
    public void ReplacesOnePreviewWithoutReadingTheGame()
    {
        string root=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string player=Path.Combine(root,"missing-game","LocalData","player");
            string cache=BackgroundPreviewCache.PathFor(Path.Combine(root,"cache"),player);
            Assert.Null(BackgroundPreviewCache.Load(cache));
            var target=new BackgroundTextureInfo(SharedBackgroundReader.TargetName,"CAB-test",1,1,1);
            var preview=new BackgroundInspection(target,new byte[]{137,80,78,71,13,10,26,10},Array.Empty<BackgroundTextureInfo>(),new Dictionary<string,int>(),Array.Empty<string>());
            var first=new SavedBackgroundPreview(new(100,200),preview);
            BackgroundPreviewCache.Save(cache,first);
            Assert.Equal(first.Stamp,BackgroundPreviewCache.Load(cache)!.Stamp);
            var next=first with { Stamp=new(101,201) };
            BackgroundPreviewCache.Save(cache,next);
            Assert.Equal(next.Stamp,BackgroundPreviewCache.Load(cache)!.Stamp);
            Assert.Single(Directory.GetFiles(Path.GetDirectoryName(cache)!));
            Assert.False(Directory.Exists(player));
        }
        finally{Directory.Delete(root,true);}
    }
}
