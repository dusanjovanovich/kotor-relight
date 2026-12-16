using System.IO.Abstractions;
using System.IO.Abstractions.TestingHelpers;
using Relight.Core.Changes;
using Relight.TestKit;

namespace Relight.Core.Tests;

/// <summary>AtomicFile's own promises, one by one (H-T24): retries, a read-only leftover, the look after the swap.</summary>
public class AtomicFileTests
{
    private const string Target = "/pc/game/relight.cfg";

    private readonly MockFileSystem disk = new();

    [Fact]
    public void A_file_held_for_a_moment_is_written_on_the_next_attempt()
    {
        using var noPauses = AtomicFile.WithoutRetryPauses();
        var faults = new Faults();
        var held = 1;
        faults.Watcher = (_, line) =>
        {
            if (Kind(line) == "create" && held-- > 0)
            {
                throw new IOException("held by a scanner for a moment");
            }
        };

        AtomicFile.Write(new FaultyFileSystem(disk, faults), Target, "enabled=1\r\n"u8.ToArray());

        Assert.Equal("enabled=1\r\n", disk.File.ReadAllText(Target));
        Assert.Equal(2, faults.Seen.Count(l => Kind(l) == "create"));
        Assert.False(disk.File.Exists(Target + AtomicFile.StagingSuffix));
    }

    [Fact]
    public void The_new_content_is_pushed_to_the_disk_before_it_is_renamed_into_place()
    {
        // M5e/write-through: the staged file's content is flushed to the disk (FileStream.Flush(true), which is
        // FlushFileBuffers on Windows and fsync elsewhere) after its last write and before the rename, so a rename that
        // reached the disk never names a file whose content did not. The rename itself is not forced out: .NET
        // offers no way without calling Windows directly (docs/safety.md says what follows from that).
        var faults = new Faults();
        var staging = Target + AtomicFile.StagingSuffix;

        AtomicFile.Write(new FaultyFileSystem(disk, faults), Target, "enabled=1\r\n"u8.ToArray());

        var steps = faults.Seen.Select(Kind).Where(k => k is "create" or "write" or "flush to disk" or "move").ToList();
        Assert.Equal(["create", "write", "flush to disk", "move"], steps);
        Assert.Contains(faults.Seen, l => Kind(l) == "flush to disk" && l.EndsWith(staging, StringComparison.Ordinal));
    }

    [Fact]
    public void A_flush_that_fails_leaves_the_old_content_in_place()
    {
        using var noPauses = AtomicFile.WithoutRetryPauses();
        disk.AddFile(Target, new MockFileData("enabled=0\r\n"));
        var faults = new Faults();
        faults.Watcher = (_, line) =>
        {
            if (Kind(line) == "flush to disk")
            {
                throw new IOException("the disk did not take it");
            }
        };

        Assert.Throws<IOException>(() => AtomicFile.Write(new FaultyFileSystem(disk, faults), Target, "enabled=1\r\n"u8.ToArray()));

        Assert.Equal(3, faults.Seen.Count(l => Kind(l) == "flush to disk"));
        Assert.DoesNotContain(faults.Seen, l => Kind(l) == "move"); // never renamed over the old file
        Assert.Equal("enabled=0\r\n", disk.File.ReadAllText(Target));
    }

    [Fact]
    public void A_file_held_for_good_fails_after_three_attempts_and_the_old_content_stays()
    {
        using var noPauses = AtomicFile.WithoutRetryPauses();
        disk.AddFile(Target, new MockFileData("enabled=0\r\n"));
        var faults = new Faults();
        faults.Watcher = (_, line) =>
        {
            if (Kind(line) == "move")
            {
                throw new IOException("held");
            }
        };

        Assert.Throws<IOException>(() => AtomicFile.Write(new FaultyFileSystem(disk, faults), Target, "enabled=1\r\n"u8.ToArray()));

        Assert.Equal(3, faults.Seen.Count(l => Kind(l) == "move"));
        Assert.Equal("enabled=0\r\n", disk.File.ReadAllText(Target));
    }

