using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace VCVH.Core.Imaging;

/// <summary>Visual quality diagnostics against the prepared canvas, not a provenance test.</summary>
public static class RestorationDiagnostics
{
    public readonly record struct Report(long VisiblePixels, long ChangedVisiblePixels,
        long AlphaDifferences, long ProtectedPixelDifferences, double MeanVisibleRgbDifference, int MaxVisibleRgbDifference)
    {
        public double ChangedPercent => VisiblePixels == 0 ? 0 : 100d * ChangedVisiblePixels / VisiblePixels;
    }

    public static Report Measure(Image<Rgba32> before, Image<Rgba32> after, CancellationToken token = default)
    {
        if(before.Size != after.Size || before.Frames.Count != 1 || after.Frames.Count != 1)
            throw new InvalidDataException("Diagnostics require matching single-frame canvases.");
        long visible = 0, changed = 0, alpha = 0, protectedPixels = 0, sum = 0;
        int max = 0;
        for(int y=0;y<before.Height;y++)
        {
            token.ThrowIfCancellationRequested();
            for(int x=0;x<before.Width;x++)
            {
                var a=before[x,y]; var b=after[x,y];
                if(a.A!=b.A)alpha++;
                if(a.A!=255 && a!=b)protectedPixels++;
                if(a.A==0)continue;
                visible++;
                int dr=Math.Abs(a.R-b.R),dg=Math.Abs(a.G-b.G),db=Math.Abs(a.B-b.B);
                if(dr+dg+db!=0)changed++;
                sum+=dr+dg+db;
                max=Math.Max(max,Math.Max(dr,Math.Max(dg,db)));
            }
        }
        return new(visible,changed,alpha,protectedPixels,visible==0?0:sum/(3d*visible),max);
    }

    public static void VerifyProtection(Report report)
    {
        if(report.AlphaDifferences!=0 || report.ProtectedPixelDifferences!=0)
            throw new InvalidDataException("Restoration changed protected transparency; output rejected.");
    }
}
