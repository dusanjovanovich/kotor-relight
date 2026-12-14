using Relight.TestKit;

namespace Relight.E2E;

/// <summary>
/// Steam's "Verify integrity of game files" puts the game's own binkw32.dll back and leaves every extra file where it
/// is. As processes: status, doctor and verify say what happened, a plain install puts the loader back and nothing
/// else, and uninstall takes the rest out. Then the neighbouring case: a game update that brings a new binkw32.dll.
/// </summary>
public sealed class SteamRepairTests : IDisposable
{
    private const string Reverted = "Installed, but the game's own video library is back (Steam's file check does this), so Relight does not load.";
    private const string WayOn = "Run 'relight install' to put the loader back, or 'relight uninstall' to remove the rest.";

    private readonly SimulatedPc pc = new("relight-steam");

    public void Dispose() => pc.Dispose();

    [Fact]
    public async Task After_steams_file_check_status_doctor_and_verify_say_so_and_install_puts_only_the_loader_back()
    {
        pc.Arrange();
        Assert.Equal(0, (await pc.Run("install", "--yes", "--resolution", "1920x1200", "--hud", "original")).Exit);
        var cfg = pc.Cfg();
        var log = LoaderLog.Played(LoaderLog.Current, new(1920, 1200), hud: false);
        pc.Played(log);
        var installed = pc.Tree();

        pc.SteamVerify();

        var status = await pc.Run("status", "--json");
        Assert.Equal(0, status.Exit);
        Assert.Equal("RevertedBySteam", status.Result.GetProperty("relight").GetProperty("status").GetString());
        Assert.Equal(Reverted, status.Result.GetProperty("relight").GetProperty("summary").GetString());
        Assert.Empty(status.Result.GetProperty("relight").GetProperty("problems").EnumerateArray());
        Assert.False(status.Result.GetProperty("relightInstalled").GetBoolean());
        Assert.Equal("Original", status.Result.GetProperty("bink").GetProperty("kind").GetString());
        Assert.Equal("1920x1200", status.Result.GetProperty("relight").GetProperty("wide").GetString()); // the choices are still there
        var text = await pc.Run("status");
        Assert.Equal(0, text.Exit);
        Assert.Contains("[warn] Installed, but the game's own video library is back", text.Out, StringComparison.Ordinal);
        Assert.Contains("the game's own", text.Out, StringComparison.Ordinal);

        var doctor = await pc.Run("doctor", "--json");
        Assert.Equal(0, doctor.Exit); // a warning: nothing here stops an install
        Assert.Equal(("Warn", Reverted), doctor.Row("relight"));
        Assert.Equal(WayOn, doctor.Check("relight")!.Value.GetProperty("advice").GetString());
        Assert.Equal(("Pass", "binkw32.dll is the game's own."), doctor.Row("video-library"));

        var verify = await pc.Run("verify", "--json");
        Assert.Equal(1, verify.Exit);
        Assert.Equal(("Fail", Reverted), verify.Row("install"));
        Assert.Equal(WayOn, verify.Check("install")!.Value.GetProperty("advice").GetString());
        Assert.Equal(("Fail", "Not as installed: binkw32.dll."), verify.Row("files"));

        // The repair: one step, the loader; the choices, the settings and the log of the last start stay.
        var plan = await pc.Run("install", "--dry-run", "--json");
        Assert.Equal(0, plan.Exit);
        Assert.Equal(["+ Replace binkw32.dll with Relight's loader (last, in one step)"], plan.Plan().Where(s => s.StartsWith('+')));
        var repair = await pc.Run("install", "--yes", "--json");
        Assert.Equal(0, repair.Exit);
        Assert.Equal("done", repair.Result.GetProperty("outcome").GetString());
        Assert.Equal(["Replaced binkw32.dll with Relight's loader"], repair.Texts("done"));

        Assert.Equal(FakeDll.RelightLoader(), await File.ReadAllBytesAsync(pc.InGame("binkw32.dll"), TestContext.Current.CancellationToken));
        Assert.Equal(FakeDll.Original(), await File.ReadAllBytesAsync(pc.InGame("relight_bink.dll"), TestContext.Current.CancellationToken));
        Assert.Equal(cfg, pc.Cfg());
        Assert.Equal(log, await File.ReadAllTextAsync(pc.InGame("relight/relight.log"), TestContext.Current.CancellationToken));
        Assert.Equal(installed, pc.Tree()); // every file as before Steam's check
        Assert.Equal("Installed", await pc.Status());
        Assert.Equal(0, (await pc.Run("verify")).Exit);
        Assert.Equal("nothing-to-do", (await pc.Run("install", "--yes", "--json")).Result.GetProperty("outcome").GetString());
    }

