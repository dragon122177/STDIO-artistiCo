using VCVH.Core.Game;
using VCVH.Core.Services;

namespace VCVH.Core.Tests;

public class InstalledModIntegrityTests
{
    [Fact]
    public void DetectsPartialAndArchivesOnlyFullyDisplacedWithoutGameWrites()
    {
        string root=Path.Combine(Path.GetTempPath(),"vcvh-integrity-"+Guid.NewGuid().ToString("N"));
        string player=Path.Combine(root,"LocalData","123");
        string backup=Path.Combine(root,"backup");
        try
        {
            string a=BundlePathResolver.GetLocalDataBundlePath(player,"12345678");
            string b=BundlePathResolver.GetLocalDataBundlePath(player,"23456789");
            Directory.CreateDirectory(Path.GetDirectoryName(a)!);
            Directory.CreateDirectory(Path.GetDirectoryName(b)!);
            File.WriteAllText(a,"original-a"); File.WriteAllText(b,"original-b");
            string beforeA=InstalledModIntegrity.Hash(a), beforeB=InstalledModIntegrity.Hash(b);
            File.WriteAllText(a,"mod-a"); File.WriteAllText(b,"mod-b");
            string image=Path.Combine(root,"source.png"); File.WriteAllText(image,"source");
            var registry=new InstalledModIntegrity(player,backup,true);
            registry.RecordBatch(new[]{
                new InstalledModIntegrity.Applied("Profile icon","1","icon","12345678",InstalledModIntegrity.Hash(a),beforeA,beforeA,image),
                new InstalledModIntegrity.Applied("Profile icon","1","icon","23456789",InstalledModIntegrity.Hash(b),beforeB,beforeB,image)
            });
            Assert.Equal("Installed",Assert.Single(registry.Scan().Rows).Status);
            Assert.Throws<InvalidOperationException>(()=>registry.Unlink("Profile icon","1"));
            File.WriteAllText(a,"patch-a");
            Assert.Equal("Partial conflict",Assert.Single(registry.Scan().Rows).Status);
            Assert.Throws<InvalidOperationException>(()=>registry.Unlink("Profile icon","1"));
            File.WriteAllText(b,"patch-b");
            Assert.Equal("Changed",Assert.Single(registry.Scan().Rows).Status);
            registry.Unlink("Profile icon","1");
            Assert.Equal("Archived",Assert.Single(registry.Scan().Rows).Status);
            Assert.Equal("patch-a",File.ReadAllText(a));
            Assert.Equal("patch-b",File.ReadAllText(b));
            Assert.Single(Directory.GetFiles(Path.Combine(registry.SavedFolder,"sources")));
            Assert.Throws<InvalidOperationException>(()=>registry.AssertRestoreAllowed("12345678",image));
        }
        finally { if(Directory.Exists(root)) Directory.Delete(root,true); }
    }
}
