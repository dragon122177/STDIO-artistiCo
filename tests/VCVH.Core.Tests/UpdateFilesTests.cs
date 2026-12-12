using VCVH.Core.Services;

namespace VCVH.Core.Tests;

public sealed class UpdateFilesTests
{
    [Theory]
    [InlineData("../user.db")]
    [InlineData("user.db")]
    [InlineData("backups/old.png")]
    [InlineData("frames/../user.db")]
    [InlineData("frames/a.png:stream")]
    public void DeniesUnexpectedPaths(string name) => Assert.False(UpdateFiles.Allowed(name));

    [Fact]
    public void FailedValidationRollsBackAndPreservesUserFiles()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var work = Guid.NewGuid().ToString("N");
        var source = Path.Combine(root, ".vcvh-updates", work, "package");
        Directory.CreateDirectory(source);
        try
        {
            File.WriteAllText(Path.Combine(root, UpdateFiles.Exe), "old");
            File.WriteAllText(Path.Combine(root, "database.db"), "local catalog");
            File.WriteAllText(Path.Combine(root, "user.db"), "local user");
            File.WriteAllText(Path.Combine(source, UpdateFiles.Exe), "new");
            File.WriteAllText(Path.Combine(source, "database.db"), "remote catalog");
            Assert.Throws<InvalidOperationException>(() => UpdateFiles.Apply(root, work, () => throw new InvalidOperationException()));
            Assert.Equal("old", File.ReadAllText(Path.Combine(root, UpdateFiles.Exe)));
            Assert.Equal("local catalog", File.ReadAllText(Path.Combine(root, "database.db")));
            Assert.Equal("local user", File.ReadAllText(Path.Combine(root, "user.db")));
            Assert.False(File.Exists(Path.Combine(root, ".vcvh-update-journal.json")));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void CleanupOnlyRemovesCompletedKnownUpdateStaging()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string updates = Path.Combine(root,".vcvh-updates");
            string Make(bool passed,bool unknown=false)
            {
                string folder=Path.Combine(updates,Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(Path.Combine(folder,"package"));
                Directory.CreateDirectory(Path.Combine(folder,"previous"));
                File.WriteAllText(Path.Combine(folder,"package",UpdateFiles.Exe),"candidate");
                File.WriteAllText(Path.Combine(folder,"previous",UpdateFiles.Exe),"previous");
                File.WriteAllText(Path.Combine(folder,"ready"),"ready");
                File.WriteAllText(Path.Combine(folder,"candidate.txt"),"PASS: candidate");
                if(passed)File.WriteAllText(Path.Combine(folder,"installed.txt"),"PASS: installed");
                if(unknown)File.WriteAllText(Path.Combine(folder,"previous","user.db"),"preserve");
                return folder;
            }
            string good=Make(true),unfinished=Make(false),unknown=Make(true,true);
            Directory.CreateDirectory(Path.Combine(root,"backups"));
            File.WriteAllText(Path.Combine(root,"backups","original.png"),"original");
            File.WriteAllText(Path.Combine(root,"user.db"),"user");
            File.WriteAllText(Path.Combine(root,".vcvh-update-journal.json"),"pending");
            Assert.Equal(0,UpdateFiles.CleanupCompletedUpdates(root));
            Assert.True(Directory.Exists(good));
            File.Delete(Path.Combine(root,".vcvh-update-journal.json"));
            Assert.Equal(1,UpdateFiles.CleanupCompletedUpdates(root));
            Assert.False(Directory.Exists(good));
            Assert.True(Directory.Exists(unfinished));
            Assert.True(Directory.Exists(unknown));
            Assert.Equal("original",File.ReadAllText(Path.Combine(root,"backups","original.png")));
            Assert.Equal("user",File.ReadAllText(Path.Combine(root,"user.db")));
            Assert.Equal(0,UpdateFiles.CleanupCompletedUpdates(root));
        }
        finally { Directory.Delete(root,true); }
    }

