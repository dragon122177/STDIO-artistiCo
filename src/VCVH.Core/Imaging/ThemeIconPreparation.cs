using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace VCVH.Core.Imaging;
public static class ThemeIconPreparation
{
    // Include every nonzero alpha pixel so even soft antialiased edges survive.
    public static Rectangle VisibleBounds(Image<Rgba32> image)
    {
        int l=image.Width,t=image.Height,r=-1,b=-1;
        image.ProcessPixelRows(accessor=>{
            for(int y=0;y<accessor.Height;y++)
            {
                var row=accessor.GetRowSpan(y);
                for(int x=0;x<row.Length;x++)if(row[x].A!=0){l=Math.Min(l,x);t=Math.Min(t,y);r=Math.Max(r,x);b=Math.Max(b,y);}
            }
        });
        return r<l?new Rectangle(0,0,image.Width,image.Height):new Rectangle(l,t,r-l+1,b-t+1);
    }
    public static void Normalize(Image<Rgba32> image,int width,int height,bool trim)
    {
        if(trim){var bounds=VisibleBounds(image);if(bounds.Width!=image.Width||bounds.Height!=image.Height)image.Mutate(x=>x.Crop(bounds));}
        if(image.Width>width||image.Height>height)image.Mutate(x=>x.Resize(new ResizeOptions{Size=new Size(width,height),Mode=ResizeMode.Max}));
    }
}
