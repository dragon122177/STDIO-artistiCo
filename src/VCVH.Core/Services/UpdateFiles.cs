using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace VCVH.Core.Services;

public static class UpdateFiles
{
    public const string Exe = "VCVH-Studio-Art.exe";
    public const string Asset = "VCVH-Studio-Art-win-x64.zip";
    public const string WorkSlot = "current";
    // Legacy GUID slots remain valid for recovery and migration from older installers.
    public static bool IsWorkSlot(string name) => name == WorkSlot || Guid.TryParseExact(name, "N", out _);
    public const long Limit = 512L * 1024 * 1024;
    private static readonly HashSet<string> Runtime = new(StringComparer.OrdinalIgnoreCase)
    { Exe, "DirectML.dll", "classdata.tpk", "LICENSE", "THIRD_PARTY_NOTICES.txt", "DEPENDENCY_NOTICES.txt", "licenses/SAM_LICENSE.txt" };
    public sealed record Change(string Path, bool Existed, string OldHash, string NewHash);
    public sealed record Journal(string Work, Change[] Changes);

    public static bool Allowed(string name)
    {
        if (Runtime.Contains(name) || name.Equals("database.db", StringComparison.OrdinalIgnoreCase)) return true;
        var parts = name.Split('/');
        return parts.Length == 2 && parts[1].Length <= 100 && parts[1].Length >= 5 &&
            parts[1].All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.') &&
            ((parts[0] == "frames" && parts[1].EndsWith(".png", StringComparison.OrdinalIgnoreCase)) ||
             (parts[0] == "locales" && parts[1].EndsWith(".yaml", StringComparison.OrdinalIgnoreCase)));
    }

