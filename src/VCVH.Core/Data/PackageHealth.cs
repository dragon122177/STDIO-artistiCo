using Microsoft.Data.Sqlite;
using VCVH.Core.Imaging;

namespace VCVH.Core.Data;

public static class PackageHealth
{
    public static void CheckRequiredFiles(string root)
    {
        foreach (var name in new[] { "database.db", "classdata.tpk", "locales/en-US.yaml" })
            if (!File.Exists(Path.Combine(root, name)))
                throw new FileNotFoundException($"Missing required resource: {name}. Extract the entire distribution.");
        foreach (var name in Enum.GetValues<CardFrameStyle>().Select(CardFrameTemplates.GetFileName).Distinct())
            if (!File.Exists(Path.Combine(root, "frames", name)))
                throw new FileNotFoundException($"Missing frame: {name}. Extract the entire distribution.");
    }

    public static (int Cards, int Frames) Check(string root)
    {
        CheckRequiredFiles(root);
        var classData = Path.Combine(root, "classdata.tpk");
        if (new FileInfo(classData).Length < 1024)
            throw new InvalidDataException("Unity class database is truncated.");
        var manager = new AssetsTools.NET.Extra.AssetsManager();
        try { manager.LoadClassPackage(classData); }
        finally { manager.UnloadAll(); }
        int frames = 0;
        foreach (var name in Enum.GetValues<CardFrameStyle>().Select(CardFrameTemplates.GetFileName).Distinct())
        {
            using var image = SafeImage.Load(Path.Combine(root, "frames", name));
            if (image.Width != 704 || image.Height != 1024)
                throw new InvalidDataException($"Invalid frame dimensions: {name}.");
            frames++;
        }
        if (frames != 34) throw new InvalidDataException($"Expected 34 frames; found {frames}.");
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder {
            DataSource = Path.Combine(root, "database.db"), Mode = SqliteOpenMode.ReadOnly, Pooling = false
        }.ToString());
        db.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT sqlite_version()";
        if(!Version.TryParse(Convert.ToString(cmd.ExecuteScalar()),out var sqlite)||sqlite<new Version(3,50,2))
            throw new InvalidDataException("Native SQLite is older than the required security fix.");
        cmd.CommandText = "PRAGMA quick_check";
        if (!string.Equals(Convert.ToString(cmd.ExecuteScalar()), "ok", StringComparison.Ordinal))
            throw new InvalidDataException("Catalog integrity check failed.");
        cmd.CommandText = "SELECT COUNT(*) FROM card";
        var cards = Convert.ToInt32(cmd.ExecuteScalar());
        if (cards < 1) throw new InvalidDataException("Card catalog is empty.");
        return (cards, frames);
    }
}
