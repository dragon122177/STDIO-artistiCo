using System.IO.Compression;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using VCVH.Core.Services;

namespace VCVH.Core.Tests;

public class VFramePackageTests
{
    [Fact]
    public void FinalOnlyRoundTripRejectsZipAndCorruption()
    {
        var root=Path.Combine(Path.GetTempPath(),"vframe-test-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root,"cards","42"));
        try
        {
            var png=Path.Combine(root,"cards","42","applied.png");
            using(var image=new Image<Rgba32>(704,1024))image.SaveAsPng(png);
            File.WriteAllText(Path.Combine(root,"cards","42","private-layer.txt"),"not exported");
            var manifest=new OverFrameBundleManifest();
            manifest.Cards.Add(new(){CardId=42,Name="Sample",Bundle="abcdef12",ArtId=123,OverframeBaseId=123,AppliedPng="cards/42/applied.png",HasEditLayer=true});
            var package=Path.Combine(root,"sample.vframe");
            VFramePackage.Write(package,manifest,root);
            var extracted=Path.Combine(root,"read");
            var read=VFramePackage.Read(package,extracted,new HashSet<int>{42});
            Assert.Single(read.Cards);
            Assert.False(read.Cards[0].HasEditLayer);
            Assert.Equal("Sample",read.Cards[0].Name);
            Assert.Equal(File.ReadAllBytes(png),File.ReadAllBytes(Path.Combine(extracted,"cards","42","applied.png")));
            Assert.Single(Directory.GetFiles(extracted,"*",SearchOption.AllDirectories));
            Assert.Throws<InvalidDataException>(()=>{using var zip=ZipFile.OpenRead(package);});
            var bytes=File.ReadAllBytes(package);bytes[^1]^=1;File.WriteAllBytes(package,bytes);
            Assert.Throws<InvalidDataException>(()=>VFramePackage.Read(package));
        }
        finally{Directory.Delete(root,true);}
    }
}
