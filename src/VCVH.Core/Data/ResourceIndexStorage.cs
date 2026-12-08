using System.Text.Json;

namespace VCVH.Core.Data;

/// <summary>Reads the portable index first. Exact-schema legacy indexes are read-only
/// fallbacks after the storage relocation; all writes remain in the program directory.</summary>
public static class ResourceIndexStorage
{
    public static Dictionary<string,T>? Load<T>(string path) where T:class
    {
        var current=Read<T>(path);
        if(current is not null)return current;
        string? legacy=LegacyPath(path,AppContext.BaseDirectory,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"VCVH"));
        return legacy is null?null:Read<T>(legacy);
    }
    public static string? LegacyPath(string path,string programRoot,string legacyRoot)
    {
        string relative=Path.GetRelativePath(Path.Combine(programRoot,"cache"),Path.GetFullPath(path));
        var parts=relative.Split(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
        if(parts.Length!=2)return null;
        string prefix=parts[0] switch
        {
            "CardCatalogCache"=>"v1-",
            "AccessoryCache"=>"v4-",
            "WallpaperCache"=>"v1-",
            _=>""
        };
        if(prefix.Length==0||!parts[1].StartsWith(prefix,StringComparison.Ordinal)||
            !parts[1].EndsWith(".json",StringComparison.OrdinalIgnoreCase))return null;
        return Path.Combine(legacyRoot,parts[0],parts[1]);
    }
    private static Dictionary<string,T>? Read<T>(string path) where T:class
    {
        try
        {
            if(!File.Exists(path))return null;
            using var stream=File.OpenRead(path);
            if(stream.Length>256L*1024*1024)return null;
            var rows=JsonSerializer.Deserialize<Dictionary<string,T>>(stream);
            if(rows is null)return null;
            // Null individual entries are unknown, not proof that the whole index is unusable.
            return rows.Where(x=>x.Value is not null).ToDictionary(x=>x.Key,x=>x.Value,StringComparer.OrdinalIgnoreCase);
        }
        catch(IOException){}catch(JsonException){}catch(UnauthorizedAccessException){}
        return null;
    }
}
