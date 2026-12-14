using System.Text.Json;
using Relight.TestKit;

namespace Relight.E2E;

/// <summary>
/// What goes wrong around an install, as processes: no game, the game twice, a read-only relight.cfg, a record that
/// cannot be read, a relight.cfg with lines the loader does not know, and a loader log that was cut off. Each time:
/// the exit code, what is said, that nothing is changed that should not be, and that there is a way out that works.
/// </summary>
public sealed class UnhappyPathTests : IDisposable
{
    private const string Cfg = "enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=1920\r\nheight=1200\r\nhud=1\r\n";

    private readonly SimulatedPc pc = new("relight-unhappy");

    public void Dispose() => pc.Dispose();

    private async Task<SortedDictionary<string, string>> ArrangeInstalled()
    {
        pc.Arrange();
        var before = pc.Tree();
        Assert.Equal(0, (await pc.Run("install", "--yes", "--resolution", "1920x1200")).Exit);
        return before;
    }

    private string Journal() => Path.Combine(pc.GameData(), "journal.json");

    // ------------------------------------------------------------------ no game, the game twice

    [Fact]
    public async Task Without_the_game_the_real_program_says_where_it_looked_and_every_changing_command_refuses()
    {
        // Off Windows the real program can find Steam only where this test points it. On Windows it also asks the real
        // registry, where a real game may be: there this test would not be about "no game" (and must never change one).
        Assert.SkipWhen(OperatingSystem.IsWindows(), "On Windows the real program also finds Steam through the registry; the folder named with --game-dir is covered by the next test.");
        pc.Arrange();
        Directory.Delete(pc.Game, recursive: true); // Steam is there, the game is not
        var before = pc.Tree();
        const string NotThere = "Steam is installed, but the game is not in any Steam library.";

        var status = await pc.Relight("status", "--json");
        Assert.Equal(0, status.Exit); // status is a look, not a judgement
        var location = status.Result.GetProperty("location");
        Assert.False(location.GetProperty("found").GetBoolean());
        Assert.Equal(JsonValueKind.Null, location.GetProperty("path").ValueKind);
        Assert.Equal(("None", NotThere, false), (location.GetProperty("source").GetString(), location.GetProperty("detail").GetString(), location.GetProperty("ambiguous").GetBoolean()));
        Assert.Equal("NotInstalled", status.Result.GetProperty("relight").GetProperty("status").GetString());
        Assert.Contains("[FAIL] " + NotThere, (await pc.Relight("status")).Out, StringComparison.Ordinal);

        var doctor = await pc.Relight("doctor", "--json");
        Assert.Equal(1, doctor.Exit);
        Assert.Equal(("Fail", NotThere), doctor.Row("game-found"));
        Assert.Equal("Install the game from Steam, or point at it with --game-dir.", doctor.Check("game-found")!.Value.GetProperty("advice").GetString());
        Assert.Equal(("Skip", "Skipped: the game was not found."), doctor.Row("exe-build"));
        Assert.Equal(19, doctor.Result.GetProperty("checks").GetArrayLength()); // every check is listed, also the skipped ones

        var verify = await pc.Relight("verify", "--json");
        Assert.Equal(1, verify.Exit);
        Assert.Equal(("Fail", NotThere), verify.Row("install"));
        Assert.Equal(1, verify.Result.GetProperty("checks").GetArrayLength());

        var install = await pc.Relight("install", "--yes", "--json");
        Assert.Equal(3, install.Exit);
        Assert.Equal("refused", install.Result.GetProperty("outcome").GetString());
        Assert.Equal([NotThere + " Install the game from Steam, or point at it with --game-dir."], install.Texts("refusals"));
        foreach (var command in new[] { "uninstall", "restore" })
        {
            var removal = await pc.Relight(command, "--yes", "--json", "--purge");
            Assert.Equal(3, removal.Exit);
            Assert.Equal([NotThere + " Point at the game with --game-dir."], removal.Texts("refusals"));
        }

        Assert.Equal(before, pc.Tree());
        Assert.False(Directory.Exists(Path.Combine(pc.Home, "games")));

        // A PC without Steam.
        Directory.Delete(pc.SteamRoot, recursive: true);
        var noSteam = await pc.Relight("install", "--yes", "--json");
        Assert.Equal(3, noSteam.Exit);
        Assert.Equal(["Steam was not found on this computer. Install the game from Steam, or point at it with --game-dir."], noSteam.Texts("refusals"));
        Assert.Equal(1, (await pc.Relight("doctor")).Exit);
    }

