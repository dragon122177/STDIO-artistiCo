using VCVH.Core.Services;

namespace VCVH.Core.Tests;

public class OriginalRestoreSizeTests
{
    [Theory]
    [InlineData(512,512,true)]
    [InlineData(512,1024,true)]
    [InlineData(512,683,true)]
    [InlineData(704,1024,false)]
    [InlineData(0,0,false)]
    [InlineData(1024,512,false)]
    public void RejectsComposedCanvasAsOriginal(int width, int height, bool valid)
        => Assert.Equal(valid, OverFrameModService.IsRestorableIllustrationSize(width,height));
}
