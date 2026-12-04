using System.Windows.Media;
using System.Windows.Media.Imaging;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace VCVH.Desktop;

internal static class PreviewBitmap
{
    // Display only: no PNG encode/decode or temporary files in the render loop.
    public static BitmapSource FromRgba(Image<Rgba32> image)
    {
        using var bgra=image.CloneAs<Bgra32>();
        int stride=checked(bgra.Width*4);
        var bytes=new byte[checked(stride*bgra.Height)];
        bgra.CopyPixelDataTo(bytes);
        var bitmap=BitmapSource.Create(bgra.Width,bgra.Height,96,96,PixelFormats.Bgra32,null,bytes,stride);
        bitmap.Freeze();
        return bitmap;
    }
}