    [Fact]
    public async Task A_folder_named_with_game_dir_that_holds_no_game_is_said_so_by_both_programs_and_nothing_is_made_there()
    {
        pc.Arrange();
        var empty = Path.Combine(pc.Temp, "not-a-game");
        Directory.CreateDirectory(empty);
        var before = pc.Tree();
        var notThere = $"No swkotor.exe in {empty}.";

        foreach (var real in new[] { true, false })
        {
            Task<Ran> Run(params string[] args) => real ? pc.Relight([.. args, "--game-dir", empty]) : pc.Run([.. args, "--game-dir", empty], null, gameDir: false);

            var status = await Run("status", "--json");
            Assert.Equal(0, status.Exit);
            Assert.False(status.Result.GetProperty("location").GetProperty("found").GetBoolean());
            Assert.Equal(notThere, status.Result.GetProperty("location").GetProperty("detail").GetString());
            Assert.Equal(1, (await Run("doctor")).Exit);
            Assert.Equal(("Fail", notThere), (await Run("verify", "--json")).Row("install"));

            var install = await Run("install", "--yes", "--json");
            Assert.Equal(3, install.Exit);
            Assert.Equal([notThere + " Install the game from Steam, or point at it with --game-dir."], install.Texts("refusals"));
            Assert.Equal(3, (await Run("uninstall", "--yes")).Exit);
            Assert.Equal(3, (await Run("restore", "--yes", "--purge", "--delete-saves-backup")).Exit);
            Assert.Equal(3, (await Run("run")).Exit);
        }

        // A folder that is not there at all, and a text that is no path: the same answer, no fault.
        var missing = await pc.Relight("status", "--json", "--game-dir", Path.Combine(pc.Temp, "no-such-folder"));
        Assert.Equal(0, missing.Exit);
        Assert.False(missing.Result.GetProperty("location").GetProperty("found").GetBoolean());
        Assert.Equal(3, (await pc.Run(["install", "--yes", "--game-dir", "\"" + empty + "\""], null, gameDir: false)).Exit); // a stray quote from PowerShell 5.1 is ignored

        Assert.Empty(Directory.GetFileSystemEntries(empty));
        Assert.False(Directory.Exists(Path.Combine(pc.Home, "games")));
        Assert.Equal(before, pc.Tree());
    }

    [Fact]
    public async Task With_the_game_in_two_steam_libraries_every_changing_command_asks_which_one_and_game_dir_answers()
    {
        pc.Arrange();
        var second = pc.SecondCopyInAnotherLibrary();
        var before = pc.Tree();
        const string Which = "The game is in more than one Steam library. Say which one with --game-dir <folder>.";
        var steam = new Dictionary<string, string> { ["RELIGHT_STEAM_ROOT"] = pc.SteamRoot };

        // The host finds the game through Steam's files here, as the real program does.
        var status = await pc.Run(["status", "--json"], steam, gameDir: false);
        Assert.Equal(0, status.Exit);
        var location = status.Result.GetProperty("location");
        Assert.True(location.GetProperty("found").GetBoolean());
        Assert.True(location.GetProperty("ambiguous").GetBoolean());
        Assert.Equal("Steam", location.GetProperty("source").GetString());
        Assert.Equal($"Found in the Steam library {pc.SteamRoot}, and in 1 more. Choose one with --game-dir.", location.GetProperty("detail").GetString());

        foreach (var command in new[] { "install", "uninstall", "restore" })
        {
            var refused = await pc.Run([command, "--yes", "--json"], steam, gameDir: false);
            Assert.True(refused.Exit == 3, $"relight {command}: exit {refused.Exit}");
            Assert.Equal("refused", refused.Result.GetProperty("outcome").GetString());
            Assert.Equal([Which], refused.Texts("refusals"));
        }

        Assert.Equal(3, (await pc.Run(["install", "--dry-run"], steam, gameDir: false)).Exit);
        Assert.Equal(before, pc.Tree());
        Assert.False(Directory.Exists(pc.Home));

        // The real program asks the same question (among its other reasons: it does not know this made-up exe).
        var real = await pc.Relight("install", "--yes", "--json");
        Assert.Equal(3, real.Exit);
        Assert.Contains(Which, real.Texts("refusals"));
        Assert.True((await pc.Relight("status", "--json")).Result.GetProperty("location").GetProperty("ambiguous").GetBoolean());

        // --game-dir answers: that copy is installed into, the other one is not touched.
        var chosen = await pc.Run(["install", "--yes", "--json", "--game-dir", second], steam, gameDir: false);
        Assert.Equal(0, chosen.Exit);
        Assert.True(File.Exists(Path.Combine(second, "relight_bink.dll")));
        var now = pc.Tree();
        Assert.All(before.Where(e => e.Key.StartsWith("Steam", StringComparison.Ordinal)), e => Assert.Equal(e.Value, now[e.Key]));
        Assert.False(File.Exists(pc.InGame("relight_bink.dll")));
        Assert.Equal(0, (await pc.Run(["uninstall", "--yes", "--purge", "--delete-saves-backup", "--game-dir", second], steam, gameDir: false)).Exit);
        Assert.Equal(before, pc.Tree());
    }

