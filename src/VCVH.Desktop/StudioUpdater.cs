using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using VCVH.Core.Services;
using VCVH.Core.Data;

namespace VCVH.Desktop;

internal static class StudioUpdater
{
    private const string Repo = "dragon122177/STDIO-artistiCo";
    internal sealed record Candidate(Version Version, Uri Url, string Hash, long Size);
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromMinutes(10) };
    static StudioUpdater() => Client.DefaultRequestHeaders.UserAgent.ParseAdd("VCVH-Studio-Art/1.0");
    internal static Version Current => Version.Parse(Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0]);

    internal static FileStream Lock(string root) => new(Path.Combine(root, ".vcvh-session.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

    // On startup an interrupted installation is detected, not silently applied while its executable is running.
    internal static void Recover(string root)
    {
        if (File.Exists(Path.Combine(root, ".vcvh-update-journal.json")) || File.Exists(Path.Combine(root, ".vcvh-update-journal.json.tmp")))
            throw new IOException("An installation transaction was interrupted. Do not delete its journal or previous folder. Close Studio and restore the verified previous runtime or contact support. Transaction data: "+Path.Combine(root,".vcvh-updates"));
    }

    internal static async Task<Candidate?> Find()
    {
        using var response = await Client.GetAsync("https://api.github.com/repos/" + Repo + "/releases?per_page=100");
        response.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Candidate? best = null;
        foreach (var release in doc.RootElement.EnumerateArray())
        {
            if (release.GetProperty("draft").GetBoolean() || release.GetProperty("prerelease").GetBoolean()) continue;
            var tag = release.GetProperty("tag_name").GetString() ?? "";
            if (!tag.StartsWith("native-v") || !Version.TryParse(tag[8..], out var version) || version <= Current ||
                (best != null && version <= best.Version)) continue;
            foreach (var asset in release.GetProperty("assets").EnumerateArray())
            {
                if (asset.GetProperty("name").GetString() != UpdateFiles.Asset || !asset.TryGetProperty("digest", out var d)) continue;
                var hash = d.GetString() ?? "";
                var url = asset.GetProperty("browser_download_url").GetString() ?? "";
                var size = asset.GetProperty("size").GetInt64();
                if (!hash.StartsWith("sha256:") || hash.Length != 71 || !hash[7..].All(Uri.IsHexDigit) ||
                    size <= 0 || size > UpdateFiles.Limit ||
                    url != $"https://github.com/{Repo}/releases/download/{tag}/{UpdateFiles.Asset}") continue;
                best = new(version, new Uri(url), hash[7..], size);
            }
        }
        return best;
    }

    internal static async Task<string> Stage(Candidate candidate, IProgress<int> progress)
    {
        var id = UpdateFiles.WorkSlot;
        var folder = UpdateFiles.ReserveWorkSlot(AppContext.BaseDirectory,retryInterruptedDownload:true);
        var zip = Path.Combine(folder, "package.zip");
        var stage = Path.Combine(folder, "package");
        try
        {
            using var response = await Client.GetAsync(candidate.Url, HttpCompletionOption.ResponseHeadersRead);
            response.EnsureSuccessStatusCode();
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(10));
            await using (var input = await response.Content.ReadAsStreamAsync(timeout.Token))
            await using (var output = new FileStream(zip, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
            {
                var buffer = new byte[65536]; long total = 0; int n;
                while ((n = await input.ReadAsync(buffer, timeout.Token)) != 0)
                {
                    total += n;
                    if (total > candidate.Size) throw new InvalidDataException("Unexpected download size.");
                    await output.WriteAsync(buffer.AsMemory(0, n), timeout.Token);
                    progress.Report((int)(100 * total / candidate.Size));
                }
                if (total != candidate.Size) throw new InvalidDataException("Incomplete download.");
            }
            await Task.Run(() =>
            {
                UpdateFiles.Extract(zip, stage, candidate.Hash);
                Check(stage, Path.Combine(folder, "candidate.txt"),AppContext.BaseDirectory);
                var v = FileVersionInfo.GetVersionInfo(Path.Combine(stage, UpdateFiles.Exe));
                if (v.FileMajorPart != candidate.Version.Major || v.FileMinorPart != candidate.Version.Minor || v.FileBuildPart != candidate.Version.Build || v.FilePrivatePart != candidate.Version.Revision)
                    throw new InvalidDataException("Unexpected executable version.");
            });
            File.Delete(zip);
            return id;
        }
        catch { try { Directory.Delete(folder, true); } catch { } throw; }
    }

    internal static void Check(string root, string log,string? storageRoot=null)
    {
        var start = new ProcessStartInfo(Path.Combine(root, UpdateFiles.Exe)) { UseShellExecute = false,WorkingDirectory=root };
        foreach(var pair in PortableStorage.ChildEnvironment(storageRoot??root))start.Environment[pair.Key]=pair.Value;
        start.ArgumentList.Add("--package-check"); start.ArgumentList.Add(log);
        using var process = Process.Start(start) ?? throw new IOException("Cannot launch validation.");
        if (!process.WaitForExit(60000)) { process.Kill(); process.WaitForExit(); throw new IOException("Validation timed out."); }
        if (process.ExitCode != 0 || !File.Exists(log) || !File.ReadAllText(log).StartsWith("PASS:"))
            throw new InvalidDataException("Executable validation failed.");
    }

    internal static async Task StartInstaller(string id)
    {
        var folder = Path.Combine(AppContext.BaseDirectory, ".vcvh-updates", id);
        using var parent = Process.GetCurrentProcess();
        var start = new ProcessStartInfo(Path.Combine(folder, "package", UpdateFiles.Exe)) { UseShellExecute = false,WorkingDirectory=Path.Combine(folder, "package") };
        foreach(var pair in PortableStorage.ChildEnvironment(AppContext.BaseDirectory))start.Environment[pair.Key]=pair.Value;
        start.ArgumentList.Add("--install-update"); start.ArgumentList.Add(parent.Id.ToString());
        start.ArgumentList.Add(parent.StartTime.ToUniversalTime().Ticks.ToString());
        using var process = Process.Start(start) ?? throw new IOException("Cannot launch installer.");
        for (int i = 0; i < 150; i++)
        {
            if (File.Exists(Path.Combine(folder, "ready"))) return;
            if (process.HasExited) break;
            await Task.Delay(100);
        }
        throw new IOException("Installer did not acknowledge the running studio.");
    }

    internal static int Install(string pid, string ticks)
    {
        try
        {
            var stage = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
            var work = stage.Parent ?? throw new IOException("Missing update folder.");
            var updates = work.Parent ?? throw new IOException("Missing update root.");
            if (stage.Name != "package" || updates.Name != ".vcvh-updates" || updates.Parent == null ||
                !UpdateFiles.IsWorkSlot(work.Name)) throw new IOException("Invalid update location.");
            var root = updates.Parent.FullName;
            using (var parent = Process.GetProcessById(int.Parse(pid)))
            {
                if (parent.StartTime.ToUniversalTime().Ticks != long.Parse(ticks) ||
                    !string.Equals(parent.MainModule?.FileName, Path.Combine(root, UpdateFiles.Exe), StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Incorrect parent identity.");
                File.WriteAllText(Path.Combine(work.FullName, "ready"), "ready");
                if (!parent.WaitForExit(60000)) throw new IOException("Studio is still running; update not installed.");
            }
            using (Lock(root))
                UpdateFiles.Apply(root, work.Name, () => Check(root, Path.Combine(work.FullName, "installed.txt")));
            var restart=new ProcessStartInfo(Path.Combine(root, UpdateFiles.Exe)){UseShellExecute=false,WorkingDirectory=root};
            foreach(var pair in PortableStorage.ChildEnvironment(root))restart.Environment[pair.Key]=pair.Value;
            Process.Start(restart);
            return 0;
        }
        catch (Exception ex)
        {
            MessageBox.Show("Update failed: " + ex.Message + "\n" + StartupDiagnostic.Save(ex), "VCVH Studio Art", MessageBoxButton.OK, MessageBoxImage.Error);
            return 1;
        }
    }
}
