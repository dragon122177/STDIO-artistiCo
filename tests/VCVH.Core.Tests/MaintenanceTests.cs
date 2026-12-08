using VCVH.Core.Data;
using Microsoft.Data.Sqlite;
namespace VCVH.Core.Tests;
public class MaintenanceTests
{
    [Fact]
    public void NativeSqliteHasRequiredSecurityFix()
    {
        using var db=new SqliteConnection("Data Source=:memory:");db.Open();
        using var cmd=db.CreateCommand();cmd.CommandText="SELECT sqlite_version()";
        Assert.True(Version.TryParse(Convert.ToString(cmd.ExecuteScalar()),out var version));
        Assert.True(version>=new Version(3,50,2));
    }
    [Fact]
    public void CleanupOnlyDeletesExpiredKnownPreviews()
    {
        string root=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        try
        {
            string Put(string name,bool old=true){string p=Path.Combine(root,name);File.WriteAllText(p,"data");if(old)File.SetLastWriteTimeUtc(p,DateTime.UtcNow.AddDays(-8));return p;}
            string old=Put("vcvh-accessory-"+Guid.NewGuid().ToString("N")+".png"),fresh=Put("floowan-preview-"+Guid.NewGuid().ToString("N")+".png",false);
            string rollback=Put("vcvh-apply-"+Guid.NewGuid().ToString("N")+".bundle"),unknown=Put("drawing.png");
            Assert.Equal(1,TemporaryPreviewCleanup.Clean(root,DateTime.UtcNow).Files);
            Assert.False(File.Exists(old));Assert.True(File.Exists(fresh));Assert.True(File.Exists(rollback));Assert.True(File.Exists(unknown));
        }
        finally{Directory.Delete(root,true);}
    }
    [Fact]
    public void FailedRecoveryWritePreservesPreviousAndDoesNotTouchUnknownFiles()
    {
        string root=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        try
        {
            string[] names={"deckcase_project.json","Front.png"};
            string first=RecoverySnapshots.Save(root,names,p=>File.WriteAllText(Path.Combine(p,names[0]),"first"));
            Assert.Throws<IOException>(()=>RecoverySnapshots.Save(root,names,p=>throw new IOException("disk error")));
            Assert.Equal("first",File.ReadAllText(Path.Combine(first,names[0])));
            File.WriteAllText(Path.Combine(first,"unknown.txt"),"preserve");
            RecoverySnapshots.Prune(root,names,0);
            Assert.True(File.Exists(Path.Combine(first,"unknown.txt")));
        }
        finally{Directory.Delete(root,true);}
    }
    [Fact]
    public void NullIndexRecordDoesNotInvalidateOtherEntries()
    {
        string root=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        try
        {
            string path=Path.Combine(root,"index.json");
            File.WriteAllText(path,"{\"bad\":null,\"good\":{\"Length\":1,\"Modified\":2,\"ArtIds\":[]}}");
            var rows=CardBundleIndex.Load(path);
            Assert.Single(rows);Assert.True(CardBundleIndex.Matches(rows["good"],1,2));
        }
        finally{Directory.Delete(root,true);}
    }
}
