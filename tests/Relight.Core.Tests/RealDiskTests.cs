using System.IO.Abstractions;
using System.Security.Cryptography;
using Relight.Core.Changes;
using Relight.Core.Games;
using Relight.TestKit;

namespace Relight.Core.Tests;

/// <summary>
/// The engine against a real folder on this machine's disk. The in-memory disk used elsewhere is
/// fast but forgiving; flushing, renaming over an existing file, read-only flags and folder
/// removal only really happen here.
/// </summary>
public sealed class RealDiskTests : IDisposable
{
    private readonly string temp = Path.Combine(Path.GetTempPath(), "relight-disk-" + Guid.NewGuid().ToString("N"));
    private readonly FakeGame game = FakeGame.Create();
    private readonly string gameFolder;
    private readonly Rig rig;

    public RealDiskTests()
    {
        gameFolder = game.WriteToDisk(Path.Combine(temp, "pc"));
        rig = new Rig(game, new FileSystem(), new FakeEnvironment(Path.Combine(temp, "data")));
    }

    public void Dispose()
    {
        foreach (var file in Directory.GetFiles(temp, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(temp, recursive: true);
    }

    [Fact]
    public void Install_and_uninstall_on_a_real_disk_end_byte_identical()
    {
        var before = Tree();

        Assert.Equal(ChangeOutcome.Done, rig.Install(gameDir: gameFolder).Outcome);
        var state = rig.Inspector.Inspect(gameFolder);
        Assert.Equal(RelightStatus.Installed, state.Relight.Status);
        Assert.Equal(BinkKind.RelightProxy, state.Bink.Kind);
        Assert.Empty(Directory.GetFiles(Path.Combine(temp, "pc"), "*" + AtomicFile.StagingSuffix, SearchOption.AllDirectories));
        Assert.NotEqual(before, Tree());

        Assert.Equal(ChangeOutcome.Done, rig.Uninstall(gameDir: gameFolder).Outcome);

        Assert.Equal(before, Tree());
        Assert.False(Directory.Exists(Path.Combine(gameFolder, "relight")));
        Assert.Equal(RelightStatus.NotInstalled, rig.Inspector.Inspect(gameFolder).Relight.Status);
    }

    [Theory]
    [InlineData(FileShare.ReadWrite, true)]    // the loader's own handle while the game runs: the log is read through it
    [InlineData(FileShare.None, false)]        // another program holding it for itself: no log this time, and no fault
    public void A_log_that_is_held_open_is_read_if_it_can_be_and_never_breaks_the_reading(FileShare share, bool read)
    {
        // M5c/T7: this was a command-line test on the in-memory disk, which enforces no sharing, so it could not
        // fail. Here the file is really held: on Windows by the share mode itself, elsewhere by the lock .NET takes
        // for FileShare.None.
        Assert.Equal(ChangeOutcome.Done, rig.Install(gameDir: gameFolder).Outcome);
        var log = Path.Combine(gameFolder, "relight", "relight.log");
        File.WriteAllText(log, LoaderLogBuilder.V9().Strikes(1).Healthy().Exit(95000));
        using var held = new FileStream(log, FileMode.Open, FileAccess.ReadWrite, share);

        var state = rig.Inspector.Inspect(gameFolder);

        Assert.Equal(RelightStatus.Installed, state.Relight.Status);
        Assert.True(state.Relight.LastRun.Found);
        Assert.Equal(read, state.Relight.LastRun.Lines.Count > 0);
        Assert.Equal(read ? 1 : 0, state.Relight.LastRun.Strikes);
        Assert.NotNull(Relight.Core.Changes.LastRun.Check(state).Detail); // verify's row is still made of it
    }

    [Fact]
    public void A_crash_at_any_moment_on_a_real_disk_is_undone_exactly()
    {
        var before = Tree();
        var count = 0;
        rig.Engine.Checkpoint = _ => count++;
        Assert.Equal(ChangeOutcome.Done, rig.Install(gameDir: gameFolder).Outcome);
        var installSteps = count;
        rig.Engine.Checkpoint = null;
        Assert.Equal(ChangeOutcome.Done, rig.Uninstall(gameDir: gameFolder).Outcome);
        Assert.Equal(before, Tree());
        Assert.True(installSteps >= 8, $"expected at least 8 checkpoints, saw {installSteps}");

        for (var crashAt = 0; crashAt < installSteps; crashAt++)
        {
            var seen = 0;
            rig.Engine.Checkpoint = name => { if (seen++ == crashAt) { throw new SimulatedCrash("crash at " + name); } };
            Assert.Throws<SimulatedCrash>(() => rig.Install(gameDir: gameFolder)); // a refusal (InvalidOperationException) is not a crash

            rig.Engine.Checkpoint = null;
            var bink = rig.Reader.ReadBink(gameFolder);
            Assert.True(bink.Kind == BinkKind.Original || rig.Reader.Describe(Path.Combine(gameFolder, "relight_bink.dll")).Kind == BinkKind.Original);
            var journal = rig.Journals.Read(gameFolder);
            if (journal is not null)
            {
                Assert.Equal(ChangeOutcome.Done, rig.Engine.Remove(journal, false).Outcome);
            }

            Assert.Equal(before, Tree());
        }
    }

    [Fact]
    public void A_folder_with_read_only_files_and_a_read_only_folder_inside_is_deleted_whole_and_a_missing_one_is_no_error()
    {
        // A copy of the saves keeps the flags of what it was copied from (H-C1); Windows deletes no read-only folder.
        var files = new FileSystem();
        var copy = Path.Combine(temp, "saves-copy");
        var empty = Path.Combine(copy, "000002 - Empty");
        Directory.CreateDirectory(empty);
        File.WriteAllText(Path.Combine(copy, "SAVEGAME.sav"), "save");
        File.SetAttributes(Path.Combine(copy, "SAVEGAME.sav"), FileAttributes.ReadOnly);
        File.SetAttributes(empty, FileAttributes.Directory | FileAttributes.ReadOnly);
        Assert.True(files.File.GetAttributes(empty).HasFlag(FileAttributes.ReadOnly)); // this disk keeps the flag on a folder

        AtomicFile.DeleteFolder(files, copy);
        Assert.False(Directory.Exists(copy));

        AtomicFile.DeleteFolder(files, copy); // gone already: nothing to do, no error
        Assert.False(Directory.Exists(copy));
    }

    [Fact]
    public void An_empty_read_only_folder_is_deleted_and_a_missing_one_is_no_error()
    {
        var files = new FileSystem();
        var folder = Path.Combine(temp, "relight");
        Directory.CreateDirectory(folder);
        File.SetAttributes(folder, FileAttributes.Directory | FileAttributes.ReadOnly);
        Assert.True(files.File.GetAttributes(folder).HasFlag(FileAttributes.ReadOnly));

        AtomicFile.DeleteEmptyFolder(files, folder);
        Assert.False(Directory.Exists(folder));

        AtomicFile.DeleteEmptyFolder(files, folder);
        Assert.False(Directory.Exists(folder));
    }

    [Fact]
    public void Read_only_files_of_ours_are_replaced_and_a_read_only_settings_file_is_respected()
    {
        var ini = Path.Combine(gameFolder, "swkotor.ini");
        var iniBefore = File.ReadAllBytes(ini);
        File.SetAttributes(ini, FileAttributes.ReadOnly);
        rig.Install(gameDir: gameFolder);
        File.SetAttributes(Path.Combine(gameFolder, "binkw32.dll"), FileAttributes.ReadOnly);
        File.SetAttributes(Path.Combine(gameFolder, "relight", "relight.cfg"), FileAttributes.ReadOnly);

        Assert.Equal(ChangeOutcome.Done, rig.Uninstall(gameDir: gameFolder).Outcome);

        Assert.Equal(FakeDll.Original(), File.ReadAllBytes(Path.Combine(gameFolder, "binkw32.dll")));
        Assert.Equal(iniBefore, File.ReadAllBytes(ini));
        Assert.False(Directory.Exists(Path.Combine(gameFolder, "relight")));
    }

    /// <summary>Every file under the pretend PC, by path and content, and every folder (an empty one left behind counts).</summary>
    private string Tree() => string.Join('\n', Directory.GetFiles(Path.Combine(temp, "pc"), "*", SearchOption.AllDirectories)
        .Select(f => Path.GetRelativePath(temp, f) + " " + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f))))
        .Concat(Directory.GetDirectories(Path.Combine(temp, "pc"), "*", SearchOption.AllDirectories).Select(d => Path.GetRelativePath(temp, d) + " dir"))
        .Order(StringComparer.Ordinal));

    [Fact]
    public void Relights_data_folder_is_never_a_drive_root_or_the_home_folder()
    {
        // H-C22: RELIGHT_HOME moves the data folder in the shipped exe too; purge and tidy delete there.
        var home = Path.Combine(Path.GetTempPath(), "relight-home-test", "someone");
        var root = Path.GetPathRoot(Path.GetFullPath(home))!;
        var appData = Path.Combine(home, "AppData", "Local");

        Assert.Throws<IOException>(() => Relight.Infrastructure.SystemEnvironment.DataFolderFor(root, home, appData));
        Assert.Throws<IOException>(() => Relight.Infrastructure.SystemEnvironment.DataFolderFor(home, home, appData));
        Assert.Throws<IOException>(() => Relight.Infrastructure.SystemEnvironment.DataFolderFor(home + Path.DirectorySeparatorChar, home, appData));
        Assert.Equal(Path.Combine(temp, "relight-data"), Relight.Infrastructure.SystemEnvironment.DataFolderFor(Path.Combine(temp, "relight-data"), home, appData));
        Assert.Equal(Path.Combine(appData, "Relight"), Relight.Infrastructure.SystemEnvironment.DataFolderFor(null, home, appData));
        Assert.Equal(Path.Combine(appData, "Relight"), Relight.Infrastructure.SystemEnvironment.DataFolderFor("  ", home, appData));
    }

    [Theory]
    [InlineData("")]
    [InlineData("AppData")]
    public void Without_a_local_application_data_folder_the_data_folder_is_never_the_current_folder(string appData)
    {
        // .NET answers "" when the user's LocalAppData is missing or cannot be read (seen 2026-12-19 inside a sandbox);
        // Path.Combine("", "Relight") then named a folder under wherever the tool was started, so the record of what
        // Relight changed would follow the current folder. Refused, with advice, unless RELIGHT_HOME names one.
        var home = Path.Combine(Path.GetTempPath(), "relight-home-test", "someone");
        var refused = Assert.Throws<IOException>(() => Relight.Infrastructure.SystemEnvironment.DataFolderFor(null, home, appData));
        Assert.Contains(Relight.Infrastructure.SystemEnvironment.HomeVariable, refused.Message, StringComparison.Ordinal);
        Assert.Equal(Path.Combine(temp, "relight-data"), Relight.Infrastructure.SystemEnvironment.DataFolderFor(Path.Combine(temp, "relight-data"), home, appData));
    }

    [Fact]
    public void Relights_data_folder_given_by_variable_is_empty_or_marked_as_relights_own()
    {
        // M5e A3: purge and tidy delete in the data folder, so RELIGHT_HOME may only name an empty folder, a missing
        // one, or one Relight marked on first use; a folder holding anything else is refused.
        var home = Path.Combine(temp, "someone");
        var appData = Path.Combine(home, "AppData", "Local");
        var marker = Relight.Core.Changes.GameFiles.DataFolderMarker;
        var missing = Path.Combine(temp, "new-data");
        var empty = Directory.CreateDirectory(Path.Combine(temp, "empty-data")).FullName;
        var full = Directory.CreateDirectory(Path.Combine(temp, "documents")).FullName;
        File.WriteAllText(Path.Combine(full, "letter.txt"), "someone's own file");

        // Naming the folder creates and marks nothing (read-only commands stop there, final M5e safety L4); the first
        // command that changes something claims it.
        Assert.Equal(missing, Relight.Infrastructure.SystemEnvironment.DataFolderFor(missing, home, appData));
        Assert.False(Directory.Exists(missing));
        Relight.Infrastructure.SystemEnvironment.Claim(missing);
        Assert.True(File.Exists(Path.Combine(missing, marker)));
        Assert.Equal(empty, Relight.Infrastructure.SystemEnvironment.DataFolderFor(empty, home, appData));
        Assert.False(File.Exists(Path.Combine(empty, marker)));
        Relight.Infrastructure.SystemEnvironment.Claim(empty);
        Assert.True(File.Exists(Path.Combine(empty, marker)));
        var refused = Assert.Throws<IOException>(() => Relight.Infrastructure.SystemEnvironment.DataFolderFor(full, home, appData));
        Assert.Contains("RELIGHT_HOME", refused.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(full, marker)));

        // Once marked, it is Relight's: its logs and records beside the marker are fine.
        File.WriteAllText(Path.Combine(empty, "relight-x.log"), "a log");
        Assert.Equal(empty, Relight.Infrastructure.SystemEnvironment.DataFolderFor(empty, home, appData));
    }

    [Fact]
    public void A_data_folder_from_an_earlier_relight_without_a_mark_is_accepted_and_marked_when_claimed()
    {
        // Final M5e safety M2, differential F6: rc.5 (and first-test.ps1's Prepare with it) used RELIGHT_HOME before
        // the mark existed. A folder holding only Relight's own layout is Relight's; refusing it locked the user out
        // of the record that undoes that install.
        var home = Path.Combine(temp, "someone");
        var appData = Path.Combine(home, "AppData", "Local");
        var earlier = Path.Combine(temp, "relight-data");
        var id = Path.Combine(earlier, "games", "0123456789ABCDEF");
        Directory.CreateDirectory(Path.Combine(id, "backups"));
        File.WriteAllText(Path.Combine(id, "journal.json"), "{}");
        File.WriteAllText(Path.Combine(id, "backups", "binkw32.dll"), "the game's own");
        Directory.CreateDirectory(Path.Combine(earlier, "logs"));
        File.WriteAllText(Path.Combine(earlier, "logs", "relight-20261213.log"), "a log");
        File.WriteAllText(Path.Combine(earlier, "lock"), string.Empty);

        Assert.Equal(earlier, Relight.Infrastructure.SystemEnvironment.DataFolderFor(earlier, home, appData));
        Relight.Infrastructure.SystemEnvironment.Claim(earlier);
        Assert.True(File.Exists(Path.Combine(earlier, Relight.Core.Changes.GameFiles.DataFolderMarker)));

        // Anything that is not Relight's layout still makes it someone else's folder.
        foreach (var foreign in new[] { Path.Combine("games", "notes.txt"), Path.Combine("games", "photos", "a.jpg"), "letter.txt", Path.Combine("logs", "diary.txt") })
        {
            var other = Path.Combine(temp, "other-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(other, "games", "0123456789ABCDEF"));
            Directory.CreateDirectory(Path.Combine(other, "logs"));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(other, foreign))!);
            File.WriteAllText(Path.Combine(other, foreign), "someone's own");

            Assert.Throws<IOException>(() => Relight.Infrastructure.SystemEnvironment.DataFolderFor(other, home, appData));
        }
    }

    [Fact]
    public void A_lock_file_windows_still_holds_for_deletion_is_waited_for_then_called_held()
    {
        // H-C36 (lock), M5e A4: a scanner holding the previous run's lock file keeps it delete-pending, and opening
        // a delete-pending file is "access denied" on Windows. That is another Relight's file going away, not a
        // permission problem: wait a moment, then say it is held. (The real delete-pending state exists only on
        // Windows; the opener here imitates it.)
        var folder = Path.Combine(temp, "lock-pending");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "lock"), string.Empty);
        var tries = 0;
        var pauses = 0;
        FileStream Pending(string path)
        {
            tries++;
            throw new UnauthorizedAccessException($"Access to the path '{path}' is denied.");
        }

        Assert.Null(new Relight.Infrastructure.FileInstanceLock(Pending, _ => pauses++).TryAcquire(folder));
        Assert.True(tries > 1);
        Assert.Equal(tries - 1, pauses);

        // It goes away after a moment: the lock is taken.
        var once = 0;
        FileStream Briefly(string path) => once++ == 0 ? throw new UnauthorizedAccessException("denied") : new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
        using (var held = new Relight.Infrastructure.FileInstanceLock(Briefly, _ => { }).TryAcquire(folder))
        {
            Assert.NotNull(held);
        }

        // Without a lock file it is a real permission problem and goes up as it is.
        File.Delete(Path.Combine(folder, "lock"));
        Assert.Throws<UnauthorizedAccessException>(() => new Relight.Infrastructure.FileInstanceLock(Pending, _ => { }).TryAcquire(folder));
    }

    [Fact]
    public void The_lock_is_held_by_one_and_says_truthfully_when_the_folder_is_the_problem()
    {
        var locks = new Relight.Infrastructure.FileInstanceLock();
        var folder = Path.Combine(temp, "lock-here");

        using (var first = locks.TryAcquire(folder))
        {
            Assert.NotNull(first);
            Assert.Null(locks.TryAcquire(folder)); // another Relight is at work
        }

        using (var again = locks.TryAcquire(folder))
        {
            Assert.NotNull(again); // released: free again
        }

        // A data "folder" that cannot be a folder is not "another Relight": the real error comes up.
        var file = Path.Combine(temp, "a-file");
        File.WriteAllText(file, "x");
        Assert.ThrowsAny<IOException>(() => locks.TryAcquire(Path.Combine(file, "inside")));
    }
}
