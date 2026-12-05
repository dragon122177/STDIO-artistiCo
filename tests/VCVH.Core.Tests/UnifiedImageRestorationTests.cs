using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using VCVH.Core.Imaging;
namespace VCVH.Core.Tests;
public class UnifiedImageRestorationTests
{
    [Fact]
    public void FastEditorAndToolsProduceSamePixels()
    {
        using var input=new Image<Rgba32>(32,32);
        for(int y=0;y<32;y++)
        for(int x=0;x<32;x++)
            input[x,y]=new Rgba32((byte)(x%4<2?40:180),70,90,(byte)(y<5?127:255));
        using var editor=input.Clone();
        UnifiedImageRestoration.ApplyFast(editor);
        using var tools=UnifiedImageRestoration.Render(input,RestorationProfile.Fast);
        for(int y=0;y<32;y++)
        for(int x=0;x<32;x++)
        {
            Assert.Equal(editor[x,y],tools[x,y]);
            Assert.Equal(input[x,y].A,tools[x,y].A);
            if(input[x,y].A!=255)Assert.Equal(input[x,y],tools[x,y]);
        }
    }
    [Fact]
    public void CancelledRequestDoesNotRun()
    {
        using var input=new Image<Rgba32>(32,32);
        Assert.Throws<OperationCanceledException>(()=>UnifiedImageRestoration.Render(input,RestorationProfile.HighFidelity,cancellationToken:new CancellationToken(true)));
    }
    [Fact]
    public void NeuralCancellationDiscardsPartialResult()
    {
        using var input=new Image<Rgba32>(300,32,new Rgba32(30,50,70,255));
        using var cts=new CancellationTokenSource();
        int calls=0;
        Assert.Throws<OperationCanceledException>(()=>NeuralImageRestoration.Render(input,(tile,w,h)=>{
            calls++;cts.Cancel();return tile.Clone();
        },.5,cts.Token));
        Assert.Equal(1,calls);
        Assert.Equal(new Rgba32(30,50,70,255),input[0,0]);
    }
}
