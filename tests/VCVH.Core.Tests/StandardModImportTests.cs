using VCVH.Core.Services;
namespace VCVH.Core.Tests;
public class StandardModImportTests
{
    [Theory]
    [InlineData("0000/ab/abcdef12","abcdef12")]
    [InlineData("0000/AB/ABCDEF12","abcdef12")]
    [InlineData("0000/aa/abcdef12",null)]
    [InlineData("0000/../abcdef12",null)]
    [InlineData("0000/0000/ab/abcdef12",null)]
    [InlineData("/0000/ab/abcdef12",null)]
    [InlineData("0000/ab/abcdef12.exe",null)]
    [InlineData("0000\\ab\\abcdef12",null)]
    public void AcceptOnlyCanonicalBundlePaths(string path,string? code)=>Assert.Equal(code,StandardModImport.BundleCode(path));
}