    [Fact]
    public void ReusesOneNamedWorkspaceButNeverOverwritesAnUnfinishedAttempt()
    {
        var root=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string slot=UpdateFiles.ReserveWorkSlot(root);
            Assert.Equal(Path.Combine(root,".vcvh-updates","current"),slot);
            File.WriteAllText(Path.Combine(slot,"ready"),"ready");
            Assert.Throws<IOException>(()=>UpdateFiles.ReserveWorkSlot(root));
            Assert.Equal("ready",File.ReadAllText(Path.Combine(slot,"ready")));
            Directory.CreateDirectory(Path.Combine(slot,"package"));
            File.WriteAllText(Path.Combine(slot,"package",UpdateFiles.Exe),"candidate");
            File.WriteAllText(Path.Combine(slot,"candidate.txt"),"PASS: candidate");
            File.WriteAllText(Path.Combine(slot,"installed.txt"),"PASS: installed");
            Assert.Equal(slot,UpdateFiles.ReserveWorkSlot(root));
            Assert.Empty(Directory.GetFileSystemEntries(slot));
            Assert.Single(Directory.GetDirectories(Path.GetDirectoryName(slot)!));
            Assert.False(UpdateFiles.IsWorkSlot("../backups"));
        }
        finally { Directory.Delete(root,true); }
    }

    [Fact]
    public void InterruptedDownloadCanRetryWithoutDeletingOriginalAttempt()
    {
        string root=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string slot=UpdateFiles.ReserveWorkSlot(root);
            File.WriteAllText(Path.Combine(slot,"package.zip"),"partial");
            Assert.Equal(slot,UpdateFiles.ReserveWorkSlot(root,true));
            Assert.Empty(Directory.GetFileSystemEntries(slot));
            string archive=Assert.Single(Directory.GetDirectories(Path.GetDirectoryName(slot)!,"interrupted-*"));
            Assert.Equal("partial",File.ReadAllText(Path.Combine(archive,"package.zip")));
            File.WriteAllText(Path.Combine(slot,"ready"),"ready");
            Assert.Throws<IOException>(()=>UpdateFiles.ReserveWorkSlot(root,true));
            Assert.Equal("ready",File.ReadAllText(Path.Combine(slot,"ready")));
        }
        finally{Directory.Delete(root,true);}
    }

    [Fact]
    public void RetryNeverMovesPendingJournalOrUnknownContent()
    {
        string root=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string slot=UpdateFiles.ReserveWorkSlot(root);
            File.WriteAllText(Path.Combine(slot,"package.zip"),"partial");
            string marker=Path.Combine(root,".vcvh-update-journal.json.tmp");
            File.WriteAllText(marker,"pending");
            Assert.Throws<IOException>(()=>UpdateFiles.ReserveWorkSlot(root,true));
            Assert.True(File.Exists(Path.Combine(slot,"package.zip")));
            File.Delete(marker);
            File.WriteAllText(Path.Combine(slot,"unknown.txt"),"preserve");
            Assert.Throws<IOException>(()=>UpdateFiles.ReserveWorkSlot(root,true));
            Assert.Equal("preserve",File.ReadAllText(Path.Combine(slot,"unknown.txt")));
        }
        finally{Directory.Delete(root,true);}
    }

    [Fact]
    public void StableSlotSupportsRollbackAndNoChangeValidation()
    {
        var root=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string slot=UpdateFiles.ReserveWorkSlot(root);
            string package=Path.Combine(slot,"package");
            Directory.CreateDirectory(package);
            string target=Path.Combine(root,UpdateFiles.Exe);
            File.WriteAllText(target,"old");
            File.WriteAllText(Path.Combine(package,UpdateFiles.Exe),"new");
            Assert.Throws<InvalidOperationException>(()=>UpdateFiles.Apply(root,UpdateFiles.WorkSlot,()=>throw new InvalidOperationException()));
            Assert.Equal("old",File.ReadAllText(target));
            File.WriteAllText(Path.Combine(package,UpdateFiles.Exe),"old");
            bool validated=false;
            UpdateFiles.Apply(root,UpdateFiles.WorkSlot,()=>validated=true);
            Assert.True(validated);
        }
        finally { Directory.Delete(root,true); }
    }

    [Fact]
    public void AtomicUpdateRetriesTemporarilyLockedRuntimeOnWindows()
    {
        if (!OperatingSystem.IsWindows()) return;
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var work = Guid.NewGuid().ToString("N");
        var source = Path.Combine(root, ".vcvh-updates", work, "package");
        Directory.CreateDirectory(source);
        var target = Path.Combine(root, UpdateFiles.Exe);
        try
        {
            File.WriteAllText(target, "old");
            File.WriteAllText(Path.Combine(source, UpdateFiles.Exe), "new");
            File.WriteAllText(Path.Combine(root, "user.db"), "user");
            // Permit reading/hash/backup, but deny delete/rename until released.
            using var held = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read);
            var release = Task.Run(async () => { await Task.Delay(650); held.Dispose(); });
            UpdateFiles.Apply(root, work, () => { });
            release.GetAwaiter().GetResult();
            Assert.Equal("new", File.ReadAllText(target));
            Assert.Equal("user", File.ReadAllText(Path.Combine(root, "user.db")));
            Assert.False(File.Exists(Path.Combine(root, ".vcvh-update-journal.json")));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void PermanentlyBlockedRuntimeReportsPathAndPreservesOriginalOnWindows()
    {
        if (!OperatingSystem.IsWindows()) return;
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var work = Guid.NewGuid().ToString("N");
        var source = Path.Combine(root, ".vcvh-updates", work, "package");
        Directory.CreateDirectory(source);
        var target = Path.Combine(root, UpdateFiles.Exe);
        try
        {
            File.WriteAllText(target, "old");
            File.WriteAllText(Path.Combine(source, UpdateFiles.Exe), "new");
            File.WriteAllText(Path.Combine(root, "user.db"), "user");
            using (var held = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var error = Assert.Throws<IOException>(() => UpdateFiles.Apply(root, work, () => { }));
                Assert.Contains(target, error.Message);
            }
            Assert.Equal("old", File.ReadAllText(target));
            Assert.Equal("user", File.ReadAllText(Path.Combine(root, "user.db")));
            Assert.False(File.Exists(Path.Combine(root, ".vcvh-update-journal.json")));
        }
        finally { Directory.Delete(root, true); }
    }

}
