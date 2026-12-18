using System.Diagnostics;
using Relight.Core.Changes;
using Relight.TestKit;

namespace Relight.E2E;

/// <summary>
/// The tool against a real directory junction (Windows only: a junction is Windows' own, made with cmd's mklink /J, no
/// administrator right needed). The host names folders by their final path through Windows here
/// (RELIGHT_E2E_REAL_FOLDERS). What JunctionTests and ReparsePointTests show on the in-memory disk, from Windows itself
/// (PR #13 note d). Written on the Mac on 2026-12-18; skipped there; CI's Windows lane runs it.
/// </summary>
public sealed class RealJunctionTests : IDisposable
{
    private static readonly Dictionary<string, string> RealFolders = new() { ["RELIGHT_E2E_REAL_FOLDERS"] = "1" };

    private readonly SimulatedPc pc = new("relight-junction");
    private readonly List<string> links = [];

    public void Dispose()
    {
        foreach (var link in links.Where(Path.Exists))
        {
            Directory.Delete(link); // the link only: never what it points to
        }

        pc.Dispose();
    }

    [Fact]
    public async Task A_reinstall_under_the_junction_name_itself_and_an_uninstall_there_leave_the_pc_as_it_was()
    {
        // The mirror of JunctionTests' install under a junction and reinstall under the final name: here the first install
        // is under the final name, then the game is used through the junction. The code decides by the name in use.
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Junctions are Windows' own; JunctionTests cover the logic with a pretend junction.");
        pc.Arrange();
        pc.Registry(GameFiles.LayersKey, pc.InGame("swkotor.exe"), "~ WINXPSP3");
        pc.Screen("1920x1080@60", "2560x1440@60");
        var before = pc.Tree();
        var throughLink = Path.Combine(Junction(Path.Combine(pc.Temp, "Games"), Path.GetDirectoryName(pc.Game)!), Path.GetFileName(pc.Game));

        Assert.Equal(0, (await pc.Run(["install", "--yes"], RealFolders)).Exit);
        var again = await pc.Run(["install", "--yes", "--json", "--game-dir", throughLink], RealFolders, gameDir: false);
        Assert.True(again.Exit == 0, again.Out + again.Error);
        Assert.Empty(again.Texts("problems"));
        Assert.Single(Directory.GetDirectories(Path.Combine(pc.Home, "games"))); // one record folder for both names
        Assert.Equal("Installed", (await pc.Run(["status", "--json", "--game-dir", throughLink], RealFolders, gameDir: false)).Result.GetProperty("relight").GetProperty("status").GetString());

        var uninstall = await pc.Run(["uninstall", "--yes", "--json", "--game-dir", throughLink], RealFolders, gameDir: false);

        Assert.True(uninstall.Exit == 0, uninstall.Out + uninstall.Error);
        Assert.Empty(uninstall.Texts("problems"));
        Assert.Equal(before, pc.Tree()); // the files, and the compatibility values under both names, as before install
    }

    [Fact]
    public async Task A_real_junction_as_the_kept_logs_folder_stops_the_uninstall_and_its_target_keeps_its_files()
    {
        // ReparsePointTests' kept-logs case on a real disk: the removal would write the game's logs through it, and its
        // prune would delete through it.
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Junctions are Windows' own; ReparsePointTests cover the logic with pretend links.");
        pc.Arrange();
        pc.Screen("1920x1080@60");
        Assert.Equal(0, (await pc.Run(["install", "--yes"], RealFolders)).Exit);
        pc.Played(LoaderLog.Played(LoaderLog.Current));
        var target = Path.Combine(pc.Temp, "elsewhere", "20200101-000000");
        Directory.CreateDirectory(target);
        await File.WriteAllTextAsync(Path.Combine(target, "relight.log"), "a file of the target folder's own", TestContext.Current.CancellationToken);
        Junction(Path.Combine(pc.GameData(), GameFiles.KeptLogsFolder), Path.GetDirectoryName(target)!);
        var installed = pc.Tree();

        var uninstall = await pc.Run(["uninstall", "--yes", "--json"], RealFolders);

        Assert.Equal(3, uninstall.Exit);
        Assert.Equal(installed, pc.Tree());
        Assert.Equal(["relight.log"], Directory.GetFiles(target).Select(Path.GetFileName));
        Assert.Equal("a file of the target folder's own", await File.ReadAllTextAsync(Path.Combine(target, "relight.log"), TestContext.Current.CancellationToken));
    }

    /// <summary>Makes a directory junction at <paramref name="link"/> to <paramref name="target"/> with cmd's mklink /J (.NET has no call for one).</summary>
    private string Junction(string link, string target)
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
        links.Add(link);
        return link;
    }
}
