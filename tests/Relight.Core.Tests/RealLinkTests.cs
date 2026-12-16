using System.Diagnostics;
using System.IO.Abstractions;
using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;
using Relight.Core.Changes;
using Relight.Core.Games;
using Relight.Infrastructure.Windows;
using Relight.TestKit;

namespace Relight.Core.Tests;

/// <summary>
/// What <see cref="ReparsePointTests"/> shows on the in-memory disk, on a real one with real junctions (Windows only:
/// a junction is Windows' own, and needs no administrator right, as a symbolic link may). Each link points to a
/// folder outside the one Relight works in, holding a file that must come through untouched.
/// </summary>
public sealed class RealLinkTests : IDisposable
{
    private readonly string temp = Path.Combine(Path.GetTempPath(), "relight-links-" + Guid.NewGuid().ToString("N"));
    private readonly FileSystem files = new();

    public void Dispose()
    {
        if (Directory.Exists(temp))
        {
            Remove(temp);
        }
    }

    [Fact]
    public void Deleting_a_folder_removes_a_real_junction_inside_it_and_the_target_keeps_its_file()
    {
        OnWindows();
        var target = Path.Combine(temp, "elsewhere");
        var kept = Path.Combine(target, "SAVEGAME.sav");
        WriteReadOnly(kept, "the player's real save, through a junction");
        var folder = Path.Combine(temp, "data", "games", "0123456789ABCDEF", "backups", "incomplete-saves-20261213-120000");
        WriteReadOnly(Path.Combine(folder, "000001 - Game1", "SAVEGAME.sav"), "copied save");
        var link = Junction(Path.Combine(folder, "000002 - Game2"), target);

        AtomicFile.DeleteFolder(files, folder);

        Assert.False(Directory.Exists(folder));
        Assert.False(Path.Exists(link));
        Assert.Equal("the player's real save, through a junction", File.ReadAllText(kept));
        Assert.True(File.GetAttributes(kept).HasFlag(FileAttributes.ReadOnly));
    }

    [Fact]
    public void Tidying_the_data_folder_removes_a_real_linked_logs_folder_as_a_link_only()
    {
        OnWindows();
        var target = Path.Combine(temp, "elsewhere");
        var kept = Path.Combine(target, "relight-20261213.log");
        Directory.CreateDirectory(target);
        File.WriteAllText(kept, "a log of the target folder's own");
        var data = Path.Combine(temp, "data");
        var logs = Junction(Path.Combine(data, "logs"), target);

        var problems = ChangeEngine.TidyDataFolder(files, data, removeDataFolder: false);

        Assert.Empty(problems);
        Assert.False(Path.Exists(logs));
        Assert.Equal("a log of the target folder's own", File.ReadAllText(kept));
        Assert.Equal([kept], Directory.GetFiles(target));
    }

