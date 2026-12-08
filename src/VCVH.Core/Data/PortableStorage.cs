namespace VCVH.Core.Data;

/// <summary>All application-owned working data lives beside the portable executable.</summary>
public static class PortableStorage
{
    public const string LauncherName="Start VCVH.cmd";
    public const string LauncherContents="@echo off\r\nsetlocal\r\nset \"DOTNET_BUNDLE_EXTRACT_BASE_DIR=%~dp0cache\\runtime\"\r\nset \"TEMP=%~dp0temp\"\r\nset \"TMP=%~dp0temp\"\r\nif not exist \"%TEMP%\" mkdir \"%TEMP%\"\r\nif not exist \"%DOTNET_BUNDLE_EXTRACT_BASE_DIR%\" mkdir \"%DOTNET_BUNDLE_EXTRACT_BASE_DIR%\"\r\nstart \"\" /D \"%~dp0.\" \"%~dp0VCVH-Studio-Art.exe\"\r\nendlocal\r\n";

    private static string LocalDirectory(string root,params string[] parts)
    {
        string path=Path.GetFullPath(root);
        foreach(var part in parts)
        {
            path=Path.Combine(path,part);
            if(Directory.Exists(path)&&(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
                throw new IOException("Portable storage cannot use redirected folders: "+path);
            Directory.CreateDirectory(path);
        }
        return path;
    }
    public static string TempDirectory => LocalDirectory(AppContext.BaseDirectory,"temp");

    public static IReadOnlyDictionary<string,string> ChildEnvironment(string root)
    {
        string temp=LocalDirectory(root,"temp"),runtime=LocalDirectory(root,"cache","runtime");
        return new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase)
        {
            ["TEMP"]=temp,["TMP"]=temp,["DOTNET_BUNDLE_EXTRACT_BASE_DIR"]=runtime
        };
    }

    // Process scope only. The current .NET host may already have extracted native
    // libraries before managed startup; the launcher sets these before the host runs.
    public static void InitializeProcess(string root)
    {
        foreach(var pair in ChildEnvironment(root))
            Environment.SetEnvironmentVariable(pair.Key,pair.Value,EnvironmentVariableTarget.Process);
    }

    public static bool EnsureLauncher(string root)
    {
        string path=Path.Combine(root,LauncherName);
        if(File.Exists(path)||Directory.Exists(path))return false;
        try
        {
            using var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
            using var writer=new StreamWriter(stream,System.Text.Encoding.ASCII);
            writer.Write(LauncherContents);
            return true;
        }
        catch(IOException) when(File.Exists(path)){return false;}
    }
}
