using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace VCVH.Core.Services;

/// <summary>Final-only, non-ZIP Overframe container. PNG data retains its lossless compression.</summary>
public static class VFramePackage
{
    private static readonly byte[] Magic="VCVHF001"u8.ToArray();
    private static readonly UTF8Encoding Utf8=new(false,true);
    private const int MaxCards=10000, MaxCanvas=32*1024*1024, MaxName=2048;
    private const long MaxPackage=4L*1024*1024*1024;

    private static string CanvasPath(int id)=>$"cards/{id}/applied.png";

    private static void Validate(OverFrameBundleCardEntry card)
    {
        if(card.CardId<=0||card.ArtId is null or <=0 or >65535||
            card.OverframeBaseId is null or <=0 or >65535||
            card.Bundle is not {Length:8}||!card.Bundle.All(Uri.IsHexDigit)||
            string.IsNullOrWhiteSpace(card.Name)||card.Name.Length>512||card.Name.Any(char.IsControl)||
            Utf8.GetByteCount(card.Name)>MaxName)
            throw new InvalidDataException("Invalid VFrame card metadata.");
    }

    private static void ValidateCanvas(byte[] png)
    {
        if(png.Length<33||png.Length>MaxCanvas||
            !png.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10})||
            BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(8,4))!=13||
            !png.AsSpan(12,4).SequenceEqual("IHDR"u8)||
            BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(16,4))!=704||
            BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(20,4))!=1024)
            throw new InvalidDataException("Expected a 704 x 1024 PNG canvas.");
    }

    private static byte[] Exact(BinaryReader reader,int length)
    {
        var bytes=reader.ReadBytes(length);
        if(bytes.Length!=length)throw new EndOfStreamException("Truncated VFrame package.");
        return bytes;
    }

    public static void Write(string output,OverFrameBundleManifest manifest,string staging,CancellationToken token=default)
    {
        if(manifest.Cards.Count is <1 or >MaxCards)throw new InvalidDataException("Invalid VFrame card count.");
        output=Path.GetFullPath(output);
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        var temp=output+"."+Guid.NewGuid().ToString("N")+".tmp";
        var seen=new HashSet<int>();
        try
        {
            using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            using(var writer=new BinaryWriter(file,Utf8,true))
            {
                writer.Write(Magic);writer.Write(manifest.Cards.Count);
                foreach(var card in manifest.Cards)
                {
                    token.ThrowIfCancellationRequested();
                    Validate(card);
                    if(!seen.Add(card.CardId))throw new InvalidDataException("Duplicate VFrame card.");
                    if(card.AppliedPng!=CanvasPath(card.CardId))throw new InvalidDataException("Missing final canvas.");
                    var path=Path.Combine(staging,CanvasPath(card.CardId));
                    var length=new FileInfo(path).Length;
                    if(length<33||length>MaxCanvas||file.Position+length+4096>MaxPackage)
                        throw new InvalidDataException("VFrame size limit exceeded.");
                    var png=File.ReadAllBytes(path);
                    ValidateCanvas(png);
                    var name=Utf8.GetBytes(card.Name);
                    writer.Write(card.CardId);writer.Write((ushort)card.ArtId!.Value);
                    writer.Write((ushort)card.OverframeBaseId!.Value);
                    writer.Write(Convert.FromHexString(card.Bundle!));
                    writer.Write((ushort)name.Length);writer.Write(name);
                    writer.Write(png.Length);writer.Write(SHA256.HashData(png));writer.Write(png);
                }
                writer.Flush();file.Flush(true);
            }
            token.ThrowIfCancellationRequested();
            File.Move(temp,output,true);
        }
        finally {if(File.Exists(temp))File.Delete(temp);}
    }

    public static OverFrameBundleManifest Read(string path,string? extractRoot=null,IReadOnlySet<int>? selected=null,CancellationToken token=default)
    {
        using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        if(file.Length>MaxPackage)throw new InvalidDataException("VFrame package too large.");
        using var reader=new BinaryReader(file,Utf8,true);
        if(!Exact(reader,Magic.Length).AsSpan().SequenceEqual(Magic))
            throw new InvalidDataException("Unsupported VFrame package.");
        int count=reader.ReadInt32();
        if(count is <1 or >MaxCards)throw new InvalidDataException("Invalid VFrame card count.");
        var result=new OverFrameBundleManifest();
        var ids=new HashSet<int>();
        for(int i=0;i<count;i++)
        {
            token.ThrowIfCancellationRequested();
            int id=reader.ReadInt32();
            var card=new OverFrameBundleCardEntry
            {
                CardId=id,ArtId=reader.ReadUInt16(),OverframeBaseId=reader.ReadUInt16(),
                Bundle=Convert.ToHexString(Exact(reader,4)).ToLowerInvariant(),
            };
            int nameLength=reader.ReadUInt16();
            if(nameLength is <1 or >MaxName)throw new InvalidDataException("Invalid VFrame title length.");
            card.Name=Utf8.GetString(Exact(reader,nameLength));
            card.AppliedPng=CanvasPath(id);
            Validate(card);
            if(!ids.Add(id))throw new InvalidDataException("Duplicate VFrame card.");
            int length=reader.ReadInt32();
            if(length<33||length>MaxCanvas||file.Length-file.Position<32L+length)
                throw new InvalidDataException("Invalid VFrame canvas length.");
            var hash=Exact(reader,32);
            var png=Exact(reader,length);
            ValidateCanvas(png);
            if(!CryptographicOperations.FixedTimeEquals(hash,SHA256.HashData(png)))
                throw new InvalidDataException("VFrame canvas digest mismatch.");
            if(extractRoot is not null&&(selected is null||selected.Contains(id)))
            {
                var output=Path.Combine(extractRoot,CanvasPath(id));
                Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                using var target=new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.None);
                target.Write(png);
            }
            result.Cards.Add(card);
        }
        if(file.Position!=file.Length)throw new InvalidDataException("Unexpected trailing VFrame data.");
        return result;
    }
}
