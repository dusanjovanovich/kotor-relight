using System.IO.Abstractions.TestingHelpers;
using Relight.TestKit;

namespace Relight.Core.Tests;

/// <summary>The test kit's faulty disk does what the fault-injection theories rely on.</summary>
public class FaultyFileSystemTests
{
    private readonly MockFileSystem disk = new();
    private readonly Faults faults = new();
    private readonly FaultyFileSystem files;

    public FaultyFileSystemTests()
    {
        files = new FaultyFileSystem(disk, faults);
        disk.AddFile("/pc/a.txt", new MockFileData("a"));
        disk.AddFile("/pc/locked.txt", new MockFileData("locked") { Attributes = FileAttributes.ReadOnly });
        disk.AddFile("/pc/folder/inside.txt", new MockFileData("held") { Attributes = FileAttributes.ReadOnly });
        disk.AddDirectory("/pc/other");
    }

    [Fact]
    public void Every_change_is_counted_and_reads_are_not()
    {
        _ = files.File.ReadAllBytes("/pc/a.txt");
        _ = files.Directory.Exists("/pc");
        using (var stream = files.File.Create("/pc/b.txt"))
        {
            stream.Write([1, 2, 3]);
        }

        files.File.Move("/pc/b.txt", "/pc/c.txt");
        files.Directory.CreateDirectory("/pc/new");
        new FaultyRegistry(new FakeRegistry(), faults).WriteString("key", "value", "1");

        Assert.Equal(["1 create /pc/b.txt", "2 write /pc/b.txt", "3 move /pc/b.txt -> /pc/c.txt", "4 create folder /pc/new", "5 registry write registry:key|value"], faults.Seen);
    }

    [Fact]
    public void A_crash_stops_before_the_operation()
    {
        faults.At = 1;

        var crash = Assert.Throws<SimulatedCrash>(() => files.File.Delete("/pc/a.txt"));

        Assert.Equal("crash at 1 delete /pc/a.txt", crash.Message);
        Assert.True(disk.File.Exists("/pc/a.txt"));
        Assert.Equal("1 delete /pc/a.txt", faults.Fired);
    }

    [Fact]
    public void A_crash_inside_a_stream_leaves_the_file_empty()
    {
        faults.At = 2;

        Assert.Throws<SimulatedCrash>(() =>
        {
            using var stream = files.File.Create("/pc/b.txt");
            stream.Write([1, 2, 3]);
        });

        Assert.Empty(disk.File.ReadAllBytes("/pc/b.txt"));
    }

    [Fact]
    public void A_held_path_fails_every_time_until_healed()
    {
        faults.At = 1;
        faults.Mode = FaultMode.IOError;

        Assert.Throws<IOException>(() => files.File.WriteAllText("/pc/a.txt", "x"));
        Assert.Throws<IOException>(() => files.File.WriteAllText("/pc/a.txt", "y"));
        files.File.WriteAllText("/pc/other.txt", "another path works");
        faults.Heal();
        files.File.WriteAllText("/pc/a.txt", "z");

        Assert.Equal("z", disk.File.ReadAllText("/pc/a.txt"));
    }

    [Fact]
    public void Windows_refuses_to_delete_or_overwrite_a_read_only_file()
    {
        Assert.Throws<UnauthorizedAccessException>(() => files.File.Delete("/pc/locked.txt"));
        Assert.Throws<UnauthorizedAccessException>(() => files.File.Move("/pc/a.txt", "/pc/locked.txt", overwrite: true));
        Assert.Throws<UnauthorizedAccessException>(() => files.File.Copy("/pc/a.txt", "/pc/locked.txt", overwrite: true));
        Assert.Throws<UnauthorizedAccessException>(() => files.File.WriteAllText("/pc/locked.txt", "x"));
        Assert.Throws<UnauthorizedAccessException>(() => files.Directory.Delete("/pc/folder", recursive: true));
        Assert.Equal("locked", disk.File.ReadAllText("/pc/locked.txt"));
        Assert.True(disk.File.Exists("/pc/folder/inside.txt"));
    }

    [Fact]
    public void Windows_refuses_to_move_a_folder_onto_one_that_exists()
    {
        Assert.Throws<IOException>(() => files.Directory.Move("/pc/folder", "/pc/other"));
        Assert.True(disk.Directory.Exists("/pc/folder"));
    }

    [Fact]
    public void On_a_real_disk_that_would_allow_it_windows_rules_still_refuse()
    {
        var temp = Path.Combine(Path.GetTempPath(), "relight-faulty-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(temp, "folder"));
        var file = Path.Combine(temp, "folder", "locked.txt");
        File.WriteAllText(file, "locked");
        File.SetAttributes(file, FileAttributes.ReadOnly);
        try
        {
            var real = new FaultyFileSystem(new System.IO.Abstractions.FileSystem(), new Faults());

            Assert.Throws<UnauthorizedAccessException>(() => real.File.Delete(file));
            Assert.Throws<UnauthorizedAccessException>(() => real.Directory.Delete(Path.Combine(temp, "folder"), recursive: true));
            Assert.True(File.Exists(file));
        }
        finally
        {
            File.SetAttributes(file, FileAttributes.Normal);
            Directory.Delete(temp, recursive: true);
        }
    }

    [Fact]
    public void A_link_is_found_whatever_spelling_names_the_same_folder()
    {
        // The product names a folder as Path.Combine and the disk hand it over; a link must be found by the folder it
        // is, not by the string it was registered with (on Windows "/pc/data\logs" and "C:\pc\data\logs" are one).
        var root = OperatingSystem.IsWindows() ? @"C:\pc" : "/pc";
        var link = disk.Path.Combine(root, "data", "logs");
        disk.AddDirectory(link);
        faults.Links.Add(link);
        var dotted = disk.Path.Combine(root, "data", ".", "logs");
        var trailing = link + disk.Path.DirectorySeparatorChar;

        Assert.True(files.File.GetAttributes(dotted).HasFlag(FileAttributes.ReparsePoint));
        Assert.True(files.File.GetAttributes(trailing).HasFlag(FileAttributes.ReparsePoint));
        files.File.WriteAllText(disk.Path.Combine(dotted, "relight.log"), "x");
        Assert.Single(faults.ThroughLinks);
        files.Directory.Delete(dotted);
        Assert.False(disk.Directory.Exists(link));
        Assert.Empty(faults.Links);
    }

    [Theory]
    [InlineData("relative")]
    [InlineData("dotted")]
    [InlineData("trailing")]
    [InlineData("doubled")]
    public void A_link_registered_by_a_path_that_is_not_full_is_refused(string spelling)
    {
        // A badly written test must fail here, loudly, not by a link check that quietly finds nothing.
        var root = OperatingSystem.IsWindows() ? @"C:\pc" : "/pc";
        var path = spelling switch
        {
            "relative" => Path.Combine("pc", "data", "logs"),
            "dotted" => Path.Combine(root, "data", ".", "logs"),
            "trailing" => Path.Combine(root, "data", "logs") + Path.DirectorySeparatorChar,
            _ => root + Path.DirectorySeparatorChar + Path.DirectorySeparatorChar + "data",
        };

        var refused = Assert.Throws<ArgumentException>(() => faults.Links.Add(path));

        Assert.Contains(path, refused.Message, StringComparison.Ordinal);
        Assert.Empty(faults.Links);
    }
}
