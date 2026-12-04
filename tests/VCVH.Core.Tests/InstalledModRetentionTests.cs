using System.Text.Json;
using VCVH.Core.Game;
using VCVH.Core.Services;

namespace VCVH.Core.Tests;

public class InstalledModRetentionTests
{
    [Fact]
    public void ReplacementsKeepLatestSourceAndRetainSharedReferences()
    {
        string root=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        string player=Path.Combine(root,"LocalData","123");
        try
        {
            var registry=new InstalledModIntegrity(player,Path.Combine(root,"backups"),true);
            string a=BundlePathResolver.GetLocalDataBundlePath(player,"12345678");
            string b=BundlePathResolver.GetLocalDataBundlePath(player,"23456789");
            Directory.CreateDirectory(Path.GetDirectoryName(a)!);
            Directory.CreateDirectory(Path.GetDirectoryName(b)!);
            File.WriteAllText(a,"original-a");File.WriteAllText(b,"original-b");
            string original=InstalledModIntegrity.Hash(a);
            string old=Path.Combine(root,"old.png"),latest=Path.Combine(root,"latest.png");
            File.WriteAllText(old,"old design");File.WriteAllText(latest,"latest design");
            void Apply(string file,string id,string source)
            {
                var before=InstalledModIntegrity.Hash(file);
                File.WriteAllText(file,File.ReadAllText(source));
                registry.RecordBatch(new[]{new InstalledModIntegrity.Applied("Card case","1","case",id,
                    InstalledModIntegrity.Hash(file),before,original,source)});
            }
            Apply(a,"12345678",old);Apply(b,"23456789",old);
            string sources=Path.Combine(registry.SavedFolder,"sources");
            Assert.Single(Directory.GetFiles(sources));
            Apply(a,"12345678",latest);
            Assert.Equal(2,Directory.GetFiles(sources).Length);
            Apply(b,"23456789",latest);
            Assert.Single(Directory.GetFiles(sources));
            Assert.True(File.Exists(old));Assert.True(File.Exists(latest));
            registry.MarkRestored(new[]{"12345678","23456789"});
            Assert.Single(Directory.GetFiles(sources));
            Assert.Throws<InvalidOperationException>(()=>registry.AssertRestoreAllowed("12345678",old));
        }
        finally{if(Directory.Exists(root))Directory.Delete(root,true);}
    }

    [Fact]
    public void ExplicitCompactionOnlyDeletesKnownSupersededCopies()
    {
        string root=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        try
        {
            var registry=new InstalledModIntegrity(Path.Combine(root,"player"),Path.Combine(root,"backups"),true);
            string sources=Path.Combine(registry.SavedFolder,"sources");Directory.CreateDirectory(sources);
            string Make(string content)
            {
                string temp=Path.Combine(root,Guid.NewGuid().ToString("N")+".png");
                File.WriteAllText(temp,content);
                string name=InstalledModIntegrity.Hash(temp)+".png";
                File.Move(temp,Path.Combine(sources,name));return Path.Combine("sources",name);
            }
            string stale=Make("old"),current=Make("current"),unknown=Make("unknown");
            string hash=new string('A',64);
            var old=new InstalledModIntegrity.Entry("Card case","1","case","12345678",hash,null,stale,"Superseded");
            var active=old with { Source=current,Disposition="Active" };
            string index=Path.Combine(registry.SavedFolder,"integrity.json");
            File.WriteAllText(index,JsonSerializer.Serialize(new InstalledModIntegrity.State(new(){active},new(){old})));
            Assert.Equal(1,registry.CompactSavedSources());
            Assert.False(File.Exists(Path.Combine(registry.SavedFolder,stale)));
            Assert.True(File.Exists(Path.Combine(registry.SavedFolder,current)));
            Assert.True(File.Exists(Path.Combine(registry.SavedFolder,unknown)));
            Assert.Equal(0,registry.CompactSavedSources());
        }
        finally{if(Directory.Exists(root))Directory.Delete(root,true);}
    }
}
