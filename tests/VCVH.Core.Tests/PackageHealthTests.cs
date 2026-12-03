using VCVH.Core.Data;

namespace VCVH.Core.Tests;

public sealed class PackageHealthTests
{
    [Fact]
    public void MissingResourcesProduceExplicitError()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var error = Assert.Throws<FileNotFoundException>(() => PackageHealth.CheckRequiredFiles(root));
            Assert.Contains("database.db", error.Message);
            Assert.False(File.Exists(Path.Combine(root, "user.db")));
        }
        finally { Directory.Delete(root, true); }
    }
}
