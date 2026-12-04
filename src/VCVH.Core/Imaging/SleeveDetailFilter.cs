using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace VCVH.Core.Imaging;

/// <summary>
/// Small, deterministic mid-scale Haar detail enhancement for opaque sleeve art.
/// No resampling, noise, randomization, alpha writes or changes to translucent pixels.
/// The original is not modified on disk. Maximum RGB adjustment is two byte levels.
/// </summary>
public static class SleeveDetailFilter
{
    private readonly record struct ColorMean(double R,double G,double B)
    {
        public double Y=>0.2126*R+0.7152*G+0.0722*B;
    }

    private static int Step(double detail,double luma)
    {
        // A modest luma boost and a smaller chromatic detail boost, no DC change.
        double delta=0.06*luma+0.025*(detail-luma);
        return Math.Clamp((int)Math.Round(delta,MidpointRounding.AwayFromZero),-2,2);
    }

    public static void Apply(Image<Rgba32> image)
    {
        ArgumentNullException.ThrowIfNull(image);
        // The difference of 2x2 means from their 4x4 mean is the second-level
        // Haar detail band. Leave partial edge blocks and any block containing
        // transparency untouched, so alpha edges and hidden RGB are unchanged.
        Span<ColorMean> means=stackalloc ColorMean[4];
        for(int y=0;y+3<image.Height;y+=4)
        for(int x=0;x+3<image.Width;x+=4)
        {
            bool opaque=true;
            double r=0,g=0,b=0;
            for(int q=0;q<4;q++)
            {
                int ox=x+(q%2)*2,oy=y+(q/2)*2;
                double qr=0,qg=0,qb=0;
                for(int dy=0;dy<2;dy++)
                for(int dx=0;dx<2;dx++)
                {
                    var pixel=image[ox+dx,oy+dy];
                    opaque &= pixel.A==255;
                    qr+=pixel.R;qg+=pixel.G;qb+=pixel.B;
                }
                means[q]=new(qr/4,qg/4,qb/4);
                r+=qr;g+=qg;b+=qb;
            }
            if(!opaque)continue;
            var mean=new ColorMean(r/16,g/16,b/16);
            for(int q=0;q<4;q++)
            {
                var m=means[q];
                double yDetail=m.Y-mean.Y;
                int dr=Step(m.R-mean.R,yDetail),dg=Step(m.G-mean.G,yDetail),db=Step(m.B-mean.B,yDetail);
                if(dr==0&&dg==0&&db==0)continue;
                int ox=x+(q%2)*2,oy=y+(q/2)*2;
                for(int dy=0;dy<2;dy++)
                for(int dx=0;dx<2;dx++)
                {
                    var pixel=image[ox+dx,oy+dy];
                    pixel.R=(byte)Math.Clamp(pixel.R+dr,0,255);
                    pixel.G=(byte)Math.Clamp(pixel.G+dg,0,255);
                    pixel.B=(byte)Math.Clamp(pixel.B+db,0,255);
                    image[ox+dx,oy+dy]=pixel;
                }
            }
        }
    }
}
