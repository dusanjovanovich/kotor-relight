using Relight.Core.Changes;
using Relight.Core.Doctor;
using Relight.Core.Games;
using Relight.Core.Ports;
using Relight.TestKit;

namespace Relight.Core.Tests;

/// <summary>
/// Interface scaling is removed (M11, loader 12), but earlier versions left it behind: the scaler's ui, uifonts and
/// uirows in relight.cfg (1.0.0-rc.8, ADR 0018; 1.1.0-rc.1, ADR 0019), and the scaler's lines in a log of loader 11
/// or of loaders 7 and older. Such a folder is read sanely, the keys are legacy keys with no effect, the crash guard's
/// twin still judges an old log as the loader's guard does, and a plain install takes the keys out.
/// </summary>
public class OlderScalerTests
{
    private const string Qhd = "enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=2560\r\nheight=1440\r\nhud=1\r\n";

    private static string Cfg(FakeGame game) => game.Files.File.ReadAllText(game.InGame("relight/relight.cfg"));

    /// <summary>The test kit's stand-in for loader 11, the loader 1.1.0-rc.1 installed.</summary>
    private const int Loader11 = 11;

    /// <summary>
    /// A PC whose screen runs at 2560x1440, with Relight installed there as 1.1.0-rc.1 left it ('--ui-scale on'), its own
    /// loader in the game folder; this Relight then carries its usual loader.
    /// </summary>
    private static FakeGame Rc1() => Rc1(out _);

    /// <summary>As <see cref="Rc1()"/>, with the PC as it was before rc.1 was installed.</summary>
    private static FakeGame Rc1(out Dictionary<string, string> before)
    {
        var game = FakeGame.Create();
        game.Display.Connect(new DisplayMode(2560, 1440, 32, 60));
        before = game.Snapshot();
        game.Payload.Replace("loader", FakeDll.RelightLoader(Loader11));
        Assert.Equal(ChangeOutcome.Done, game.Rig().InstallAsRc1().Outcome);
        game.Payload.Replace("loader", FakeDll.RelightLoader());
        Assert.Equal(Qhd + "ui=2\r\nuifonts=1\r\nuirows=1\r\n", Cfg(game));
        return game;
    }

    private const string EarlierLoaderNote = "relight\\relight.cfg has interface settings of an earlier version (ui, uifonts, uirows), and the loader in place is an earlier version's, which may act on them; 'relight install' puts in this version's loader and removes them.";

    private const string NotTakenNote = "relight\\relight.cfg has interface settings of an earlier version that the loader does not take (ui, uifonts, uirows); 'relight install' removes them.";

    private static CheckResult Verify(string log)
    {
        var game = Rc1();
        game.Played(log);
        return LastRun.Check(game.Rig().Inspector.Inspect(null));
    }

    [Theory]
    [InlineData("enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=2560\r\nheight=1440\r\nhud=1\r\nui=2\r\nuifonts=1\r\nuirows=1\r\n")]  // 1.1.0-rc.1 at 2560x1440
    [InlineData("enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=3840\r\nheight=2160\r\nhud=1\r\nui=3\r\nuifonts=1\r\nuirows=1\r\n")]  // 1.1.0-rc.1 at 3840x2160
    [InlineData("enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=1920\r\nheight=1200\r\nui=2\r\nuifonts=1\r\nuirows=1\r\n")]          // 1.0.0-rc.8 at 1920x1200
    [InlineData("enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=1920\r\nheight=1200\r\nhud=0\r\nui=1\r\n")]                          // observe, 1.1.0-rc.1
    [InlineData("enabled=1\r\nk1dc=1\r\nmemfix=0\r\nui=4\r\nuifonts=7\r\nuirows=yes\r\nui\r\n")]                                // no widescreen, values that were never valid
    public void The_interface_keys_of_earlier_versions_are_legacy_keys_with_no_effect(string text)
    {
        var config = LoaderConfig.Parse(text);
        var without = LoaderConfig.Parse(string.Concat(text.Split("\r\n").Where(l => l.Length > 0 && l != "ui" && !l.StartsWith("ui=", StringComparison.Ordinal) && !l.StartsWith("uifonts=", StringComparison.Ordinal) && !l.StartsWith("uirows=", StringComparison.Ordinal)).Select(l => l + "\r\n")));

        // Listed, so the note and the install can name them; never unknown, never held against the file.
        Assert.Contains("ui", config.Present);
        Assert.Empty(config.Unknown);
        Assert.Empty(config.Ignored);
        Assert.True(config.Sound);

        // And they change nothing the loader does, or what the tool says it does.
        Assert.Equal(without.Effective(), config.Effective());
        Assert.Equal(without.Describe(), config.Describe());
        Assert.Equal(without.Wide, config.Wide);
        Assert.Equal(without.Hud, config.Hud);
    }

