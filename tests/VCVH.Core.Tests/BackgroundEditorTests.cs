using VCVH.Core.Assets;
using VCVH.Core.Imaging;

namespace VCVH.Core.Tests;

public class BackgroundEditorTests
{
    [Fact]
    public void OtherResourceVerificationRejectsChangedRemovedAndAddedObjects()
    {
        var before=new Dictionary<string,string>{{"entry:resS","a"},{"object:CAB:2","b"}};
        Assert.True(SharedBackgroundEditor.SameUntouchedResources(before,new Dictionary<string,string>(before)));
        Assert.False(SharedBackgroundEditor.SameUntouchedResources(before,new Dictionary<string,string>{{"entry:resS","a"},{"object:CAB:2","c"}}));
        Assert.False(SharedBackgroundEditor.SameUntouchedResources(before,new Dictionary<string,string>{{"entry:resS","a"}}));
        Assert.False(SharedBackgroundEditor.SameUntouchedResources(before,new Dictionary<string,string>(before){{"new","x"}}));
    }
    [Theory]
    [InlineData("a.png",true)]
    [InlineData("a.JPG",true)]
    [InlineData("a.webp",true)]
    [InlineData("a.mp4",false)]
    [InlineData("a.gif",false)]
    public void LibraryAcceptsOnlyStaticImageFormats(string name,bool expected)
        =>Assert.Equal(expected,BackgroundLibrary.IsSupported(name));
}
