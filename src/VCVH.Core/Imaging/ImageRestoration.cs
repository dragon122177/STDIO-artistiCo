using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
namespace VCVH.Core.Imaging;
public enum ImageRestorationMode { Detail, Denoise, HighFidelity }
public static class ImageRestoration
{
    // Local edge-aware restoration of ordinary noise. No AI inference or resampling.
    public static Image<Rgba32> Render(Image<Rgba32> source,ImageRestorationMode mode,CancellationToken cancellationToken=default)
    {
        if(source.Frames.Count!=1||(long)source.Width*source.Height>ImageReinterpretation.MaxPixels)throw new InvalidDataException("Unsupported image.");
        if(!Enum.IsDefined(mode))throw new ArgumentOutOfRangeException(nameof(mode));
        cancellationToken.ThrowIfCancellationRequested();
        var output=source.Clone();
        try
        {
            if(mode==ImageRestorationMode.Detail){UnifiedImageRestoration.ApplyFast(output);return output;}
            bool fidelity=mode==ImageRestorationMode.HighFidelity;
            int limit=fidelity?22:36;
            double strength=fidelity?0.65:0.9;
            for(int y=1;y<source.Height-1;y++)
            {
            cancellationToken.ThrowIfCancellationRequested();
            for(int x=1;x<source.Width-1;x++)
            {
                var p=source[x,y];if(p.A!=255)continue;
                int total=limit*4,r=total*p.R,g=total*p.G,b=total*p.B,n=0;
                bool opaque=true;
                for(int dy=-1;dy<=1;dy++)
                for(int dx=-1;dx<=1;dx++)
                {
                    if(dx==0&&dy==0)continue;
                    var q=source[x+dx,y+dy];if(q.A!=255){opaque=false;continue;}
                    int distance=Math.Max(Math.Abs(p.R-q.R),Math.Max(Math.Abs(p.G-q.G),Math.Abs(p.B-q.B)));
                    if(distance>=limit)continue;
                    int weight=(limit-distance)*(dx==0||dy==0?2:1);
                    total+=weight;r+=weight*q.R;g+=weight*q.G;b+=weight*q.B;n++;
                }
                if(!opaque||n<(fidelity?5:3))continue;
                byte Mix(byte original,int sum)=>(byte)Math.Clamp((int)Math.Round(original+(sum/(double)total-original)*strength),0,255);
                output[x,y]=new Rgba32(Mix(p.R,r),Mix(p.G,g),Mix(p.B,b),p.A);
            }
            }
            return output;
        }
        catch{output.Dispose();throw;}
    }
    public readonly record struct Quality(double Psnr,double Ssim,long AlphaDifferences,long Pixels);
    // RGB PSNR and mean 8x8 luminance SSIM on mutually opaque pixels.
    public static Quality Compare(Image<Rgba32> a,Image<Rgba32> b)
    {
        if(a.Size!=b.Size||a.Frames.Count!=1||b.Frames.Count!=1)throw new InvalidDataException("Reference must have identical canvas and one frame.");
        double error=0,ssim=0;long count=0,alpha=0,blocks=0;
        for(int top=0;top<a.Height;top+=8)
        for(int left=0;left<a.Width;left+=8)
        {
            double sx=0,sy=0,sxx=0,syy=0,sxy=0;int n=0;
            for(int y=top;y<Math.Min(top+8,a.Height);y++)
            for(int x=left;x<Math.Min(left+8,a.Width);x++)
            {
                var p=a[x,y];var q=b[x,y];if(p.A!=q.A)alpha++;
                if(p.A!=255||q.A!=255)continue;
                int dr=p.R-q.R,dg=p.G-q.G,db=p.B-q.B;error+=dr*dr+dg*dg+db*db;count++;
                double u=.2126*p.R+.7152*p.G+.0722*p.B,v=.2126*q.R+.7152*q.G+.0722*q.B;
                sx+=u;sy+=v;sxx+=u*u;syy+=v*v;sxy+=u*v;n++;
            }
            if(n<2)continue;
            double mx=sx/n,my=sy/n,vx=Math.Max(0,sxx/n-mx*mx),vy=Math.Max(0,syy/n-my*my),cov=sxy/n-mx*my;
            ssim+=((2*mx*my+6.5025)*(2*cov+58.5225))/((mx*mx+my*my+6.5025)*(vx+vy+58.5225));blocks++;
        }
        return new(count==0?double.NaN:error==0?double.PositiveInfinity:10*Math.Log10(65025d/(error/(3*count))),blocks==0?double.NaN:ssim/blocks,alpha,count);
    }
}