    [Theory]
    [InlineData("loader 11 in place, its own log", 11, false, false, EarlierLoaderNote)]
    [InlineData("loader 11 in place, a log of loader 10 from before rc.1 was installed", 10, false, false, EarlierLoaderNote)]   // safety review M11
    [InlineData("loader 11 in place, no log", 0, false, false, EarlierLoaderNote)]
    [InlineData("this version's loader in place, a log of loader 11", 11, true, false, NotTakenNote)]
    [InlineData("Steam put the game's own library back", 11, false, true, "relight\\relight.cfg has interface settings of an earlier version (ui, uifonts, uirows); 'relight install' removes them.")]
    public void The_note_on_an_earlier_versions_interface_keys_is_worded_by_the_loader_in_place(string situation, int log, bool ours, bool reverted, string note)
    {
        // Design review finding 6: while loader 11 is installed it does take them; loader 12 does not. The log's first line
        // can be older than the loader on disk, so the file in the game folder decides (safety review M11).
        var game = Rc1();
        var rig = game.Rig();
        if (log != 0)
        {
            game.Played(LoaderLogBuilder.For(log).Wide("2560x1440").Healthy().Exit(95000).ToString());
        }

        if (ours)
        {
            // This version's loader went in by hand, and the record was told so: only the settings file is still rc.1's.
            game.Files.File.WriteAllBytes(game.InGame("binkw32.dll"), FakeDll.RelightLoader());
            var store = rig.Journals;
            var journal = store.Read(rig.Inspector.Inspect(null).Location.Path!)!;
            store.Write(journal with { Ops = [.. journal.Ops.Select(o => o.Kind == OpKind.File && o.Target == GameFiles.Proxy ? o with { After = GameFiles.Fingerprint(FakeDll.RelightLoader()) } : o)] });
        }

        if (reverted)
        {
            game.Files.File.WriteAllBytes(game.InGame("binkw32.dll"), FakeDll.Original());
        }

        var state = rig.Inspector.Inspect(null);

        Assert.True(reverted ? state.Relight.Status == RelightStatus.RevertedBySteam : state.Relight.Status == RelightStatus.Installed, situation);
        Assert.Empty(state.Relight.Problems);
        Assert.Equal([note], state.Relight.Notes);

        // Whatever loader is in place, the install's own note is the same, and the keys go.
        var plan = rig.Planner.Plan(state, new InstallOptions(), "t");
        Assert.Contains("relight\\relight.cfg has interface settings of an earlier version (ui, uifonts, uirows): interface scaling is removed from Relight, and this install takes them out.", plan.Notes);
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(plan).Outcome);
        Assert.Equal(Qhd, Cfg(game));
        Assert.Equal(FakeDll.RelightLoader(), game.Files.File.ReadAllBytes(game.InGame("binkw32.dll")));
        Assert.Empty(rig.Inspector.Inspect(null).Relight.Notes);
        Assert.True(rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t").NothingToDo);
    }

    [Fact]
    public void Without_the_payload_to_compare_with_the_note_does_not_say_which_loader_is_in_place()
    {
        // A build without the loader (a developer build): Relight cannot tell this version's loader from an earlier one,
        // so the note names neither, and the folder still counts as one where an earlier interface may be left.
        var game = Rc1();
        game.Payload.Complete = false;

        var state = game.Rig().Inspector.Inspect(null);

        Assert.Equal(RelightStatus.Installed, state.Relight.Status);
        Assert.Equal(["relight\\relight.cfg has interface settings of an earlier version (ui, uifonts, uirows); 'relight install' removes them."], state.Relight.Notes);
        Assert.True(state.Relight.EarlierInterfaceLeft);
    }