    [Fact]
    public void A_read_only_leftover_from_a_crash_is_replaced_and_a_read_only_target_is_overwritten()
    {
        disk.AddFile(Target + AtomicFile.StagingSuffix, new MockFileData("half a fi") { Attributes = FileAttributes.ReadOnly });
        disk.AddFile(Target, new MockFileData("enabled=0\r\n") { Attributes = FileAttributes.ReadOnly });

        var fingerprint = AtomicFile.Write(new FaultyFileSystem(disk, new Faults()), Target, "enabled=1\r\n"u8.ToArray());

        Assert.Equal("enabled=1\r\n", disk.File.ReadAllText(Target));
        Assert.Equal(GameFiles.Fingerprint("enabled=1\r\n"u8.ToArray()), fingerprint);
        Assert.False(disk.File.Exists(Target + AtomicFile.StagingSuffix));
    }

    [Fact]
    public void A_file_removed_right_after_the_swap_is_an_error_not_a_success()
    {
        var antivirus = new VanishingDisk(Target);

        var error = Assert.Throws<IOException>(() => AtomicFile.Write(antivirus, Target, "enabled=1\r\n"u8.ToArray()));

        Assert.Equal("relight.cfg was removed or changed right after it was written (antivirus?).", error.Message);
    }

    [Fact]
    public void What_is_read_back_unlike_what_was_written_fails_after_three_attempts_and_the_old_content_stays()
    {
        using var noPauses = AtomicFile.WithoutRetryPauses();
        var flipping = new FlippingDisk(Target + AtomicFile.StagingSuffix);
        flipping.AddFile(Target, new MockFileData("enabled=0\r\n"));

        var error = Assert.Throws<IOException>(() => AtomicFile.Write(flipping, Target, "enabled=1\r\n"u8.ToArray()));

        Assert.Equal("relight.cfg: what was written is not what was read back.", error.Message);
        Assert.Equal(3, flipping.Flips);
        Assert.Equal("enabled=0\r\n", flipping.File.ReadAllText(Target));
    }

    [Fact]
    public void Delete_clears_a_read_only_flag_and_does_nothing_when_the_file_is_gone()
    {
        disk.AddFile(Target, new MockFileData("x") { Attributes = FileAttributes.ReadOnly });
        var files = new FaultyFileSystem(disk, new Faults());

        AtomicFile.Delete(files, Target);
        AtomicFile.Delete(files, Target);

        Assert.False(disk.File.Exists(Target));
    }

    /// <summary>The kind of operation in a line of <see cref="Faults.Seen"/>: "3 move /a -> /b" is "move", "1 create folder /a" is "create folder".</summary>
    private static string Kind(string line) => string.Join(' ', line.Split(' ').Skip(1).TakeWhile(t => !t.Contains('/', StringComparison.Ordinal) && !t.Contains('\\', StringComparison.Ordinal)));

    /// <summary>A disk on which an antivirus program takes one file away the moment it has been renamed into place.</summary>
    private sealed class VanishingDisk : MockFileSystem
    {
        private readonly VanishingFile file;

        public VanishingDisk(string victim) => file = new VanishingFile(this, victim);

        public override IFile File => file;
    }

    /// <summary>A disk that hands back one file with a bit changed, as a failing drive or cable would.</summary>
    private sealed class FlippingDisk : MockFileSystem
    {
        private readonly FlippingFile file;

        public FlippingDisk(string victim) => file = new FlippingFile(this, victim);

        public override IFile File => file;

        public int Flips => file.Flips;
    }

    private sealed class FlippingFile(MockFileSystem disk, string victim) : MockFile(disk)
    {
        public int Flips { get; private set; }

        public override byte[] ReadAllBytes(string path)
        {
            var bytes = base.ReadAllBytes(path);
            if (path == victim)
            {
                Flips++;
                bytes[0] ^= 1;
            }

            return bytes;
        }
    }

    private sealed class VanishingFile(MockFileSystem disk, string victim) : MockFile(disk)
    {
        public override void Move(string sourceFileName, string destFileName, bool overwrite)
        {
            base.Move(sourceFileName, destFileName, overwrite);
            if (destFileName == victim)
            {
                Delete(destFileName);
            }
        }
    }
}
