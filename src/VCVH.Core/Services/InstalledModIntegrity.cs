using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using VCVH.Core.Game;

namespace VCVH.Core.Services;

/// <summary>Installation-scoped, local-only history of explicitly applied standard mods.
/// Full hashes establish byte identity, not who changed a resource.</summary>
public sealed class InstalledModIntegrity
{
    public sealed record Applied(string Category, string Id, string Label, string Bundle,
        string InstalledHash, string BeforeHash, string? BackupHash, string Source);
    public sealed record Entry(string Category, string Id, string Label, string Bundle,
        string InstalledHash, string? RestoreHash, string Source, string Disposition);
    public sealed record Row(string Category, string Id, string Label, string Status, int Bundles)
    {
        public string Display => $"{Category} | {Label} ({Id}) | {Status} | {Bundles} bundle(s)";
    }
    public sealed record Report(Row[] Rows, int LegacyBackups);
    public sealed record State(List<Entry> Active, List<Entry> History);
    private readonly string _player;
    private readonly string _root;
    private readonly bool _accessory;
    private readonly string _folder;
    private readonly string _file;
    private static readonly object Gate = new();

    public InstalledModIntegrity(string player, string backupRoot, bool accessory = false)
    {
        _player = Path.GetFullPath(player);
        _root = Path.GetFullPath(backupRoot);
        _accessory = accessory;
        _folder = Path.Combine(_root, "installed-mods", AccessoryEditService.InstallationKey(_player));
        _file = Path.Combine(_folder, "integrity.json");
    }
    public string SavedFolder => _folder;
    public static string Hash(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }
    private static bool BundleOk(string value) => value is not null && Regex.IsMatch(value, @"\A[0-9a-fA-F]{8}\z");
    private static bool HashOk(string? value) => value is not null && Regex.IsMatch(value, @"\A[0-9A-F]{64}\z");
    private static void ValidateEntry(Entry item)
    {
        if (!BundleOk(item.Bundle) || !HashOk(item.InstalledHash) ||
            (item.RestoreHash is not null && !HashOk(item.RestoreHash)) ||
            string.IsNullOrWhiteSpace(item.Category) || string.IsNullOrWhiteSpace(item.Id))
            throw new InvalidDataException("Invalid installed-mod history. Preserve it for recovery.");
    }
    private State Read()
    {
        if (!File.Exists(_file)) return new(new(), new());
        var state = JsonSerializer.Deserialize<State>(File.ReadAllText(_file))
            ?? throw new InvalidDataException("Empty installed-mod history.");
        if (state.Active is null || state.History is null) throw new InvalidDataException("Invalid installed-mod history.");
        foreach (var entry in state.Active.Concat(state.History)) ValidateEntry(entry);
        if (state.Active.Select(e => e.Bundle).Distinct(StringComparer.OrdinalIgnoreCase).Count() != state.Active.Count)
            throw new InvalidDataException("Duplicate installed-mod bundle.");
        return state;
    }
    private void Write(State state)
    {
        Directory.CreateDirectory(_folder);
        string temp = _file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(state, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temp, _file, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    private string SaveSource(string source)
    {
        string digest = Hash(source);
        string ext = Path.GetExtension(source).ToLowerInvariant();
        if (!Regex.IsMatch(ext, @"\A\.[a-z0-9]{1,8}\z")) ext = ".image";
        string rel = Path.Combine("sources", digest + ext);
        string destination = Path.Combine(_folder, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        if (!File.Exists(destination))
        {
            string temp = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.Copy(source, temp);
                if (Hash(temp) != digest) throw new IOException("Source changed while saving.");
                File.Move(temp, destination, true);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        if (Hash(destination) != digest) throw new IOException("Saved source failed verification.");
        return rel;
    }
    // Keep active sources and only the most recent archived source for each
    // bundle that is no longer active. Keep the original bundle backups intact.
    // An archived entry still blocks restoration of obsolete game resources.
    private static State Compact(State state)
    {
        var seen=state.Active.Select(e=>e.Bundle).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var latest=new List<Entry>();
        foreach(var entry in state.History.AsEnumerable().Reverse())
            if(seen.Add(entry.Bundle))latest.Add(entry);
        latest.Reverse();
        return new(state.Active,latest);
    }

    // Only delete verified, content-addressed copies explicitly referenced by the
    // old index and not referenced by any surviving entry. No arbitrary folder
    // cleaning, no game writes and no removal of recovery or user files.
    private int DeleteRetiredSources(IEnumerable<Entry> retired,State kept)
    {
        var used=kept.Active.Concat(kept.History).Select(e=>e.Source)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        int removed=0;
        foreach(string relative in retired.Select(e=>e.Source).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if(string.IsNullOrWhiteSpace(relative)||used.Contains(relative))continue;
            try
            {
                string name=Path.GetFileName(relative);
                if(!string.Equals(relative,Path.Combine("sources",name),StringComparison.OrdinalIgnoreCase)||
                    !Regex.IsMatch(name,@"\A[0-9A-F]{64}\.[a-z0-9]{1,8}\z"))continue;
                string path=Path.Combine(_folder,"sources",name);
                if(!File.Exists(path))continue;
                bool safe=true;
                for(string? current=path;current is not null;current=Path.GetDirectoryName(current))
                    if((File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0){safe=false;break;}
                if(!safe||Hash(path)!=Path.GetFileNameWithoutExtension(name))continue;
                File.Delete(path);removed++;
            }
            catch(IOException){}
            catch(UnauthorizedAccessException){}
        }
        return removed;
    }
    private int CompactAndWrite(State state)
    {
        var compact=Compact(state);
        // The index must commit first. Failure cannot delete any referenced image.
        Write(compact);
        return DeleteRetiredSources(state.History,compact);
    }
    public int CompactSavedSources()
    {
        lock(Gate)
        {
            if(!File.Exists(_file))return 0;
            var state=Read();
            var compact=Compact(state);
            if(compact.History.Count==state.History.Count)return 0;
            return CompactAndWrite(state);
        }
    }

    private string LiveHash(string bundle) => Hash(BundlePathResolver.ResolveExistingBundlePath(_player, bundle));

    public void RecordBatch(IEnumerable<Applied> applied)
    {
        lock (Gate)
        {
            var state = Read();
            var batch = applied.ToArray();
            if (batch.Length == 0 || batch.Select(a => a.Bundle).Distinct(StringComparer.OrdinalIgnoreCase).Count() != batch.Length)
                throw new InvalidDataException("Invalid mod tracking batch.");
            foreach (var a in batch)
            {
                if (!BundleOk(a.Bundle) || !HashOk(a.InstalledHash) || !HashOk(a.BeforeHash) ||
                    LiveHash(a.Bundle) != a.InstalledHash)
                    throw new IOException("Installed resource changed before tracking.");
                var previous = state.Active.FirstOrDefault(e => e.Bundle.Equals(a.Bundle, StringComparison.OrdinalIgnoreCase));
                // Never treat an old backup as a current restore point merely because it exists.
                string? restoreHash = a.BackupHash == a.BeforeHash ? a.BackupHash :
                    previous is not null && previous.InstalledHash == a.BeforeHash &&
                    previous.RestoreHash == a.BackupHash ? a.BackupHash : null;
                var entry = new Entry(a.Category, a.Id, a.Label, a.Bundle, a.InstalledHash,
                    restoreHash, SaveSource(a.Source), "Active");
                ValidateEntry(entry);
                if (previous is not null)
                {
                    state.Active.Remove(previous);
                    state.History.Add(previous with { Disposition = "Superseded" });
                }
                state.Active.Add(entry);
            }
            CompactAndWrite(state);
        }
    }

    // Existing untracked backups remain legacy; no claim is made about their provenance.
    // Once tracked, changed/unlinked resources and stale restore points are blocked.
    public void AssertRestoreAllowed(string bundle, string backup)
    {
        lock (Gate)
        {
            var state = Read();
            var entry = state.Active.FirstOrDefault(e => e.Bundle.Equals(bundle, StringComparison.OrdinalIgnoreCase));
            if (entry is null)
            {
                if (state.History.Any(e => e.Bundle.Equals(bundle, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException("This record is archived or restored. Do not restore an old backup onto current resources.");
                return;
            }
            if (entry.RestoreHash is null || !File.Exists(backup) || Hash(backup) != entry.RestoreHash ||
                LiveHash(bundle) != entry.InstalledHash)
                throw new InvalidOperationException("Installed resource or original backup changed. Restore blocked; check mod integrity.");
        }
    }

    public void MarkRestored(IEnumerable<string> bundles)
    {
        lock (Gate)
        {
            var state = Read();
            var ids = bundles.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var selected = state.Active.Where(e => ids.Contains(e.Bundle)).ToArray();
            if (selected.Length == 0) return;
            foreach (var e in selected)
            {
                state.Active.Remove(e);
                state.History.Add(e with { Disposition = "Restored" });
            }
            CompactAndWrite(state);
        }
    }

    private string Check(Entry entry)
    {
        try { return LiveHash(entry.Bundle) == entry.InstalledHash ? "Installed" : "Changed"; }
        catch (FileNotFoundException) { return "Missing"; }
        catch (DirectoryNotFoundException) { return "Missing"; }
        catch (IOException) { return "Unverified"; }
        catch (UnauthorizedAccessException) { return "Unverified"; }
    }
    private string GroupStatus(Entry[] entries)
    {
        var states = entries.Select(Check).ToArray();
        if (states.Any(s => s == "Unverified")) return "Unverified";
        if (states.All(s => s == "Installed")) return "Installed";
        if (states.Any(s => s == "Installed")) return "Partial conflict";
        if (states.All(s => s == "Missing")) return "Missing";
        if (states.All(s => s == "Changed")) return "Changed";
        return "Changed / missing";
    }

    public Report Scan()
    {
        lock (Gate)
        {
            var state = Read();
            var rows = state.Active.GroupBy(e => (e.Category, e.Id))
                .Select(g => new Row(g.Key.Category, g.Key.Id, g.First().Label, GroupStatus(g.ToArray()), g.Count()))
                .Concat(state.History.GroupBy(e => (e.Category, e.Id)).Where(g =>
                    !state.Active.Any(e => e.Category == g.Key.Category && e.Id == g.Key.Id))
                    .Select(g => new Row(g.Key.Category, g.Key.Id, g.Last().Label, "Archived", g.Select(e => e.Bundle).Distinct().Count())))
                .OrderBy(r => r.Category).ThenBy(r => r.Id).ToArray();
            var known = state.Active.Concat(state.History).Select(e => e.Bundle).ToHashSet(StringComparer.OrdinalIgnoreCase);
            string backups = _accessory ? Path.Combine(_root, AccessoryEditService.InstallationKey(_player)) :
                Path.Combine(_root, "bundles", "cards");
            // Card backups predate installation scoping and may also include OF; report only
            // an unverified inventory count, never infer installed status from a backup.
            int legacy = Directory.Exists(backups) ? Directory.EnumerateFiles(backups)
                .Select(p => _accessory ? Path.GetFileNameWithoutExtension(p) : Path.GetFileName(p))
                .Where(BundleOk).Distinct(StringComparer.OrdinalIgnoreCase).Count(b => !known.Contains(b)) : 0;
            return new(rows, legacy);
        }
    }

    public void Unlink(string category, string id)
    {
        lock (Gate)
        {
            var state = Read();
            var selected = state.Active.Where(e => e.Category == category && e.Id == id).ToArray();
            if (selected.Length == 0 || GroupStatus(selected) is not ("Changed" or "Missing" or "Changed / missing"))
                throw new InvalidOperationException("Only fully displaced tracked mods can be unlinked. Active, partial or unverified resources are blocked.");
            foreach (var e in selected)
            {
                state.Active.Remove(e);
                state.History.Add(e with { Disposition = "Unlinked" });
            }
            CompactAndWrite(state);
        }
    }
}