    public static string PathFor(string root, string name)
    {
        if (!Allowed(name)) throw new InvalidDataException("Unexpected package entry: " + name);
        var full = Path.GetFullPath(Path.Combine(root, name.Replace('/', Path.DirectorySeparatorChar)));
        var prefix = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Invalid destination.");
        for (string? p = full; p != null; p = Path.GetDirectoryName(p))
            if ((File.Exists(p) || Directory.Exists(p)) && (File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Update paths cannot use links or junctions.");
        return full;
    }

    public static string Hash(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    public static void Extract(string zip, string output, string hash)
    {
        if (new FileInfo(zip).Length > Limit || !Hash(zip).Equals(hash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Package hash or size mismatch.");
        using var archive = ZipFile.OpenRead(zip);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long expanded = 0;
        foreach (var entry in archive.Entries)
        {
            var name = entry.FullName.Replace('\\', '/');
            if (name is "frames/" or "locales/" or "licenses/") { if (entry.Length != 0) throw new InvalidDataException("Invalid directory."); continue; }
            if (!Allowed(name) || !names.Add(name) || names.Count > 150 || (expanded += entry.Length) > 2 * Limit ||
                ((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000)
                throw new InvalidDataException("Unexpected package contents: " + name);
            var path = PathFor(output, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var input = entry.Open();
            using var target = new FileStream(path, FileMode.CreateNew);
            var buffer = new byte[65536];
            long written = 0;
            int n;
            while ((n = input.Read(buffer, 0, buffer.Length)) > 0)
            {
                written += n;
                if (written > entry.Length) throw new InvalidDataException("Invalid entry length.");
                target.Write(buffer, 0, n);
            }
            if (written != entry.Length) throw new InvalidDataException("Truncated package entry.");
        }
        if (!names.Contains(Exe) || !names.Contains("DirectML.dll")) throw new InvalidDataException("Runtime missing.");
    }

    private static string JournalPath(string root) => Path.Combine(root, ".vcvh-update-journal.json");

    private static void CopyAtomic(string source, string destination)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        var temp = destination + ".new-" + Guid.NewGuid().ToString("N");
        try
        {
            File.Copy(source, temp);
            // Windows may briefly retain a handle after the old process exits,
            // or a scanner may hold the newly copied file. Never change ACLs
            // or disable protection: retry the atomic rename for a bounded time.
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    File.Move(temp, destination, true);
                    break;
                }
                catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException) && attempt < 12)
                {
                    Thread.Sleep(250);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new IOException($"Update could not replace '{destination}' from '{source}' (0x{ex.HResult:X8}): {ex.Message}", ex);
        }
        finally
        {
            // Cleanup must not hide the original failing path or invalidate rollback.
            try { if (File.Exists(temp)) File.Delete(temp); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    public static void Recover(string root)
    {
        var marker = JournalPath(root);
        if (!File.Exists(marker)) return;
        var journal = JsonSerializer.Deserialize<Journal>(File.ReadAllText(marker)) ?? throw new InvalidDataException("Invalid update journal.");
        if (!IsWorkSlot(journal.Work)) throw new InvalidDataException("Invalid update backup.");
        var backup = Path.Combine(root, ".vcvh-updates", journal.Work, "previous");
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in journal.Changes)
        {
            if (!seen.Add(c.Path)) throw new InvalidDataException("Duplicate journal entry.");
            var target = PathFor(root, c.Path);
            var current = File.Exists(target) ? Hash(target) : "";
            if (current != c.OldHash && current != c.NewHash) throw new IOException("File changed externally: " + c.Path);
            if (c.Existed && Hash(PathFor(backup, c.Path)) != c.OldHash) throw new IOException("Backup hash mismatch.");
        }
        foreach (var c in journal.Changes.Reverse())
        {
            var target = PathFor(root, c.Path);
            if (c.Existed && (!File.Exists(target) || Hash(target) != c.OldHash)) CopyAtomic(PathFor(backup, c.Path), target);
            else if (!c.Existed && File.Exists(target)) File.Delete(target);
        }
        File.Delete(marker);
    }

    // Called only after the installed application has successfully opened, with
    // the session lock held. Never touch an unfinished transaction or user data.
    // Older releases already write these health-check markers, so completed
    // staging folders from those releases can be reclaimed too.
    public static int CleanupCompletedUpdates(string root)
    {
        if (File.Exists(JournalPath(root)) || File.Exists(JournalPath(root) + ".tmp"))
            return 0;
        var updates = Path.Combine(Path.GetFullPath(root), ".vcvh-updates");
        if (!Directory.Exists(updates)) return 0;
        for (string? ancestor = updates; ancestor != null; ancestor = Path.GetDirectoryName(ancestor))
            if ((File.GetAttributes(ancestor) & FileAttributes.ReparsePoint) != 0)
                return 0;
        int count = 0;
        foreach (var folder in Directory.EnumerateDirectories(updates))
        {
            try
            {
                if (!IsWorkSlot(Path.GetFileName(folder)) || !IsPlainDirectory(folder))
                    continue;
                if (!CompletedUpdateFolder(folder)) continue;
                // Recheck the journal before removal. The caller owns the lock.
                if (File.Exists(JournalPath(root)) || File.Exists(JournalPath(root) + ".tmp")) break;
                Directory.Delete(folder, true);
                count++;
            }
            catch (IOException) { } // retry on a later normal startup; never block the editor
            catch (UnauthorizedAccessException) { }
        }
        return count;
    }

    // The normal app holds the exclusive installation lock. Never reuse a
    // populated slot unless its completed transaction was safely reclaimed.
    public static string ReserveWorkSlot(string root, bool retryInterruptedDownload = false)
    {
        if (File.Exists(JournalPath(root)) || File.Exists(JournalPath(root) + ".tmp"))
            throw new IOException("An update recovery is pending. No staging files were overwritten.");
        CleanupCompletedUpdates(root);
        var updates = Path.Combine(Path.GetFullPath(root), ".vcvh-updates");
        for (string? ancestor = updates; ancestor != null; ancestor = Path.GetDirectoryName(ancestor))
            if ((File.Exists(ancestor) || Directory.Exists(ancestor)) &&
                (File.GetAttributes(ancestor) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Update storage cannot use links or junctions.");
        var folder = Path.Combine(updates, WorkSlot);
        if (File.Exists(folder) || Directory.Exists(folder))
        {
            if(!retryInterruptedDownload || !CanArchiveDownload(folder))
                throw new IOException("The update workspace contains a previous attempt requiring review: " + folder);
            // Move the whole directory, never recursively delete unverified content.
            Directory.Move(folder,Path.Combine(updates,"interrupted-"+Guid.NewGuid().ToString("N")));
        }
        Directory.CreateDirectory(folder);
        return folder;
    }

    private static bool CanArchiveDownload(string folder)
    {
        if(!IsPlainDirectory(folder))return false;
        foreach(var path in Directory.EnumerateFileSystemEntries(folder))
        {
            string name=Path.GetFileName(path);
            if(name is "package.zip" or "candidate.txt")
            {if(!IsPlainFile(path))return false;}
            else if(name=="package")
            {if(!IsPlainDirectory(path)||!KnownUpdateContents(path))return false;}
            else return false; // ready, previous, installed marker or unknown: do not touch
        }
        return true;
    }

    private static bool IsPlainDirectory(string path) =>
        Directory.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0;

    private static bool IsPlainFile(string path) =>
        File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0;

    private static bool Passed(string path) =>
        IsPlainFile(path) && new FileInfo(path).Length <= 4096 &&
        File.ReadAllText(path).StartsWith("PASS:", StringComparison.Ordinal);

    private static bool CompletedUpdateFolder(string folder)
    {
        if (!Passed(Path.Combine(folder, "candidate.txt")) ||
            !Passed(Path.Combine(folder, "installed.txt"))) return false;
        string ready = Path.Combine(folder, "ready");
        if (!IsPlainFile(ready) || new FileInfo(ready).Length > 16 ||
            File.ReadAllText(ready) != "ready") return false;
        string package = Path.Combine(folder, "package");
        if (!IsPlainDirectory(package) || !IsPlainFile(Path.Combine(package, Exe))) return false;
        foreach (var path in Directory.EnumerateFileSystemEntries(folder))
        {
            string name = Path.GetFileName(path);
            if (name is "candidate.txt" or "installed.txt" or "ready")
            {
                if (!IsPlainFile(path)) return false;
            }
            else if (name is "package" or "previous")
            {
                if (!IsPlainDirectory(path) || !KnownUpdateContents(path)) return false;
            }
            else return false; // unknown files may be user/recovery data: leave entire folder
        }
        return true;
    }

    private static bool KnownUpdateContents(string directory)
    {
        // Package paths are limited to one subdirectory and a strict allowlist.
        foreach (var entry in Directory.EnumerateFileSystemEntries(directory))
        {
            if (IsPlainFile(entry))
            {
                if (!Allowed(Path.GetFileName(entry))) return false;
            }
            else if (IsPlainDirectory(entry))
            {
                string name = Path.GetFileName(entry);
                if (name is not ("frames" or "locales" or "licenses")) return false;
                foreach (var file in Directory.EnumerateFileSystemEntries(entry))
                    if (!IsPlainFile(file) || !Allowed(name + "/" + Path.GetFileName(file))) return false;
            }
            else return false;
        }
        return true;
    }

    // Requires an exclusive installation lock; leaves user resources and unknown files alone.
    public static void Apply(string root, string work, Action validate)
    {
        if (!IsWorkSlot(work)) throw new InvalidDataException("Invalid staging folder.");
        Recover(root);
        var folder = Path.Combine(root, ".vcvh-updates", work);
        var source = Path.Combine(folder, "package");
        var backup = Path.Combine(folder, "previous");
        var changes = new List<Change>();
        foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            var name = Path.GetRelativePath(source, file).Replace('\\', '/');
            var target = PathFor(root, name);
            var exists = File.Exists(target);
            if (exists && !Runtime.Contains(name)) continue;
            var old = exists ? Hash(target) : "";
            var next = Hash(PathFor(source, name));
            if (old == next) continue;
            if (exists) CopyAtomic(target, PathFor(backup, name));
            changes.Add(new(name, exists, old, next));
        }
        if (changes.Count == 0) { validate(); return; }
        var marker = JournalPath(root);
        var temp = marker + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(new Journal(work, changes.ToArray())));
        File.Move(temp, marker);
        try
        {
            foreach (var c in changes.OrderBy(c => c.Path == Exe ? 1 : 0))
            {
                var target = PathFor(root, c.Path);
                CopyAtomic(PathFor(source, c.Path), target);
                if (Hash(target) != c.NewHash) throw new IOException("Installed hash mismatch.");
            }
            validate();
            File.Delete(marker);
        }
        catch (Exception installError)
        {
            try { Recover(root); }
            catch (Exception rollbackError)
            {
                throw new IOException("Update and rollback failed. Preserve the update journal and previous runtime.",
                    new AggregateException(installError, rollbackError));
            }
            throw;
        }
    }
}