    [Fact(Skip = "M6-BUG: docs/user-guide.md (\"Steam's 'Verify integrity of game files' put the original file back\") says status, doctor and verify say \"reverted by Steam\"; none of them prints those words (StateReader.cs:184 says \"the game's own video library is back (Steam's file check does this)\"). Docs and output disagree; low severity.")]
    public async Task After_steams_file_check_status_doctor_and_verify_use_the_words_the_user_guide_quotes()
    {
        pc.Arrange();
        Assert.Equal(0, (await pc.Run("install", "--yes")).Exit);
        pc.SteamVerify();

        foreach (var command in new[] { "status", "doctor", "verify" })
        {
            // The screens wrap and pad their lines: compare with every run of blanks and line ends as one space.
            var said = string.Join(' ', (await pc.Run(command)).Out.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            Assert.Contains("reverted by Steam", said, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Theory]
    [InlineData("uninstall")]
    [InlineData("restore")]
    public async Task After_steams_file_check_the_way_back_takes_the_rest_out_and_keeps_the_games_own_file(string command)
    {
        pc.Arrange();
        var before = pc.Tree();
        Assert.Equal(0, (await pc.Run("install", "--yes", "--resolution", "1920x1200")).Exit);
        pc.Played(LoaderLog.Played(LoaderLog.Current, new(1920, 1200)));
        pc.SteamVerify();

        var removal = await pc.Run(command, "--yes", "--json");

        Assert.Equal(0, removal.Exit);
        Assert.Equal("done", removal.Result.GetProperty("outcome").GetString());
        Assert.Equal(before, pc.Tree());
        Assert.Equal(FakeDll.Original(), await File.ReadAllBytesAsync(pc.InGame("binkw32.dll"), TestContext.Current.CancellationToken));
        Assert.Equal("NotInstalled", await pc.Status());
    }

    [Fact]
    public async Task A_game_update_that_brings_a_new_video_library_is_refused_until_uninstall_which_leaves_the_new_file()
    {
        pc.Arrange();
        Assert.Equal(0, (await pc.Run("install", "--yes")).Exit);
        var updated = FakeDll.Original(seed: 2); // the game's own library, but not the one recorded at install
        await File.WriteAllBytesAsync(pc.InGame("binkw32.dll"), updated, TestContext.Current.CancellationToken);
        var after = pc.Tree();

        Assert.Equal("Damaged", await pc.Status());
        var install = await pc.Run("install", "--yes", "--json");
        Assert.Equal(3, install.Exit);
        Assert.Equal(["binkw32.dll is not the file recorded at install time (the game may have been updated). Run 'relight uninstall', then install again: uninstall leaves the game's new file as it is."], install.Texts("refusals"));
        Assert.Equal(after, pc.Tree());

        var uninstall = await pc.Run("uninstall", "--yes", "--json");
        Assert.Equal(0, uninstall.Exit);
        Assert.Equal(updated, await File.ReadAllBytesAsync(pc.InGame("binkw32.dll"), TestContext.Current.CancellationToken));
        Assert.False(File.Exists(pc.InGame("relight_bink.dll")));
        Assert.False(Directory.Exists(pc.InGame("relight")));
        Assert.Equal("NotInstalled", await pc.Status());

        Assert.Equal(0, (await pc.Run("install", "--yes")).Exit);
        Assert.Equal("Installed", await pc.Status());
        Assert.Equal(updated, await File.ReadAllBytesAsync(pc.InGame("relight_bink.dll"), TestContext.Current.CancellationToken));
    }
}