    [Fact]
    public void The_log_writes_and_deletes_nothing_through_a_real_linked_logs_folder()
    {
        OnWindows();
        var target = Path.Combine(temp, "elsewhere");
        var old = Path.Combine(target, "relight-20200101.log");
        Directory.CreateDirectory(target);
        File.WriteAllText(old, "an old log in the target folder");
        File.SetLastWriteTimeUtc(old, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var data = Path.Combine(temp, "data");
        Junction(Path.Combine(data, "logs"), target);

        new Relight.Infrastructure.FileLog(files, new FakeEnvironment(data), TimeProvider.System).LogInformation("a line");

        Assert.Equal([old], Directory.GetFiles(target));
        Assert.Equal("an old log in the target folder", File.ReadAllText(old));
    }

    [Fact]
    public void A_dangling_junction_is_removed_as_a_link_without_error()
    {
        OnWindows();
        var target = Path.Combine(temp, "elsewhere");
        Directory.CreateDirectory(target);
        var folder = Path.Combine(temp, "data", "games", "0123456789ABCDEF", "backups", "incomplete-saves-20261213-120000");
        Directory.CreateDirectory(folder);
        var link = Junction(Path.Combine(folder, "000002 - Game2"), target);
        Directory.Delete(target);
        Assert.False(Directory.Exists(target));

        AtomicFile.DeleteFolder(files, folder);

        Assert.False(Directory.Exists(folder));
        Assert.False(Path.Exists(link));
    }

    /// <summary>Clean-up that never reaches through a link: a link (even a dangling one) goes as a link, the rest file by file.</summary>
    private static void Remove(string path)
    {
        if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
        {
            Directory.Delete(path);
            return;
        }

        foreach (var folder in Directory.GetDirectories(path))
        {
            Remove(folder);
        }

        foreach (var file in Directory.GetFiles(path))
        {
            File.SetAttributes(file, FileAttributes.Normal);
            File.Delete(file);
        }

        Directory.Delete(path);
    }

    [Fact]
    [SupportedOSPlatform("windows")]
    public void Windows_names_a_folder_reached_through_a_real_junction_by_its_final_path()
    {
        // H-C36 (junction): what JunctionTests pretends, from Windows itself.
        OnWindows();
        var real = Path.Combine(temp, "real", "swkotor");
        Directory.CreateDirectory(real);
        var link = Junction(Path.Combine(temp, "link"), Path.Combine(temp, "real"));
        var identity = new WindowsFolderIdentity();

        var throughLink = identity.FinalPath(Path.Combine(link, "swkotor"));
        var direct = identity.FinalPath(real);

        Assert.NotNull(direct);
        Assert.Equal(direct, throughLink, ignoreCase: true);
        Assert.True(Path.IsPathFullyQualified(direct), direct);
        Assert.False(direct.StartsWith(@"\\?\", StringComparison.Ordinal), direct);
        Assert.EndsWith(Path.Combine("real", "swkotor"), direct, StringComparison.OrdinalIgnoreCase);
        Assert.Null(identity.FinalPath(Path.Combine(temp, "no such folder")));
    }

    [Fact]
    [SupportedOSPlatform("windows")]
    public void One_game_folder_reached_through_a_real_junction_has_one_record_folder()
    {
        OnWindows();
        var real = Path.Combine(temp, "real", "swkotor");
        Directory.CreateDirectory(real);
        var link = Junction(Path.Combine(temp, "link"), Path.Combine(temp, "real"));
        var store = new JournalStore(files, new FakeEnvironment(Path.Combine(temp, "data")), new FakeProfiles(new EmbeddedGameProfileProvider().Profile), new WindowsFolderIdentity());

        Assert.Equal(store.FolderFor(real), store.FolderFor(Path.Combine(link, "swkotor")));
    }

    /// <summary>Skips off Windows; on Windows, makes the test's own temporary folder.</summary>
    private void OnWindows()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Junctions are Windows' own; the in-memory tests in ReparsePointTests cover the rest.");
        Directory.CreateDirectory(temp);
    }

    private static void WriteReadOnly(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        File.SetAttributes(path, FileAttributes.ReadOnly);
    }

    /// <summary>Makes a directory junction at <paramref name="link"/> to <paramref name="target"/> with cmd's mklink /J (.NET has no call for one).</summary>
    private static string Junction(string link, string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(link)!);
        var start = new ProcessStartInfo("cmd.exe") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in new[] { "/d", "/c", "mklink", "/J", link, target })
        {
            start.ArgumentList.Add(argument);
        }

        using var mklink = Process.Start(start)!;
        var output = mklink.StandardOutput.ReadToEnd() + mklink.StandardError.ReadToEnd();
        mklink.WaitForExit();
        Assert.True(mklink.ExitCode == 0, $"mklink /J failed ({mklink.ExitCode}): {output}");
        Assert.True(File.GetAttributes(link).HasFlag(FileAttributes.ReparsePoint), "mklink /J made no reparse point at " + link);
        return link;
    }
}
