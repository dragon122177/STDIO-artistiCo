using System.Text.Json;
using VCVH.Core.Data;

namespace VCVH.Core.Tests;

public class SavedResourceCatalogTests
{
    [Fact]
    public void SavedCatalogsLoadWithoutAnyGameFiles()
    {
        string root=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string player=Path.Combine(root,"missing-player"),index=Path.Combine(root,"accessories.json"),wall=Path.Combine(root,"wallpapers.json");
            string bundle=Path.Combine(player,"0000","ab","abcdef12");
            Assert.Null(CardCatalogExtractor.LoadAccessoryCatalog(player,index));
            Assert.Null(CardCatalogExtractor.LoadWallpaperCatalog(wall));
            var texture=new AccessoryTexture("Sleeve common","123","ProtectorIcon123","abcdef12",bundle,512,1024);
            var names=new AccessoryNameTable("en-us",new(){{AccessoryNames.ItemKey("123"),"Saved sleeve"}});
            File.WriteAllText(index,JsonSerializer.Serialize(new Dictionary<string,AccessoryCacheEntry>{{bundle,new(1,2,new[]{texture},new[]{names})}}));
            var rows=CardCatalogExtractor.LoadAccessoryCatalog(player,index);
            Assert.Equal("Saved sleeve",Assert.Single(rows!).Label);
            var wallpaper=new WallpaperTexture("0076","TCG","monster","abcdef12",bundle,512,1024,true);
            File.WriteAllText(wall,JsonSerializer.Serialize(new Dictionary<string,WallpaperCacheEntry>{{bundle,new(1,2,new[]{wallpaper})}}));
            Assert.Equal(wallpaper,Assert.Single(CardCatalogExtractor.LoadWallpaperCatalog(wall)!));
            Assert.False(Directory.Exists(player));
        }
        finally{Directory.Delete(root,true);}
    }
}
