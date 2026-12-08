using VCVH.Core.Data;
namespace VCVH.Core.Tests;
public class StorageInventoryTests
{
    [Fact]
    public void CountsLocalFilesAndOnlyTopLevelExpiredPreviews()
    {
        string root=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string temp=Directory.CreateDirectory(Path.Combine(root,"temp")).FullName;
            string nested=Directory.CreateDirectory(Path.Combine(temp,"nested")).FullName;
            string projects=Directory.CreateDirectory(Path.Combine(root,"projects")).FullName;
            string old=Path.Combine(temp,"vcvh-accessory-"+Guid.NewGuid().ToString("N")+".png");
            File.WriteAllBytes(old,new byte[12]);File.SetLastWriteTimeUtc(old,DateTime.UtcNow.AddDays(-8));
            string nestedOld=Path.Combine(nested,"floowan-preview-"+Guid.NewGuid().ToString("N")+".png");
            File.WriteAllBytes(nestedOld,new byte[9]);File.SetLastWriteTimeUtc(nestedOld,DateTime.UtcNow.AddDays(-8));
            File.WriteAllBytes(Path.Combine(projects,"drawing.png"),new byte[21]);
            File.WriteAllBytes(Path.Combine(root,"user.db"),new byte[10]);
            var result=StorageInventory.Scan(root,DateTime.UtcNow);
            Assert.Equal(52L,result.TotalBytes);Assert.Equal(4L,result.TotalFiles);
            Assert.Equal(12L,result.ExpiredBytes);Assert.Equal(1L,result.ExpiredFiles);
            Assert.Equal(21L,Assert.Single(result.Folders.Where(x=>x.Name=="temp")).Bytes);
            Assert.True(File.Exists(old));Assert.True(File.Exists(nestedOld));
            Assert.Contains(result.Folders,x=>x.Name=="projects"&&x.Policy.Contains("Protected"));
        }
        finally{Directory.Delete(root,true);}
    }
    [Fact]
    public void RespectsCancellationWithoutWritingFiles()
    {
        string root=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        try
        {
            File.WriteAllText(Path.Combine(root,"user.db"),"keep");
            Assert.Throws<OperationCanceledException>(()=>StorageInventory.Scan(root,DateTime.UtcNow,new CancellationToken(true)));
            Assert.Equal("keep",File.ReadAllText(Path.Combine(root,"user.db")));
        }
        finally{Directory.Delete(root,true);}
    }
}
