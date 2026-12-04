using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AssetsTools.NET;
using AssetsTools.NET.Extra;
using AssetsTools.NET.Texture;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using VCVH.Core.Game;
using VCVH.Core.Imaging;
using VCVH.Core.Services;

namespace VCVH.Core.Assets;

public static class SharedBackgroundEditor
{
    private sealed record Backup(BackgroundTextureInfo Target,string RawHash,string PngHash);
    private sealed record Snapshot(BackgroundTextureInfo Target,byte[] Raw,Dictionary<string,string> Other);
    private static string Hash(string path){using var f=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(f));}
    private static string Hash(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes));
    private static string RangeHash(Stream stream,long offset,long length)
    {
        if(offset<0||length<0||offset>stream.Length-length)throw new InvalidDataException("Invalid resource range.");
        stream.Position=offset;
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer=System.Buffers.ArrayPool<byte>.Shared.Rent((int)Math.Clamp(length,4096,1024*1024));
        try
        {
            while(length>0)
            {
                int take=(int)Math.Min(length,buffer.Length);
                stream.ReadExactly(buffer,0,take);hash.AppendData(buffer,0,take);length-=take;
            }
            return Convert.ToHexString(hash.GetHashAndReset());
        }
        finally{System.Buffers.ArrayPool<byte>.Shared.Return(buffer);}
    }
    public static bool SameUntouchedResources(IReadOnlyDictionary<string,string> before,IReadOnlyDictionary<string,string> after)
        =>before.Count==after.Count&&before.All(p=>after.TryGetValue(p.Key,out var hash)&&hash==p.Value);

    private static Snapshot Process(string path,BackgroundTextureInfo expected,string? output=null,string? image=null,byte[]? restore=null)
    {
        var am=new AssetsManager();
        try
        {
            am.LoadClassPackage(ClassDataLocator.FindClassDataPath());
            var bundle=am.LoadBundleFile(path,unpackIfPacked:true);
            var dirs=bundle.file.BlockAndDirInfo.DirectoryInfos;
            if(dirs.Select(d=>d.Name).Distinct(StringComparer.Ordinal).Count()!=dirs.Count)
                throw new InvalidDataException("Ambiguous bundle directory names.");
            var other=new Dictionary<string,string>(StringComparer.Ordinal);
            byte[]? raw=null;
            for(int i=0;i<dirs.Count;i++)
            {
                var dir=dirs[i];
                if(dir.Name!=expected.SerializedFile)
                {
                    bundle.file.GetFileRange(i,out long offset,out long length);
                    other.Add("entry:"+dir.Name,RangeHash(bundle.file.DataReader.BaseStream,offset,length));
                    continue;
                }
                if(!bundle.file.IsAssetsFile(i))throw new InvalidDataException("Target serialized file missing.");
                var file=am.LoadAssetsFileFromBundle(bundle,i,false);
                am.LoadClassDatabaseFromPackage(file.file.Metadata.UnityVersion);
                var target=file.file.GetAssetInfo(expected.PathId);
                if(target is null||!file.file.GetAssetsOfType(AssetClassID.Texture2D).Any(t=>t.PathId==expected.PathId))
                    throw new InvalidDataException("Background texture identity changed.");
                var field=am.GetBaseField(file,target);
                var texture=TextureFile.ReadTextureFile(field);
                if(texture.m_Name!=expected.Name||texture.m_Width!=expected.Width||texture.m_Height!=expected.Height)
                    throw new InvalidDataException("Background texture dimensions or name changed.");
                foreach(var info in file.file.AssetInfos)
                {
                    long pos=info.GetAbsoluteByteOffset(file.file);
                    if(info.PathId==expected.PathId)
                    {
                        if(info.ByteSize>160*1024*1024)throw new InvalidDataException("Background object exceeds backup limit.");
                        file.file.Reader.Position=pos;
                        raw=file.file.Reader.ReadBytes(checked((int)info.ByteSize));
                        if(raw.Length!=info.ByteSize)throw new EndOfStreamException();
                    }
                    else other.Add("object:"+dir.Name+":"+info.PathId+":"+info.TypeId,
                        RangeHash(file.file.Reader.BaseStream,pos,info.ByteSize));
                }
                if(output is not null)
                {
                    if(restore is not null)target.SetNewData(restore);
                    else
                    {
                        var rgba=ImagePreparation.PrepareRgba32TextureBytes(image!,expected.Width,expected.Height);
                        texture.m_TextureFormat=(int)TextureFormat.RGBA32;
                        texture.m_MipCount=1;
                        texture.SetPictureData(rgba,expected.Width,expected.Height);
                        texture.WriteTo(field);
                        field["m_TextureFormat"].AsInt=(int)TextureFormat.RGBA32;
                        if(!field["m_MipCount"].IsDummy)field["m_MipCount"].AsInt=1;
                        if(!field["m_CompleteImageSize"].IsDummy)field["m_CompleteImageSize"].AsInt=rgba.Length;
                        if(!field["m_StreamData"].IsDummy)
                        {
                            field["m_StreamData"]["offset"].AsULong=0;
                            field["m_StreamData"]["size"].AsUInt=0;
                            field["m_StreamData"]["path"].AsString="";
                        }
                        target.SetNewData(field);
                    }
                    dir.SetNewData(file.file);
                }
            }
            if(raw is null)throw new InvalidDataException("Target object not found.");
            if(output is not null)
            {
                string unpacked=output+".unpacked";
                try
                {
                    using(var writer=new AssetsFileWriter(unpacked))bundle.file.Write(writer);
                    am.UnloadAll();
                    var packed=am.LoadBundleFile(unpacked);
                    using(var writer=new AssetsFileWriter(output))packed.file.Pack(writer,AssetBundleCompressionType.LZ4);
                }
                finally{am.UnloadAll();if(File.Exists(unpacked))File.Delete(unpacked);}
            }
            return new(expected,raw,other);
        }
        finally{am.UnloadAll();}
    }
    public static SavedBackgroundPreview Apply(string playerPath,string? preparedPng,string backupRoot,IProgress<string>? progress=null,BackgroundFileStamp? expectedStamp=null,BackgroundTextureInfo? expectedTarget=null)
    {
        string live=GamePathLocator.ResolveUnity3dPath(playerPath);
        if(expectedStamp is not null&&BackgroundFileStamp.Read(live)!=expectedStamp)
            throw new IOException("Background changed since the saved preview. Click Refresh installed background.");
        string key=Hash(Encoding.UTF8.GetBytes(Path.GetFullPath(live).ToUpperInvariant()));
        string backup=Path.Combine(backupRoot,key);
        string token=Guid.NewGuid().ToString("N");
        string candidate=live+".vcvh-"+token+".tmp";
        string originalHash=Hash(live);
        progress?.Report("Reading current background and preserving other resources…");
        var current=SharedBackgroundReader.Inspect(playerPath);
        var target=current.Background;
        if(expectedTarget is not null&&target!=expectedTarget)
            throw new InvalidDataException("Background identity changed. Refresh before editing.");
        if(Hash(live)!=originalHash)throw new IOException("Shared file changed during inspection.");
        var before=Process(live,target);
        string? stage=null;
        try
        {
            if(!Directory.Exists(backup))
            {
                if(preparedPng is null)throw new InvalidDataException("No original background backup exists.");
                Directory.CreateDirectory(backupRoot);
                stage=backup+".tmp-"+token;Directory.CreateDirectory(stage);
                File.WriteAllBytes(Path.Combine(stage,"texture.bin"),before.Raw);
                File.WriteAllBytes(Path.Combine(stage,"original.png"),current.Png);
                File.WriteAllText(Path.Combine(stage,"backup.json"),JsonSerializer.Serialize(new Backup(target,Hash(before.Raw),Hash(current.Png))));
                Directory.Move(stage,backup);stage=null;
            }
            var record=JsonSerializer.Deserialize<Backup>(File.ReadAllText(Path.Combine(backup,"backup.json")));
            string rawPath=Path.Combine(backup,"texture.bin"),pngPath=Path.Combine(backup,"original.png");
            if(record is null||record.Target!=target||Hash(rawPath)!=record.RawHash||Hash(pngPath)!=record.PngHash)
                throw new InvalidDataException("Backup identity or integrity differs. Do not reuse a backup from a different game build.");
            if(preparedPng is not null)
            {
                var info=SafeImage.Identify(preparedPng);
                if(info.Width!=target.Width||info.Height!=target.Height)throw new InvalidDataException("Prepared background must match native dimensions.");
            }
            progress?.Report("Preparing only the selected texture…");
            var raw=preparedPng is null?File.ReadAllBytes(rawPath):null;
            var staged=Process(live,target,candidate,preparedPng,raw);
            if(Hash(staged.Raw)!=Hash(before.Raw)||!SameUntouchedResources(before.Other,staged.Other))
                throw new IOException("Shared resources changed before staging.");
            var after=Process(candidate,target);
            if(!SameUntouchedResources(before.Other,after.Other))
                throw new InvalidDataException("An unrelated object or bundle entry changed. Installation cancelled.");
            if(raw is not null&&Hash(after.Raw)!=record.RawHash)
                throw new InvalidDataException("Original serialized texture was not restored exactly.");
            // Read the candidate using the same native decoder, including any restored streaming reference.
            var decoded=SharedBackgroundReader.InspectFile(candidate);
            using var expected=SafeImage.Load<Rgba32>(preparedPng??pngPath);
            using var actual=SafeImage.Load<Rgba32>(decoded.Png);
            if(decoded.Background!=target||expected.Width!=actual.Width||expected.Height!=actual.Height)
                throw new InvalidDataException("Candidate background identity differs.");
            for(int y=0;y<expected.Height;y++)
            for(int x=0;x<expected.Width;x++)
            {
                var a=expected[x,y];var b=actual[x,y];
                if(a.A!=b.A||(a.A!=0&&a!=b))throw new InvalidDataException("Candidate pixels differ from expected background.");
            }
            progress?.Report("Verifying shared file before installation…");
            if(Hash(live)!=originalHash)throw new IOException("Shared file changed; no replacement was installed.");
            var installedStamp=BackgroundFileStamp.Read(candidate);
            File.Move(candidate,live,true);
            return new SavedBackgroundPreview(installedStamp,decoded);
        }
        finally
        {
            if(File.Exists(candidate))File.Delete(candidate);
            if(stage is not null&&Directory.Exists(stage))Directory.Delete(stage,true);
        }
    }
}