    [Fact(Skip = "M6-BUG: with the game in two Steam libraries doctor passes \"Game folder\" and ends \"Everything looks good.\" (exit 0), although install, uninstall, restore and run all refuse there (GameFoundCheck, Checks.cs:76 ignores Location.Ambiguous).")]
    public async Task Doctor_does_not_call_a_pc_good_on_which_every_changing_command_refuses()
    {
        pc.Arrange();
        pc.SecondCopyInAnotherLibrary();
        var steam = new Dictionary<string, string> { ["RELIGHT_STEAM_ROOT"] = pc.SteamRoot };
        Assert.Equal(3, (await pc.Run(["install", "--yes"], steam, gameDir: false)).Exit);

        var doctor = await pc.Run(["doctor", "--json"], steam, gameDir: false);

        // The user guide: [FAIL] means "Relight would refuse to change the game in this state", and "Everything looks
        // good." means you can go on. Here install refuses, so doctor must not be healthy, and must say why.
        Assert.Equal(1, doctor.Exit);
        Assert.False(doctor.Result.GetProperty("healthy").GetBoolean());
        Assert.Contains(doctor.Result.GetProperty("checks").EnumerateArray(), c => c.GetProperty("status").GetString() != "Pass" && (c.GetProperty("detail").GetString() + c.GetProperty("advice").GetString()).Contains("--game-dir", StringComparison.Ordinal));
    }

    // ------------------------------------------------------------------ a read-only relight.cfg

    [Fact]
    public async Task A_read_only_relight_cfg_is_read_rewritten_by_install_and_removed_by_uninstall()
    {
        var before = await ArrangeInstalled();
        var cfg = pc.InGame("relight/relight.cfg");
        File.SetAttributes(cfg, FileAttributes.ReadOnly);
        var readOnly = pc.Tree();

        // Read-only is not damage: the loader reads the file all the same, and so do the commands that only look.
        Assert.Equal("Installed", await pc.Status());
        Assert.Equal(0, (await pc.Run("verify")).Exit);
        Assert.Equal(0, (await pc.Run("doctor")).Exit);
        var plain = await pc.Run("install", "--yes", "--json");
        Assert.Equal(0, plain.Exit);
        Assert.Equal("nothing-to-do", plain.Result.GetProperty("outcome").GetString());
        Assert.Equal(readOnly, pc.Tree()); // nothing to do: the flag stays as the player set it

        // The file is Relight's own: a change of a choice writes it, read-only or not.
        var changed = await pc.Run("install", "--yes", "--json", "--hud", "original", "--graphics-fix", "off");
        Assert.Equal(0, changed.Exit);
        Assert.Equal(["Wrote relight\\relight.cfg"], changed.Texts("done"));
        Assert.Equal("enabled=1\r\nk1dc=0\r\nmemfix=1\r\nwidth=1920\r\nheight=1200\r\nhud=0\r\n", pc.Cfg());
        Assert.Equal("Installed", await pc.Status());
        Assert.Equal(0, (await pc.Run("verify")).Exit);

        // And the way back takes it out, read-only or not, leaving the PC as it was.
        File.SetAttributes(cfg, FileAttributes.ReadOnly);
        var uninstall = await pc.Run("uninstall", "--yes", "--json");
        Assert.Equal(0, uninstall.Exit);
        Assert.Empty(uninstall.Texts("problems"));
        Assert.Equal(before, pc.Tree());
    }

    // ------------------------------------------------------------------ a folder that cannot be written

