using VCVH.Core.Services;
namespace VCVH.Core.Tests;
public class ThemeImageReinterpretationTests
{
    private static string Asset(char c)=>new string(c,64)+".png";
    [Fact] public void AllRasterSlotsAreRewrittenOnceAndMetadataRemains()
    {
        var t=PersonalTheme.StagePop();var b=t.Buttons["CardArtTab"];
        t.HeaderImage=Asset('a');t.BackgroundImage=Asset('b');t.ReinterpretNewImages=true;
        b.Normal=Asset('a');b.Hover=Asset('b');b.Selected=Asset('c');b.Backdrop=Asset('d');
        b.IdleFrames=new(){Asset('a'),Asset('c')};b.HoverFrames=new(){Asset('d'),Asset('d')};
        b.IdleFps=7;b.HoverFps=13;b.HoverLoop=true;b.OffsetX=20;b.IconZoom=120;
        var calls=new List<string>();var copy=ThemeImageReinterpretation.Rewrite(t,x=>{calls.Add(x);return Asset((char)('1'+x[0]-'a'));});
        Assert.Equal(4,calls.Count);Assert.Equal(4,ThemeImageReinterpretation.Assets(t).Count);
        Assert.Equal(Asset('a'),t.HeaderImage);Assert.Equal(Asset('1'),copy.HeaderImage);Assert.Equal(Asset('2'),copy.BackgroundImage);
        var cb=copy.Buttons["CardArtTab"];Assert.Equal(Asset('1'),cb.Normal);Assert.Equal(Asset('2'),cb.Hover);Assert.Equal(Asset('3'),cb.Selected);Assert.Equal(Asset('4'),cb.Backdrop);
        Assert.Equal(new[]{Asset('1'),Asset('3')},cb.IdleFrames);Assert.Equal(new[]{Asset('4'),Asset('4')},cb.HoverFrames);
        Assert.Equal(7,cb.IdleFps);Assert.Equal(13,cb.HoverFps);Assert.True(cb.HoverLoop);Assert.Equal(20,cb.OffsetX);Assert.Equal(120,cb.IconZoom);Assert.Equal(b.FrameStyle,cb.FrameStyle);
        Assert.Equal(t.Colors["AccentBrush"],copy.Colors["AccentBrush"]);Assert.True(copy.ReinterpretNewImages);
    }
    [Fact] public void FailedTransformNeverChangesOriginal()
    {
        var t=PersonalTheme.StagePop();t.HeaderImage=Asset('a');t.BackgroundImage=Asset('b');
        Assert.Throws<IOException>(()=>ThemeImageReinterpretation.Rewrite(t,x=>x==Asset('a')?Asset('c'):throw new IOException()));
        Assert.Equal(Asset('a'),t.HeaderImage);Assert.Equal(Asset('b'),t.BackgroundImage);
        Assert.Empty(ThemeImageReinterpretation.Assets(PersonalTheme.StagePop()));
    }
}
