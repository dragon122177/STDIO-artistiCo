using VCVH.Core.Data;
namespace VCVH.Core.Tests;
public class PortableStorageTests
{
    [Fact]
    public void ChildRuntimeAndTemporaryPathsStayInsideProgram()
    {
        string root=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var env=PortableStorage.ChildEnvironment(root);
            Assert.Equal(Path.Combine(root,"temp"),env["TEMP"]);
            Assert.Equal(env["TEMP"],env["TMP"]);
            Assert.Equal(Path.Combine(root,"cache","runtime"),env["DOTNET_BUNDLE_EXTRACT_BASE_DIR"]);
            Assert.All(env.Values,p=>Assert.True(Directory.Exists(p)));
        }
        finally{Directory.Delete(root,true);}
    }
    [Fact]
    public void LauncherIsLocalAndNeverOverwritesAnExistingFile()
    {
        string root=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            Assert.True(PortableStorage.EnsureLauncher(root));
            string path=Path.Combine(root,PortableStorage.LauncherName);
            var content=File.ReadAllText(path);
            Assert.Contains("DOTNET_BUNDLE_EXTRACT_BASE_DIR=%~dp0cache\\runtime",content);
            Assert.Contains("%~dp0VCVH-Studio-Art.exe",content);
            File.WriteAllText(path,"custom");
            Assert.False(PortableStorage.EnsureLauncher(root));
            Assert.Equal("custom",File.ReadAllText(path));
        }
        finally{Directory.Delete(root,true);}
    }
}
