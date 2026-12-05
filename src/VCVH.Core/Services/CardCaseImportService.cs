using System.Text.Json;
using SixLabors.ImageSharp.PixelFormats;
using VCVH.Core.Imaging;

namespace VCVH.Core.Services;

public static class CardCaseImportService
{
    private sealed record Template(int FormatVersion,string Name,string Id,CardCaseExtractionFile[] Files);
    public static IReadOnlyDictionary<string,string> Validate(CardCaseExtractionPlan plan,string folder)
    {
        string root=Path.GetFullPath(folder);
        string metadata=Path.Combine(root,"cardcase_info.json");
        if(!File.Exists(metadata))throw new InvalidDataException("Missing cardcase_info.json. Select the extracted set folder.");
        if(new FileInfo(metadata).Length>128*1024)throw new InvalidDataException("Template metadata exceeds 128 KiB.");
        var template=JsonSerializer.Deserialize<Template>(File.ReadAllText(metadata),new JsonSerializerOptions{PropertyNameCaseInsensitive=true});
        if(template is null||template.FormatVersion!=1||template.Id!=plan.Id||template.Files is null||template.Files.Length!=plan.Files.Count)
            throw new InvalidDataException("Template does not match the selected card case or format.");
        var files=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(var expected in plan.Files)
        {
            // Never derive filesystem paths from untrusted metadata. Only the live catalog's plan is used.
            if(template.Files.Count(f=>f==expected)!=1)
                throw new InvalidDataException("Template identity differs from current catalog: "+expected.RelativePath+". Extract a fresh set.");
            string path=Path.Combine(root,expected.RelativePath);
            ValidatePng(expected,path);
            files.Add(expected.Bundle,path);
        }
        return files;
    }

    public static void ValidatePng(CardCaseExtractionFile file,string path)
    {
        if(!File.Exists(path))throw new FileNotFoundException("Missing "+file.RelativePath,path);
        using(var stream=File.OpenRead(path))
        {
            if(stream.Length<8||stream.Length>16*1024*1024)throw new InvalidDataException("Invalid PNG size: "+file.RelativePath);
            Span<byte> header=stackalloc byte[8];stream.ReadExactly(header);
            if(!header.SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}))
                throw new InvalidDataException("Expected PNG: "+file.RelativePath);
        }
        var info=SafeImage.Identify(path);
        if(info.Width!=file.Width||info.Height!=file.Height)
            throw new InvalidDataException($"{file.RelativePath}: expected {file.Width} x {file.Height}, found {info.Width} x {info.Height}.");
        using var decoded=SafeImage.Load<Rgba32>(path);
        if(decoded.Frames.Count!=1||decoded.Width!=file.Width||decoded.Height!=file.Height)
            throw new InvalidDataException("Expected single-frame native PNG: "+file.RelativePath);
    }

    // Filter each final-size texture, after the existing stretch framing. The
    // optional filter itself never resizes or changes alpha. Save a verified copy.
    public static void PrepareReinterpreted(string input,int width,int height,string output)
    {
        using var source=ImageReinterpretation.Load(input);
        using var native=source.Width==width&&source.Height==height?source.Clone():
            AccessoryFraming.Render(source,width,height,AccessoryFit.Stretch);
        UnifiedImageRestoration.ApplyFast(native);
        ImageReinterpretation.SaveNewPng(native,output);
    }

    public static void VerifyPixels(string expected,string actual)
    {
        using var source=SafeImage.Load<Rgba32>(expected);
        using var written=SafeImage.Load<Rgba32>(actual);
        if(source.Width!=written.Width||source.Height!=written.Height)
            throw new InvalidDataException("Candidate PNG dimensions differ.");
        for(int y=0;y<source.Height;y++)
        for(int x=0;x<source.Width;x++)
        {
            var a=source[x,y];var b=written[x,y];
            // Fully transparent RGB has no visible contribution; alpha must still match.
            if(a.A!=b.A||(a.A!=0&&a!=b))
                throw new InvalidDataException("Candidate texture pixels differ from source at "+x+","+y+".");
        }
    }
}
