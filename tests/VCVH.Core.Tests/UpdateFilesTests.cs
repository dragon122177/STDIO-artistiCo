using VCVH.Core.Services;

namespace VCVH.Core.Tests;

public sealed class UpdateFilesTests
{
    [Theory]
    [InlineData("../user.db")]
    [InlineData("user.db")]
    [InlineData("backups/old.png")]
    [InlineData("frames/../user.db")]
    [InlineData("frames/a.png:stream")]
    public void DeniesUnexpectedPaths(string name) => Assert.False(UpdateFiles.Allowed(name));

    [Fact]
    public void FailedValidationRollsBackAndPreservesUserFiles()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var work = Guid.NewGuid().ToString("N");
        var source = Path.Combine(root, ".vcvh-updates", work, "package");
        Directory.CreateDirectory(source);
        try
        {
            File.WriteAllText(Path.Combine(root, UpdateFiles.Exe), "old");
            File.WriteAllText(Path.Combine(root, "database.db"), "local catalog");
            File.WriteAllText(Path.Combine(root, "user.db"), "local user");
            File.WriteAllText(Path.Combine(source, UpdateFiles.Exe), "new");
            File.WriteAllText(Path.Combine(source, "database.db"), "remote catalog");
            Assert.Throws<InvalidOperationException>(() => UpdateFiles.Apply(root, work, () => throw new InvalidOperationException()));
            Assert.Equal("old", File.ReadAllText(Path.Combine(root, UpdateFiles.Exe)));
            Assert.Equal("local catalog", File.ReadAllText(Path.Combine(root, "database.db")));
            Assert.Equal("local user", File.ReadAllText(Path.Combine(root, "user.db")));
            Assert.False(File.Exists(Path.Combine(root, ".vcvh-update-journal.json")));
        }
        finally { Directory.Delete(root, true); }
    }
}