    [Fact]
    public void A_plain_install_over_an_rc8_install_with_its_scaler_removes_the_settings_with_a_note()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.InstallWithRetiredScaling().Outcome);
        Assert.Contains("ui=2\r\nuifonts=1\r\nuirows=1\r\n", Cfg(game), StringComparison.Ordinal);
        var state = rig.Inspector.Inspect(null);
        Assert.Equal(RelightStatus.Installed, state.Relight.Status);
        Assert.Equal([NotTakenNote], state.Relight.Notes);   // the test kit's rc.8 install has this version's loader

        var plan = rig.Planner.Plan(state, new InstallOptions(), "t");

        Assert.Contains(plan.Notes, n => n == "relight\\relight.cfg has interface settings of an earlier version (ui, uifonts, uirows): interface scaling is removed from Relight, and this install takes them out.");
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(plan).Outcome);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=1920\r\nheight=1200\r\nhud=1\r\n", Cfg(game));
        Assert.True(rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t").NothingToDo);
    }

    [Fact]
    public void Interface_keys_added_by_hand_are_no_damage_and_a_plain_install_takes_them_out()
    {
        // A 1.0 or 1.1 user adds ui=2 by hand: no loader since 12 takes it, and install keeps only what it writes itself.
        var game = FakeGame.Create();
        game.Display.Connect(new DisplayMode(2560, 1440, 32, 60));
        Assert.Equal(ChangeOutcome.Done, game.Rig().Install(new InstallOptions(Resolution: ResolutionChoice.Native, CrashFixes: false)).Outcome);
        game.Add("relight/relight.cfg", Cfg(game) + "ui=2\r\nuifonts=1\r\nuirows=1\r\n");
        var state = game.Rig().Inspector.Inspect(null);
        Assert.Equal(RelightStatus.Installed, state.Relight.Status);
        Assert.Equal(
            ["relight\\relight.cfg was edited by hand. In effect: graphics fix on, crash fixes off, widescreen 2560x1440, HUD pinned to the screen edges. 'relight install' keeps that.",
                NotTakenNote],
            state.Relight.Notes);

        Assert.Equal(ChangeOutcome.Done, game.Rig().Install().Outcome);
        Assert.Equal(Qhd.Replace("memfix=1", "memfix=0", StringComparison.Ordinal), Cfg(game));
    }

    private const string Start11 =
        "relight-loader 11 strikes=0 ui=on\r\napplying t=31\r\nk1dc loaded\r\nk1dc nul guard in\r\ngate reached\r\nmemfix applied 4/4 waited=3 ms\r\nsavefix off\r\nwide applied 2560x1440\r\n";

    private const string Scaled11 =
        Start11 + "hud hooks in\r\napplying ui\r\nhud applied\r\nui applied s=2\r\nuirows applied 16/16\r\nuiwrap applied\r\nuifonts applied\r\ngate released held=6 ms\r\ndone\r\n"
        + "layout 0x0A001000 mainmenu8x6\r\npanel 0x0A001000 mainmenu8x6 0,0,800,600 controls=14 scaled\r\nfont fnt_d16x16b scaled\r\n"
        + "layout 0x0A002000 inventory\r\npanel 0x0A002000 inventory 0,0,640,480 controls=37 scaled\r\nhealthy\r\n";

    /// <summary>The words that put a folder right after loader 11's guard took its interface step out: never '--ui-scale' (finding 7).</summary>
    private const string ScalerRemoved = "Interface scaling, an experiment of 1.1.0-rc.1, is removed from Relight: 'relight install' takes its settings out of relight\\relight.cfg, puts in this version's loader and puts the HUD pinning back if it is set up.";

    /// <summary>What verify advises after a session of loader 11 that changed the interface: install, never '--ui-scale'.</summary>
    private const string ScaledSessionAdvice = "Interface scaling, an experiment of 1.1.0-rc.1, is removed from Relight: 'relight install' takes its settings out of relight\\relight.cfg and puts in this version's loader. See relight\\relight.log and logs\\K1DriverCompat.log in the game folder.";

    [Theory]
    [InlineData("")]   // the scaler ran the whole session
    [InlineData("ui stopped: the game is not at the configured size (panel tooltip6x4 0,0,400,300 controls=3); fonts set back: 1\r\n")]   // it stopped itself (rc.1 on the real PC)
    public void A_session_of_loader_11_with_its_scaler_on_is_a_warning_that_install_puts_right(string stoppedLine)
    {
        // Review of M11: rc.1's scaler changed numbers in the game's code that it could not put back (clicks beside the
        // buttons on the real PC), so a session it ran in is not a pass, however it ended.
        var check = Verify(Scaled11 + stoppedLine + "\r\nexit t=95000\r\n");

        Assert.Equal(CheckStatus.Warn, check.Status);
        Assert.Contains("the interface scaling of 1.1.0-rc.1 was on in that session", check.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("panel", check.Detail, StringComparison.Ordinal);
        Assert.Equal(ScaledSessionAdvice, check.Advice);
        Assert.DoesNotContain("--ui-scale", check.Detail + check.Advice, StringComparison.Ordinal);
    }

    [Fact]
    public void After_the_install_it_advises_a_session_of_loader_11_with_its_scaler_is_no_longer_held_against_the_folder()
    {
        // Safety review M11: a session that ended with "exit" leaves the guard alone, so install keeps that log; the
        // advice must not send the user to an install that then has nothing to do.
        var game = Rc1();
        game.Played(Scaled11 + "\r\nexit t=95000\r\n");
        Assert.Equal(ChangeOutcome.Done, game.Rig().Install().Outcome);
        var state = game.Rig().Inspector.Inspect(null);
        Assert.Equal(Loader11, state.Relight.LastRun.Version);
        Assert.True(game.Rig().Planner.Plan(state, new InstallOptions(), "t").NothingToDo);

        var check = LastRun.Check(state);

        Assert.Equal(CheckStatus.Pass, check.Status);
        Assert.Contains("the interface scaling of 1.1.0-rc.1 was on in that session, before this version was installed: the loader in place has none and relight\\relight.cfg no settings for it", check.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("relight install", check.Detail, StringComparison.Ordinal);

        // Either one left behind is enough for the warning: the settings put back by hand.
        game.Add("relight/relight.cfg", Cfg(game) + "ui=2\r\nuifonts=1\r\nuirows=1\r\n");
        Assert.Equal(CheckStatus.Warn, LastRun.Check(game.Rig().Inspector.Inspect(null)).Status);
    }

    [Fact]
    public void A_folder_whose_files_were_not_all_read_is_not_said_to_be_free_of_the_scaler()
    {
        // Safety review M11: an install over rc.1 cut off half way (the loader swap comes last) is Interrupted, and the
        // reader stops before it looks at the loader and relight.cfg: unknown counts as still left.
        var count = 0;
        var probe = Rc1();
        probe.Played(Scaled11 + "\r\nexit t=95000\r\n");
        var probeRig = probe.Rig();
        probeRig.Engine.Checkpoint = _ => count++;
        Assert.Equal(ChangeOutcome.Done, probeRig.Install().Outcome);

        var interrupted = 0;
        for (var crashAt = 0; crashAt < count; crashAt++)
        {
            var game = Rc1();
            game.Played(Scaled11 + "\r\nexit t=95000\r\n");
            var rig = game.Rig();
            var seen = 0;
            rig.Engine.Checkpoint = name => { if (seen++ == crashAt) { throw new SimulatedCrash(name); } };
            Assert.Throws<SimulatedCrash>(() => rig.Install());

            // At every crash point an outcome: cut off before the record says installed, unknown counts as still left
            // (a warning); past it, the loader and relight.cfg are this version's, and the session is said, not held
            // against the folder.
            var state = game.Rig().Inspector.Inspect(null);
            var installed = state.Relight.Status == RelightStatus.Installed;
            interrupted += installed ? 0 : 1;
            Assert.True((installed ? CheckStatus.Pass : CheckStatus.Warn) == LastRun.Check(state).Status, $"crash point {crashAt}, {state.Relight.Status}");
        }

        Assert.True(interrupted > 0);
    }

    [Fact]
    public void A_session_of_loader_11_still_running_is_advised_to_close_the_game_first()
    {
        var game = Rc1();
        game.Played(Scaled11);
        game.Processes.Running.Add("swkotor");

        var check = LastRun.Check(game.Rig().Inspector.Inspect(null));

        Assert.Equal(CheckStatus.Warn, check.Status);
        Assert.StartsWith("Close the game, then: interface scaling, an experiment of 1.1.0-rc.1, is removed from Relight", check.Advice, StringComparison.Ordinal);
    }

    [Fact]
    public void A_stopped_line_marks_loader_11_even_when_the_first_line_cannot_be_read()
    {
        // Only loader 11 wrote "ui stopped:"; "ui applied s=" alone, with no version, may be a loader 7 log.
        var check = Verify("relight-loader x strikes=0 ui=on" + Scaled11[Scaled11.IndexOf("\r\n", StringComparison.Ordinal)..] + "ui stopped: the game is not at the configured size (panel tooltip6x4 0,0,400,300 controls=3); fonts set back: 1\r\n\r\nexit t=95000\r\n");

        Assert.Equal(CheckStatus.Warn, check.Status);
        Assert.Equal(ScaledSessionAdvice, check.Advice);
    }

    [Fact]
    public void A_session_of_loader_11_with_only_its_stopped_line_is_a_warning_too()
    {
        var check = Verify(Start11 + "hud hooks in\r\napplying ui\r\nhud applied\r\nui stopped: the game is not at the configured size (panel tooltip6x4 0,0,400,300 controls=3); fonts set back: 1\r\ngate released held=6 ms\r\ndone\r\nhealthy\r\n\r\nexit t=95000\r\n");

        Assert.Equal(CheckStatus.Warn, check.Status);
        Assert.Equal(ScaledSessionAdvice, check.Advice);
    }

    [Fact]
    public void Loader_11_still_in_place_with_a_clean_settings_file_keeps_a_scaled_session_a_warning()
    {
        // The settings file holds no interface keys any more (taken out by hand), but loader 11 is still the one in the
        // folder: it is the loader that changed the game's code, so the session stays a worry (StateReader: earlierLoader).
        var game = Rc1();
        game.Played(Scaled11 + "\r\nexit t=95000\r\n");
        game.Add("relight/relight.cfg", Qhd);
        var state = game.Rig().Inspector.Inspect(null);
        Assert.Equal(RelightStatus.Installed, state.Relight.Status);

        var check = LastRun.Check(state);

        Assert.Equal(CheckStatus.Warn, check.Status);
        Assert.Contains("the interface scaling of 1.1.0-rc.1 was on in that session: on the one real PC it was tried on, clicks then landed beside the buttons", check.Detail, StringComparison.Ordinal);
        Assert.Equal(ScaledSessionAdvice, check.Advice);
    }

    [Fact]
    public void A_scaled_session_in_a_log_whose_first_line_cannot_be_read_and_with_no_stopped_line_is_an_earlier_versions()
    {
        // "ui applied s=" alone, with no version, may be a loader 7 log: only "ui stopped:" marks loader 11 there.
        var check = Verify("relight-loader x strikes=0 ui=on" + Scaled11[Scaled11.IndexOf("\r\n", StringComparison.Ordinal)..] + "\r\nexit t=95000\r\n");

        Assert.Equal(CheckStatus.Pass, check.Status);
        Assert.Contains("the interface scaling or observing of an earlier version was on (this version of Relight has none; 'relight install' takes its settings out of relight\\relight.cfg)", check.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("1.1.0-rc.1", check.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_session_of_loader_11_that_only_observed_is_said_as_an_earlier_versions()
    {
        // Observing changed nothing in the game: a note, no warning.
        var check = Verify(Start11 + "applying ui\r\nui observing\r\ngate released held=6 ms\r\ndone\r\nhealthy\r\n\r\nexit t=95000\r\n");

        Assert.Equal(CheckStatus.Pass, check.Status);
        Assert.Contains("the interface scaling or observing of an earlier version was on (this version of Relight has none; 'relight install' takes its settings out of relight\\relight.cfg)", check.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_start_of_loader_11_that_died_with_the_scaler_in_says_the_guard_took_out_the_scaler_and_the_hud()
    {
        var check = Verify(Start11 + "hud hooks in\r\napplying ui\r\nhud applied\r\nui applied s=2\r\ngate released held=6 ms\r\ndone\r\n");

        Assert.Equal(CheckStatus.Warn, check.Status);
        Assert.Equal("The last start did not finish after the interface was changed. Relight's crash guard has switched the interface scaling or observing, and the HUD pinning, off; everything else stays on.", check.Detail);
        Assert.Equal(ScalerRemoved + " 'relight report' collects the log of that start first, if you would like to send it.", check.Advice);
    }

    [Fact]
    public void A_session_of_loader_11_with_the_scaler_that_ended_without_exit_keeps_it_off_and_verify_says_so()
    {
        // "healthy", then the game was gone without its "exit" (a crash 5 minutes in, or Task Manager): the guard's
        // ui_session rule (guard.c; tests/contract/guard 46 and 48), which loader 12 still applies to loader 11's log.
        var check = Verify(Scaled11);

        Assert.Equal(CheckStatus.Warn, check.Status);
        Assert.StartsWith("In the last session the game did not close normally (a crash, or it was ended from outside) while the interface was changed.", check.Detail, StringComparison.Ordinal);
        Assert.Equal(ScalerRemoved + " 'relight report' collects the log of that session first, if you would like to send it.", check.Advice);

        // Observing: the same.
        var observed = Verify(Start11 + "applying ui\r\nui observing\r\ngate released held=6 ms\r\ndone\r\nhealthy\r\n");
        Assert.StartsWith("In the last session the game did not close normally", observed.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("--ui-scale", observed.Advice, StringComparison.Ordinal);

        // A game still running is not judged.
        var game = Rc1();
        game.Played(Scaled11);
        game.Processes.Running.Add("swkotor");
        Assert.DoesNotContain("did not close normally", LastRun.Check(game.Rig().Inspector.Inspect(null)).Detail, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, "hud hooks in\r\napplying ui\r\nhud applied\r\nui applied s=2\r\ngate released held=6 ms\r\ndone\r\nhealthy\r\n")]   // guard case 46: no exit
    [InlineData(true, "hud hooks in\r\napplying ui\r\nhud applied\r\nui applied s=2\r\ndone\r\n")]                                     // guard case 49: died
    [InlineData(true, "applying ui\r\nui observing\r\ngate released held=6 ms\r\ndone\r\nhealthy\r\n")]                                  // guard case 48: observing, no exit
    [InlineData(false, "hud hooks in\r\napplying ui\r\nhud applied\r\nui applied s=2\r\ngate released held=6 ms\r\ndone\r\nhealthy\r\n\r\nexit t=95000\r\n")]   // a session that ended well
    public void A_plain_install_after_loader_11s_guard_judged_the_interface_resets_the_guard_and_takes_the_keys_out(bool judged, string rest)
    {
        // The log's first line still says ui=on: only the guard's verdict on this log (NextStart) says off (test review M10).
        var game = Rc1();
        var rig = game.Rig();
        game.Played(Start11 + rest);

        var plan = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t");

        Assert.Equal(judged, plan.ClearGuard);
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(plan).Outcome);
        Assert.Equal(Qhd, Cfg(game));
        Assert.Equal(!judged, game.Files.File.Exists(game.InGame("relight/relight.log")));
    }

    /// <summary>A plain uninstall, planned as the command plans it, from a fresh run of the tool.</summary>
    private static ChangeResult Uninstall(FakeGame game)
    {
        var rig = game.Rig();
        var plan = rig.Removal.Plan(rig.Inspector.Inspect(null), new RemovalOptions(false), "t");
        Assert.Empty(plan.Refusals);
        return rig.Engine.Remove(plan.Journal!, false);
    }

    [Theory]
    [InlineData("")]                        // never started
    [InlineData(Scaled11 + "\r\nexit t=95000\r\n")]   // a session with the scaler that ended well
    [InlineData(Scaled11)]                  // a session with the scaler that the guard holds against the next start
    public void An_rc1_install_with_its_scaler_settings_is_uninstalled_exactly(string log)
    {
        // Review of M11: rc.1's relight.cfg (ui, uifonts, uirows) and its loader 11 go, whatever this version thinks of them.
        var game = Rc1(out var before);
        if (log.Length > 0)
        {
            game.Played(log);
        }

        var result = Uninstall(game);

        Assert.True(result.Outcome == ChangeOutcome.Done, string.Join("; ", result.Problems));
        Assert.Equal(before, game.Snapshot());
        Assert.Equal(FakeDll.Original(), game.Files.File.ReadAllBytes(game.InGame("binkw32.dll")));
    }

    [Fact]
    public void A_crash_at_any_moment_of_a_plain_install_over_rc1_can_still_be_uninstalled_exactly()
    {
        // The plain install that takes rc.1's settings out, resets the guard and swaps loader 11 for this version's,
        // cut off at each of its checkpoints; a new run of the tool then uninstalls.
        var count = 0;
        var probe = Rc1();
        probe.Played(Scaled11);
        var probeRig = probe.Rig();
        var plan = probeRig.Planner.Plan(probeRig.Inspector.Inspect(null), new InstallOptions(), "t");
        Assert.True(plan.ClearGuard);
        probeRig.Engine.Checkpoint = _ => count++;
        Assert.Equal(ChangeOutcome.Done, probeRig.Engine.Install(plan).Outcome);
        Assert.True(count >= 5, $"expected at least 5 checkpoints, saw {count}");

        for (var crashAt = 0; crashAt < count; crashAt++)
        {
            var game = Rc1(out var before);
            game.Played(Scaled11);
            var rig = game.Rig();
            var seen = 0;
            rig.Engine.Checkpoint = name => { if (seen++ == crashAt) { throw new SimulatedCrash(name); } };
            var crash = Assert.Throws<SimulatedCrash>(() => rig.Engine.Install(rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t")));

            var result = Uninstall(game);

            Assert.True(result.Outcome == ChangeOutcome.Done, $"crash at '{crash.Message}': {string.Join("; ", result.Problems)}");
            Assert.Equal(before, game.Snapshot());
            Assert.Equal(FakeDll.Original(), game.Files.File.ReadAllBytes(game.InGame("binkw32.dll")));
        }
    }

    /// <summary>What verify says of a start after loader 11's guard kept the interface off: with the HUD, never as the scaler of loaders 7 and older.</summary>
    private const string Guarded11 = "Graphics fix loaded; Intel driver workaround in: the fix had not compiled its programs yet; crash guards applied; widescreen 2560x1440 in place; the fix reports: hooks installed=28/28 waited=0.345, accepted by the game; HUD not pinned: a start or session with the HUD or the interface changed did not end normally; off until 'relight install' is run (Relight's crash guard left the HUD pinning off; 'relight install' switches it back on, 'relight install --hud original' keeps the game's own layout).";

    /// <summary>The same start with a first line whose version cannot be read: loader 11's HUD words are not read then.</summary>
    private const string Guarded = "Graphics fix loaded; crash guards applied; widescreen 2560x1440 in place; the fix reports: hooks installed=28/28 waited=0.345, accepted by the game.";

    /// <summary>Loader 11's line when its crash guard kept the interface step off (657a593^:native/loader/loader.c:442).</summary>
    private const string UiSkipped11 = "ui skipped: a start or session with the interface changed did not end normally; off until 'relight install --ui-scale on' or 'observe' is run";

    [Theory]
    [InlineData("relight-loader 11 strikes=0 ui=off", true, Guarded11)]
    [InlineData("relight-loader x strikes=0 ui=off", true, Guarded)]   // a first line whose version cannot be read: not taken for an older loader's
    [InlineData("relight-loader x strikes=0 ui=on", false, Guarded)]   // a made-up log: the line without the guard's mark
    public void A_start_after_loader_11s_guard_kept_the_interface_off_never_names_the_removed_option(string header, bool guardMark, string detail)
    {
        var game = Rc1();
        var rig = game.Rig();
        game.Played(header + "\r\napplying t=31\r\nk1dc loaded\r\nk1dc nul guard in\r\ngate reached\r\nmemfix applied 4/4 waited=3 ms\r\nsavefix off\r\nwide applied 2560x1440\r\n"
            + UiSkipped11 + "\r\n" + LoaderLogBuilder.HudSkipped11 + "\r\ngate released held=6 ms\r\ndone\r\nhealthy\r\n\r\nexit t=95000\r\n");
        var state = rig.Inspector.Inspect(null);
        Assert.Equal(guardMark, state.Relight.LastRun.Interface is { SwitchedOff: true });

        var check = LastRun.Check(state);

        // The whole text: loader 11's mark is said with the HUD, never as the scaler of loaders 7 and older (Verifier: < 8).
        Assert.Equal(detail, check.Detail);
        Assert.DoesNotContain("--ui-scale", check.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("--ui-scale", check.Advice ?? string.Empty, StringComparison.Ordinal);
        var plan = rig.Planner.Plan(state, new InstallOptions(), "t");
        Assert.Equal(guardMark, plan.ClearGuard);
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(plan).Outcome);
        Assert.Equal(Qhd, Cfg(game));
        Assert.Equal(!guardMark, game.Files.File.Exists(game.InGame("relight/relight.log")));
    }

    private const string GoodLog7 =
        "relight-loader 3 strikes=0 ui=on\r\nk1dc loaded\r\ngate reached\r\napplying\r\nmemfix applied 4/4 waited=310 ms\r\nwide applied 1920x1200\r\n"
        + "applying ui\r\nui applied s=2\r\nuifonts applied\r\nuirows applied 16/16\r\nuinames applied\r\n"
        + "gate released held=6 ms\r\ndone\r\nlayout 0x0A001000 mainmenu16x12\r\npanel 0x0A001000 0,0,800,600 controls=14 left: not 640x480\r\nfont fnt_d16x16b scaled\r\n"
        + "layout 0x0A002000 inventory\r\npanel 0x0A002000 0,0,640,480 controls=37 scaled\r\npanel 0x0A003000 0,0,640,480 controls=12 scaled\r\n"
        + "panel 0x0A004000 174,210,292,60 controls=3 left: not 640x480\r\nhealthy\r\n";

    [Fact]
    public void The_notes_of_an_older_loaders_scaler_are_still_read()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.InstallWithRetiredScaling();
        game.Played(GoodLog7);

        var state = rig.Inspector.Inspect(null);

        Assert.Null(state.Relight.LastRun.Interface);   // neither the guard's mark nor trouble
        var check = LastRun.Check(state);
        Assert.Equal(CheckStatus.Pass, check.Status);
        Assert.Contains("widescreen 1920x1200 in place; the interface scaling or observing of an earlier version was on", check.Detail, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("relight-loader 3 strikes=0 ui=off\r\nk1dc loaded\r\ngate reached\r\napplying\r\nmemfix applied 4/4 waited=3 ms\r\nwide applied 1920x1200\r\nui skipped: the game did not survive a start with it; off until 'relight install' is run\r\ndone\r\nhealthy\r\n", "the interface scaler was switched off by the crash guard because the game did not survive a start with it")]
    [InlineData("relight-loader 3 strikes=0 ui=on\r\nk1dc loaded\r\ngate missed\r\napplying\r\nmemfix applied 4/4 waited=3 ms\r\nwide not applied: too late, the game had already started (1920x1200)\r\nui not applied: widescreen is not in\r\ndone\r\nexit\r\n", "ui not applied: widescreen is not in")]
    public void Trouble_with_an_older_loaders_scaler_is_reported(string log, string says)
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.InstallWithRetiredScaling();
        game.Played(log);

        var check = LastRun.Check(rig.Inspector.Inspect(null));

        Assert.Equal(CheckStatus.Warn, check.Status);
        Assert.Contains(says, check.Detail, StringComparison.Ordinal);
    }
}
