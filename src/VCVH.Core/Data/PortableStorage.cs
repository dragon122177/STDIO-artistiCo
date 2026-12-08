namespace VCVH.Core.Data;

/// <summary>All application-owned temporary work is rooted beside the executable, never in an image folder.</summary>
public static class PortableStorage
{
    public static string TempDirectory
    {
        get
        {
            var path=Path.Combine(AppContext.BaseDirectory,"temp");
            Directory.CreateDirectory(path);
            return path;
        }
    }
}
