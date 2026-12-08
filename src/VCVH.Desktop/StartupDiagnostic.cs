using System.IO;

namespace VCVH.Desktop;

internal static class StartupDiagnostic
{
    internal static string Save(Exception exception)
    {
        try
        {
            var root = Path.Combine(AppContext.BaseDirectory, "logs");
            Directory.CreateDirectory(root);
            var path = Path.Combine(root, "startup-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + ".log");
            File.WriteAllText(path, DateTimeOffset.UtcNow + "\n" + exception);
            return "Diagnostic: " + path;
        }
        catch { return "Could not save the local diagnostic log."; }
    }
}