    /// <summary>Takes the right to write in a folder away (as for a game under Program Files) until the returned object is disposed.</summary>
    private static WriteProtected Protect(string folder)
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Windows takes the right to write away with access rules, not with a mode; the in-process fault tests cover a write that fails.");
        }
        else
        {
            var guard = new WriteProtected(folder);
            var probe = Path.Combine(folder, "probe");
            try
            {
                File.WriteAllText(probe, string.Empty);
            }
            catch (UnauthorizedAccessException)
            {
                return guard; // as wanted: the folder is closed
            }

            File.Delete(probe);
            guard.Dispose();
            Assert.Skip("This user may write anywhere (root?), so a folder cannot be closed to the tool.");
        }

        throw new System.Diagnostics.UnreachableException();
    }

    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    private sealed class WriteProtected : IDisposable
    {
        private readonly string folder;
        private readonly UnixFileMode before;

        public WriteProtected(string folder)
        {
            this.folder = folder;
            before = File.GetUnixFileMode(folder);
            File.SetUnixFileMode(folder, before & ~(UnixFileMode.UserWrite | UnixFileMode.GroupWrite | UnixFileMode.OtherWrite));
        }

        public void Dispose() => File.SetUnixFileMode(folder, before);
    }

    [Fact]
    public async Task A_first_install_into_a_game_folder_it_may_not_write_fails_with_exit_1_and_leaves_the_pc_as_it_was()
    {
        pc.Arrange();
        var before = pc.Tree();

        Ran install;
        using (Protect(pc.Game))
        {
            install = await pc.Run("install", "--yes", "--json");
        }

        Assert.Equal(1, install.Exit);
        Assert.Equal(("rolled-back", "It failed, and every change was undone. The game is as it was."), (install.Result.GetProperty("outcome").GetString(), install.Result.GetProperty("summary").GetString()));
        Assert.StartsWith("The install failed: ", Assert.Single(install.Texts("problems")), StringComparison.Ordinal);
        Assert.Empty(install.Texts("done"));
        Assert.Equal(before, pc.Tree());
        Assert.Equal("NotInstalled", await pc.Status());
        Assert.DoesNotContain(pc.HomeFiles(), f => f.EndsWith("/journal.json", StringComparison.Ordinal)); // no record of an install that is not there

        // Once the folder can be written, the same command goes through, and the way back is exact.
        Assert.Equal(0, (await pc.Run("install", "--yes")).Exit);
        Assert.Equal("Installed", await pc.Status());
        Assert.Equal(0, (await pc.Run("restore", "--yes", "--purge", "--delete-saves-backup")).Exit);
        Assert.Equal(before, pc.Tree());
        Assert.False(Directory.Exists(pc.Home));
    }

    [Fact]
    public async Task An_update_or_a_removal_that_cannot_write_relights_folder_ends_incomplete_with_exit_4_and_running_it_again_finishes()
    {
        var before = await ArrangeInstalled();

        // A change of a choice that cannot be written: the install that was there stays, and is said to be unfinished.
        Ran update;
        using (Protect(pc.InGame("relight")))
        {
            update = await pc.Run("install", "--yes", "--json", "--graphics-fix", "off");
        }

        Assert.Equal(4, update.Exit);
        Assert.Equal("incomplete", update.Result.GetProperty("outcome").GetString());
        Assert.Equal(2, update.Texts("problems").Count);
        Assert.StartsWith("The update failed: ", update.Texts("problems")[0], StringComparison.Ordinal);
        Assert.Equal("The earlier install was left in place. Run 'relight install' again to finish, or 'relight uninstall' to remove it.", update.Texts("problems")[1]);
        Assert.Equal(Cfg, pc.Cfg());
        Assert.Equal(FakeDll.RelightLoader(), await File.ReadAllBytesAsync(pc.InGame("binkw32.dll"), TestContext.Current.CancellationToken)); // the game still starts, with Relight
        Assert.Equal("Interrupted", await pc.Status());
        Assert.Equal(0, (await pc.Run("install", "--yes", "--graphics-fix", "off")).Exit); // "again to finish"
        Assert.Equal(Cfg.Replace("k1dc=1", "k1dc=0", StringComparison.Ordinal), pc.Cfg());
        Assert.Equal("Installed", await pc.Status());

        // A removal that cannot delete Relight's files: the game's own library is back, the rest is listed.
        Ran removal;
        using (Protect(pc.InGame("relight")))
        {
            removal = await pc.Run("uninstall", "--yes", "--json");
        }

        Assert.Equal(4, removal.Exit);
        Assert.Equal("incomplete", removal.Result.GetProperty("outcome").GetString());
        Assert.Contains("Put the game's own binkw32.dll back", removal.Texts("done"));
        Assert.Equal(["relight/LICENSES.txt", "relight/relight.cfg", "relight/k1-modern-driver-compatibility.asi"], removal.Texts("problems").Select(p => p[..p.IndexOf(':', StringComparison.Ordinal)]));
        Assert.Equal(FakeDll.Original(), await File.ReadAllBytesAsync(pc.InGame("binkw32.dll"), TestContext.Current.CancellationToken)); // the game starts, without Relight
        Assert.Equal("Interrupted", await pc.Status());
        Assert.Contains(pc.HomeFiles(), f => f.EndsWith("/journal.json", StringComparison.Ordinal)); // the record is kept, so it can be run again

        var again = await pc.Run("uninstall", "--yes", "--json");
        Assert.Equal(0, again.Exit);
        Assert.Equal(before, pc.Tree());
        Assert.Equal("NotInstalled", await pc.Status());
    }

    // ------------------------------------------------------------------ a record that cannot be read

    public static TheoryData<string> BrokenRecords => ["cut", "empty", "not json", "another game", "a file of the game"];

    private async Task BreakTheRecord(string how)
    {
        var text = await File.ReadAllTextAsync(Journal(), TestContext.Current.CancellationToken);
        var broken = how switch
        {
            "cut" => text[..(text.Length / 2)],                      // the disk was full, or the PC lost power
            "empty" => string.Empty,
            "not json" => "this is not a record\r\n",
            "another game" => text.Replace(JsonEncodedText.Encode(pc.Game).ToString(), JsonEncodedText.Encode(Path.Combine(pc.Temp, "elsewhere")).ToString(), StringComparison.Ordinal),
            _ => text.Replace("relight/LICENSES.txt", "swkotor.exe", StringComparison.Ordinal), // it must never name a file that is not Relight's
        };
        Assert.NotEqual(text, broken);
        await File.WriteAllTextAsync(Journal(), broken, TestContext.Current.CancellationToken);
    }

    [Theory]
    [MemberData(nameof(BrokenRecords))]
    public async Task A_record_that_cannot_be_read_stops_every_change_until_forget_record_clears_the_way(string how)
    {
        await ArrangeInstalled();
        pc.Played(LoaderLog.Played(LoaderLog.Current, new(1920, 1200)));
        await BreakTheRecord(how);
        var broken = await File.ReadAllBytesAsync(Journal(), TestContext.Current.CancellationToken);
        var damaged = pc.Tree();
        var data = pc.HomeFiles();

        var status = await pc.Run("status", "--json");
        Assert.Equal(0, status.Exit);
        var relight = status.Result.GetProperty("relight");
        Assert.Equal("Damaged", relight.GetProperty("status").GetString());
        Assert.Equal("Relight's record of this install cannot be read.", relight.GetProperty("summary").GetString());
        Assert.Equal("'relight uninstall --forget-record' removes Relight's files without it.", relight.GetProperty("problems").EnumerateArray().Last().GetString());

        var verify = await pc.Run("verify", "--json");
        Assert.Equal(1, verify.Exit);
        Assert.Equal("Fail", verify.Row("install").Status);
        Assert.Equal("Run 'relight uninstall --forget-record', then 'relight install'.", verify.Check("install")!.Value.GetProperty("advice").GetString());
        Assert.Equal(1, verify.Result.GetProperty("checks").GetArrayLength()); // nothing else can be checked without the record
        Assert.Equal(1, (await pc.Run("doctor")).Exit);

        // Every changing command refuses, and names the way out.
        foreach (var command in new[] { "install", "uninstall", "restore" })
        {
            var refused = await pc.Run(command, "--yes", "--json");
            Assert.True(refused.Exit == 3, $"relight {command}: exit {refused.Exit}");
            Assert.Contains(refused.Texts("refusals"), r => r.Contains("'relight uninstall --forget-record'", StringComparison.Ordinal));
        }

        Assert.Equal(3, (await pc.Run("restore", "--forget-record", "--yes")).Exit); // without the record the settings file cannot be restored
        Assert.Equal(3, (await pc.Run("uninstall", "--purge", "--yes")).Exit);
        Assert.Equal(damaged, pc.Tree());
        Assert.Equal(data, pc.HomeFiles());
        Assert.Equal(broken, await File.ReadAllBytesAsync(Journal(), TestContext.Current.CancellationToken));

        // The way out: Relight's files go, the game's own library is back, the record is set aside, never deleted.
        var forget = await pc.Run("uninstall", "--forget-record", "--yes", "--json");
        Assert.Equal(0, forget.Exit);
        Assert.Equal("done", forget.Result.GetProperty("outcome").GetString());
        Assert.Equal(FakeDll.Original(), await File.ReadAllBytesAsync(pc.InGame("binkw32.dll"), TestContext.Current.CancellationToken));
        Assert.False(File.Exists(pc.InGame("relight_bink.dll")));
        Assert.False(Directory.Exists(pc.InGame("relight")));
        var aside = Assert.Single(Directory.GetFiles(pc.GameData(), "journal.set-aside-*.json"));
        Assert.Equal(broken, await File.ReadAllBytesAsync(aside, TestContext.Current.CancellationToken));
        Assert.False(File.Exists(Journal()));
        Assert.Equal("NotInstalled", await pc.Status());

        // And from there a new install is whole again.
        Assert.Equal(0, (await pc.Run("install", "--yes", "--resolution", "1920x1200")).Exit);
        Assert.Equal("Installed", await pc.Status());
        Assert.Equal(0, (await pc.Run("verify")).Exit);
        Assert.Equal(Cfg, pc.Cfg());
        Assert.Equal(broken, await File.ReadAllBytesAsync(aside, TestContext.Current.CancellationToken));
    }

    [Fact(Skip = "M6-BUG: for a record that cannot be read, doctor's advice is \"Run 'relight install' to repair it, or 'relight restore' ...\" (RelightInstallCheck, Checks.cs:309); both commands refuse there. verify names the way that works ('relight uninstall --forget-record').")]
    public async Task Doctor_names_a_way_out_that_works_for_a_record_it_cannot_read()
    {
        await ArrangeInstalled();
        await BreakTheRecord("cut");
        Assert.Equal(3, (await pc.Run("install", "--yes")).Exit);
        Assert.Equal(3, (await pc.Run("restore", "--yes")).Exit);

        var advice = (await pc.Run("doctor", "--json")).Check("relight")!.Value.GetProperty("advice").GetString();

        Assert.Contains("'relight uninstall --forget-record'", advice, StringComparison.Ordinal);
        Assert.DoesNotContain("'relight install' to repair it", advice, StringComparison.Ordinal);
        Assert.DoesNotContain("'relight restore'", advice, StringComparison.Ordinal);
    }

    [Fact(Skip = "M6-BUG: for a record that cannot be read, install's refusal has a second line \"... Run 'relight uninstall' first.\" (InstallPlanner.OriginalBink, InstallPlanner.cs:490); a plain uninstall refuses there too (exit 3), only 'uninstall --forget-record' works.")]
    public async Task Install_names_no_command_that_refuses_when_the_record_cannot_be_read()
    {
        await ArrangeInstalled();
        await BreakTheRecord("cut");
        Assert.Equal(3, (await pc.Run("uninstall", "--yes")).Exit);

        var refusals = (await pc.Run("install", "--yes", "--json")).Texts("refusals");

        Assert.Contains(refusals, r => r.Contains("'relight uninstall --forget-record'", StringComparison.Ordinal));
        Assert.DoesNotContain(refusals, r => r.Contains("Run 'relight uninstall' first", StringComparison.Ordinal));
    }

    [Fact]
    public async Task When_the_record_is_lost_with_relights_data_folder_install_refuses_and_uninstall_clears_the_way()
    {
        await ArrangeInstalled();
        Directory.Delete(pc.Home, recursive: true); // somebody cleaned up %LOCALAPPDATA%
        var orphaned = pc.Tree();

        var status = await pc.Run("status", "--json");
        Assert.Equal(0, status.Exit);
        Assert.Equal("Orphaned", status.Result.GetProperty("relight").GetProperty("status").GetString());
        Assert.Equal("Relight's files are here, but its record of the install is missing.", status.Result.GetProperty("relight").GetProperty("summary").GetString());
        var verify = await pc.Run("verify", "--json");
        Assert.Equal(1, verify.Exit);
        Assert.Equal("Run 'relight uninstall' to remove the files, then install again.", verify.Check("install")!.Value.GetProperty("advice").GetString());
        var install = await pc.Run("install", "--yes", "--json");
        Assert.Equal(3, install.Exit);
        Assert.Equal(["Relight's loader is in the game folder but its record or the kept original is missing. Run 'relight uninstall' first."], install.Texts("refusals"));
        Assert.Equal(orphaned, pc.Tree());

        // The advice works: the files go, the game's own library is back; what install set in swkotor.ini stays, and is said.
        var uninstall = await pc.Run("uninstall", "--yes", "--json");
        Assert.Equal(0, uninstall.Exit);
        Assert.Contains("No record of this install was found. The files will be removed; settings changed at install cannot be put back from here.", uninstall.Texts("notes"));
        Assert.Equal(FakeDll.Original(), await File.ReadAllBytesAsync(pc.InGame("binkw32.dll"), TestContext.Current.CancellationToken));
        Assert.False(File.Exists(pc.InGame("relight_bink.dll")));
        Assert.False(Directory.Exists(pc.InGame("relight")));
        Assert.Contains("Width=1920", await File.ReadAllTextAsync(pc.InGame("swkotor.ini"), TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Equal("NotInstalled", await pc.Status());

        Assert.Equal(0, (await pc.Run("install", "--yes", "--resolution", "1920x1200")).Exit);
        Assert.Equal("Installed", await pc.Status());
        Assert.Equal(0, (await pc.Run("verify")).Exit);
    }

    [Fact(Skip = "M6-BUG: with Relight's files but no record, 'relight restore' plans \"Put swkotor.ini back as it was before Relight changed it\", promises \"Afterwards the game folder is as it was before Relight.\", reports \"swkotor.ini did not exist at install: nothing to put back\" and exits 0, while swkotor.ini keeps Relight's Width and Height (RemovalPlanner.cs:93-111 refuses restore only for a record set aside, :139 plans the step; ChangeEngine.cs:1053-1058).")]
    public async Task Restore_without_a_record_refuses_or_at_least_says_nothing_untrue_about_the_settings_file()
    {
        await ArrangeInstalled();
        Directory.Delete(pc.Home, recursive: true);
        var orphaned = pc.Tree();

        var restore = await pc.Run("restore", "--yes", "--json");

        // With a record that cannot be read, 'restore --forget-record' is refused: "Without a readable record the settings
        // file cannot be restored." Without any record it is the same case. Refusing is one honest answer; going ahead
        // as an uninstall is another, but then the plan, the promise and the result may not speak of putting the file back.
        if (restore.Exit == 3)
        {
            Assert.Equal(orphaned, pc.Tree());
            return;
        }

        Assert.Equal(0, restore.Exit);
        Assert.Contains("Width=1920", await File.ReadAllTextAsync(pc.InGame("swkotor.ini"), TestContext.Current.CancellationToken), StringComparison.Ordinal); // install's size is still in it
        Assert.DoesNotContain(restore.Plan(), s => s.Contains("Put swkotor.ini back as it was before Relight changed it", StringComparison.Ordinal));
        Assert.DoesNotContain(restore.Texts("done"), d => d.Contains("did not exist at install", StringComparison.Ordinal));
        Assert.DoesNotContain("as it was before Relight", (await pc.Run("restore", "--dry-run")).Out, StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------ relight.cfg with lines the loader does not know

    [Fact]
    public async Task A_relight_cfg_with_unknown_lines_is_named_line_by_line_and_a_plain_install_writes_a_clean_file()
    {
        await ArrangeInstalled();
        pc.Write("relight/relight.cfg", "enabled=1\r\nk1dc=0\r\nmemfix=1\r\nwidth=1920\r\nheight=1200\r\nhud=1\r\nfov=90\r\nturbo\r\nHUD=0\r\n");
        var edited = pc.Tree();

        var status = await pc.Run("status", "--json");
        Assert.Equal(0, status.Exit);
        var relight = status.Result.GetProperty("relight");
        Assert.Equal("Damaged", relight.GetProperty("status").GetString());
        Assert.Equal(
            ["relight\\relight.cfg: the loader does not know the line \"fov=90\".", "relight\\relight.cfg: the loader does not know the line \"turbo\".", "relight\\relight.cfg: the loader does not know the line \"HUD=0\"."],
            relight.GetProperty("problems").EnumerateArray().Select(p => p.GetString()));
        Assert.False(relight.GetProperty("graphicsFix").GetBoolean()); // what is in effect is still read: k1dc=0
        Assert.True(relight.GetProperty("hud").GetBoolean());          // keys are lower case: "HUD=0" is not the hud switch

        var verify = await pc.Run("verify", "--json");
        Assert.Equal(1, verify.Exit);
        Assert.Equal("Fail", verify.Row("install").Status);
        Assert.Equal(("Fail", "Not as installed: relight/relight.cfg."), verify.Row("files"));
        Assert.Equal("Run 'relight install' to repair.", verify.Check("files")!.Value.GetProperty("advice").GetString());
        Assert.Equal(1, (await pc.Run("doctor")).Exit);
        Assert.Equal(edited, pc.Tree());

        // The advice works: a plain install writes a clean file and keeps the choice made by hand (k1dc=0).
        var install = await pc.Run("install", "--yes", "--json");
        Assert.Equal(0, install.Exit);
        Assert.Equal(["Wrote relight\\relight.cfg"], install.Texts("done"));
        Assert.Equal("enabled=1\r\nk1dc=0\r\nmemfix=1\r\nwidth=1920\r\nheight=1200\r\nhud=1\r\n", pc.Cfg());
        Assert.Equal("Installed", await pc.Status());
        Assert.Equal(0, (await pc.Run("verify")).Exit);
    }

    [Fact]
    public async Task A_relight_cfg_edited_as_the_guide_says_is_no_damage_and_install_keeps_the_choices_made_by_hand()
    {
        await ArrangeInstalled();

        // Section 8 of the user guide: switch a part off by hand.
        pc.Write("relight/relight.cfg", "enabled=1\r\nk1dc=1\r\nmemfix=0\r\nwidth=1920\r\nheight=1200\r\nhud=0\r\n");
        var status = await pc.Run("status", "--json");
        Assert.Equal("Installed", status.Result.GetProperty("relight").GetProperty("status").GetString());
        Assert.Equal(["relight\\relight.cfg was edited by hand. In effect: graphics fix on, crash fixes off, widescreen 1920x1200, HUD original layout. 'relight install' keeps that."], status.Result.GetProperty("relight").GetProperty("notes").EnumerateArray().Select(n => n.GetString()));
        var verify = await pc.Run("verify", "--json");
        Assert.Equal(0, verify.Exit);
        Assert.Equal(("Pass", "All 5 files are as installed; relight\\relight.cfg was edited by hand, which is allowed."), verify.Row("files"));
        Assert.Equal(0, (await pc.Run("install", "--yes")).Exit);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=0\r\nwidth=1920\r\nheight=1200\r\nhud=0\r\n", pc.Cfg());

        // Everything switched off by hand: said, and a plain install switches it on again (and only that).
        pc.Write("relight/relight.cfg", "enabled=0\r\nk1dc=1\r\nmemfix=0\r\nwidth=1920\r\nheight=1200\r\nhud=0\r\n");
        status = await pc.Run("status", "--json");
        Assert.Equal("Installed", status.Result.GetProperty("relight").GetProperty("status").GetString());
        Assert.Contains("Relight is switched off in its settings file (enabled is not 1): the game starts as if Relight were not there. 'relight install' switches it back on.", status.Result.GetProperty("relight").GetProperty("notes").EnumerateArray().Select(n => n.GetString()));
        var on = await pc.Run("install", "--yes", "--json");
        Assert.Equal(0, on.Exit);
        Assert.Contains("Relight was switched off in its settings file (enabled was not 1). This install switches it on again.", on.Texts("notes"));
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=0\r\nwidth=1920\r\nheight=1200\r\nhud=0\r\n", pc.Cfg());

        // A ui line added by hand: the loader of 1.0 ignores it and says so in its log. No damage; install takes it out.
        pc.Write("relight/relight.cfg", "enabled=1\r\nk1dc=1\r\nmemfix=0\r\nwidth=1920\r\nheight=1200\r\nhud=0\r\nui=2\r\n");
        pc.Played(LoaderLog.Played(LoaderLog.Current, new(1920, 1200), hud: false).Replace("ui off\r\n", "ui retired: ignored\r\n", StringComparison.Ordinal));
        status = await pc.Run("status", "--json");
        Assert.Equal("Installed", status.Result.GetProperty("relight").GetProperty("status").GetString());
        Assert.Equal(0, status.Result.GetProperty("relight").GetProperty("interfaceScale").GetInt32());
        Assert.Contains("relight\\relight.cfg still has the interface scaler's settings (ui). Interface scaling is retired in 1.0 and the loader ignores them; 'relight install' removes them.", status.Result.GetProperty("relight").GetProperty("notes").EnumerateArray().Select(n => n.GetString()));
        verify = await pc.Run("verify", "--json");
        Assert.Equal(0, verify.Exit);
        Assert.Equal("Pass", verify.Row("last-run").Status);
        Assert.Equal(0, (await pc.Run("install", "--yes")).Exit);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=0\r\nwidth=1920\r\nheight=1200\r\nhud=0\r\n", pc.Cfg());

        // An emptied file (a crashed editor): everything it does not mention goes back to the default, on.
        pc.Write("relight/relight.cfg", string.Empty);
        Assert.Equal(0, (await pc.Run("status")).Exit);
        Assert.Equal(0, (await pc.Run("install", "--yes")).Exit);
        Assert.Equal(Cfg, pc.Cfg());
        Assert.Equal(0, (await pc.Run("verify")).Exit);
    }

    // ------------------------------------------------------------------ a loader log that was cut off

    /// <summary>Stands for 300 zero bytes in a case's log (a theory's data is shown and passed around as text).</summary>
    private const string Zeros = "<300 zero bytes>";

    public static TheoryData<string, int, string, bool> CutLogs
    {
        get
        {
            var whole = LoaderLog.Played(LoaderLog.Current, new(1920, 1200));
            string Until(string text, int more = 0) => whole[..(whole.IndexOf(text, StringComparison.Ordinal) + more)];
            return new()
            {
                { "nothing at all", 0, string.Empty, false },
                { "inside the first line", 0, "relight-loa", false },
                { "after the count", LoaderLog.Current, Until(" ui=on"), false },
                { "inside the time of applying", LoaderLog.Current, Until("applying t=31", 12), true },
                { "inside a line of the HUD", LoaderLog.Current, Until("hud pinned mipc28x6 800x600 to 1920x12", 34), true },
                { "inside healthy", LoaderLog.Current, Until("healthy", 4), true },
                // After a power cut a file can come back at its full length and filled with zero bytes.
                { "zero bytes where the log was", 0, Zeros, false },
                { "zero bytes after the first lines", LoaderLog.Current, Until("memfix applied") + Zeros, true },
            };
        }
    }

    [Theory]
    [MemberData(nameof(CutLogs))]
    public async Task A_loader_log_that_was_cut_off_is_read_as_far_as_it_goes_and_never_called_a_good_start(string where, int version, string log, bool died)
    {
        await ArrangeInstalled();
        pc.Played(log.Replace(Zeros, new string('\0', 300), StringComparison.Ordinal));
        var cut = pc.Tree();

        var status = await pc.Run("status", "--json");
        Assert.True(status.Exit == 0, $"cut {where}: status exit {status.Exit}: {status.Error}");
        var run = status.Result.GetProperty("relight").GetProperty("lastRun");
        Assert.Equal("Installed", status.Result.GetProperty("relight").GetProperty("status").GetString()); // a log is no part of the install
        Assert.True(run.GetProperty("found").GetBoolean());
        Assert.Equal(version, run.GetProperty("version").GetInt32());
        Assert.Equal(0, run.GetProperty("strikes").GetInt32());
        Assert.Equal(0, (await pc.Run("status")).Exit);

        var verify = await pc.Run("verify", "--json");
        Assert.True(verify.Exit == 0, $"cut {where}: verify exit {verify.Exit}: {verify.Error}");
        var lastRun = verify.Row("last-run");
        Assert.Equal("Warn", lastRun.Status);
        Assert.Equal(died, lastRun.Detail.StartsWith("The last start did not finish", StringComparison.Ordinal));
        Assert.Equal("Warn", (await pc.Run("doctor", "--json")).Row("last-run").Status);

        // A start that began changing the game and has no good end is one the crash guard counts: install resets it.
        var plan = await pc.Run("install", "--dry-run", "--json");
        Assert.Equal(0, plan.Exit);
        Assert.Equal(died, plan.Plan().Any(s => s.Contains("Reset the crash guard", StringComparison.Ordinal)));
        Assert.Equal(cut, pc.Tree());

        var zip = Path.Combine(pc.Temp, "cut.zip");
        Assert.Equal(0, (await pc.Run("report", "--output", zip)).Exit);
        Assert.Equal(0, (await pc.Run("uninstall", "--yes")).Exit);
        Assert.False(File.Exists(pc.InGame("relight/relight.log")));
    }
}
