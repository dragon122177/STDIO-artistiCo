using VCVH.Core.Data;
using VCVH.Core.Services;
namespace VCVH.Core.Tests;
public class WallpaperExtractionPathTests
{
    [Fact]
    public void ExtractionUsesStableResourcePath()
    {
        var item=new WallpaperTexture("0152","TCG","WallPaper0152_1","c9b10bbf","ignored",1480,1172,true);
        var path=WallpaperPack.ExtractionPath("extracted",item);
        Assert.Equal(Path.Combine("extracted","0152","TCG","c9b10bbf-wallpaper0152_1.png"),path);
        Assert.Throws<InvalidDataException>(()=>WallpaperPack.ExtractionPath("extracted",item with {Id="../x"}));
        Assert.Throws<InvalidDataException>(()=>WallpaperPack.ValidateEditable(item with {Editable=false}));
        WallpaperPack.ValidateEditable(item);
    }
}
