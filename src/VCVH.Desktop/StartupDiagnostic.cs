using System.IO;

namespace VCVH.Desktop;

internal static class StartupDiagnostic
{
    internal static string Save(Exception exception,string category="startup")
    {
        try
        {
            var root = Path.Combine(AppContext.BaseDirectory, "logs");
            Directory.CreateDirectory(root);
            var path = Path.Combine(root, category + "-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N")[..8] + ".log");
            File.WriteAllText(path, DateTimeOffset.UtcNow + "\n" + exception);
            return "Diagnostic: " + path;
        }
        catch { return "Could not save the local diagnostic log."; }
    }
}
