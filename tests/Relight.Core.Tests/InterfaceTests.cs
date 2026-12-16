using Relight.Core.Changes;
using Relight.Core.Doctor;
using Relight.Core.Games;
using Relight.Core.Ports;
using Relight.TestKit;

namespace Relight.Core.Tests;

/// <summary>
/// Interface scaling, experimental (ADR 0019, loader 11): '--ui-scale on|observe|off', what install writes for the
/// loader, what it refuses, and what verify makes of the loader's interface lines. The scaler of 1.0.0-rc.8 (ADR 0018)
/// still matters in two ways: an install of it is cleaned up, and its log lines are still read.
/// </summary>
public class InterfaceTests
{
    private static InstallOptions On => new(Interface: InterfaceChoice.On);

    private const string Qhd = "enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=2560\r\nheight=1440\r\nhud=1\r\n";

    private static string Cfg(FakeGame game) => game.Files.File.ReadAllText(game.InGame("relight/relight.cfg"));

    private static InstallPlan Plan(FakeGame game, InstallOptions options)
    {
        var rig = game.Rig();
        return rig.Planner.Plan(rig.Inspector.Inspect(null), options, "t");
    }

    /// <summary>A PC whose screen runs at this size, with Relight installed there with widescreen (the HUD pinned).</summary>
    private static FakeGame Installed(int width = 2560, int height = 1440, InstallOptions? options = null)
    {
        var game = FakeGame.Create();
        game.Display.Connect(new DisplayMode(width, height, 32, 60));
        Assert.Equal(ChangeOutcome.Done, game.Rig().Install(options ?? new InstallOptions(Resolution: ResolutionChoice.Native)).Outcome);
        return game;
    }

    [Fact]
    public void The_installer_and_the_loader_agree_on_the_factor_for_each_size()
    {
        var source = File.ReadAllText(Path.Combine(RepoPaths.Root, "native", "loader", "cfg.c")).ReplaceLineEndings("\n");

        Assert.Contains("if (width == 3840) {\n        return 3;\n    }\n    return width == 2560 ? 2 : 0;", source, StringComparison.Ordinal);
        Assert.All(ScreenSize.Allowed, s => Assert.Equal(s.Width switch { 3840 => 3, 2560 => 2, _ => 0 }, s.InterfaceScale));
        Assert.Equal(0, new ScreenSize(2560, 1080).InterfaceScale);   // not on the list: no factor, whatever its width
    }

    [Theory]
    [InlineData(2560, 1440, 2)]
    [InlineData(2560, 1600, 2)]
    [InlineData(3840, 2160, 3)]
    public void On_writes_the_sizes_own_factor_with_text_and_rows_and_uninstall_leaves_no_trace(int width, int height, int factor)
    {
        var game = FakeGame.Create();
        game.Display.Connect(new DisplayMode(width, height, 32, 60));
        var before = game.Snapshot();
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install(new InstallOptions(Resolution: ResolutionChoice.Native)).Outcome);

        var plan = Plan(game, On);

        Assert.Empty(plan.Refusals);
        Assert.Contains(plan.Notes, n => n.StartsWith("INTERFACE SCALING IS EXPERIMENTAL and has not been run in the real game yet.", StringComparison.Ordinal) && n.Contains($"enlarged x{factor}", StringComparison.Ordinal));
        Assert.DoesNotContain(plan.Notes, n => n.Contains("original pixel size", StringComparison.Ordinal));
        Assert.Contains(plan.Steps, s => s.Text.EndsWith($"HUD pinned to the screen edges, interface x{factor} (experimental))", StringComparison.Ordinal));
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(plan).Outcome);
        Assert.Equal($"enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth={width}\r\nheight={height}\r\nhud=1\r\nui={factor}\r\nuifonts=1\r\nuirows=1\r\n", Cfg(game));
        var state = rig.Inspector.Inspect(null);
        Assert.Equal(factor, state.Relight.InterfaceScale);
        Assert.Equal(RelightStatus.Installed, state.Relight.Status);
        Assert.Empty(state.Relight.Problems);

        Assert.Equal(ChangeOutcome.Done, rig.Uninstall().Outcome);
        Assert.Equal(before, game.Snapshot());
    }

    [Fact]
    public void Observe_writes_ui_1_at_any_widescreen_size_even_with_a_first_install()
    {
        var game = FakeGame.Create();   // 1920x1200: a size with no factor yet
        var rig = game.Rig();

        var plan = Plan(game, new InstallOptions(Resolution: ResolutionChoice.Native, Interface: InterfaceChoice.Observe));

        Assert.Empty(plan.Refusals);
        Assert.Contains(plan.Notes, n => n.StartsWith("The interface keeps its size; the loader writes down each panel the game builds", StringComparison.Ordinal));
        Assert.Contains(plan.Notes, n => n.Contains("small and centred", StringComparison.Ordinal));   // it keeps its size, so that is still true
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(plan).Outcome);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=1920\r\nheight=1200\r\nhud=1\r\nui=1\r\n", Cfg(game));
        Assert.Equal(1, rig.Inspector.Inspect(null).Relight.InterfaceScale);
        Assert.EndsWith(", HUD pinned to the screen edges, interface observed", rig.Reader.ReadConfig(rig.Inspector.Inspect(null).Location.Path!)!.Describe(), StringComparison.Ordinal);
    }

    public static TheoryData<int, int, InstallOptions, string> Refusals => new()
    {
        { 1920, 1200, new InstallOptions(Interface: InterfaceChoice.On), "At 1920x1200 no whole-number enlargement fits: interface scaling is set for 2560x1440 and 2560x1600 (x2) and 3840x2160 (x3); 1920x1200 waits for what '--ui-scale observe' shows of the main menu." },
        { 1920, 1080, new InstallOptions(Interface: InterfaceChoice.On), "At 1920x1080 no whole-number enlargement fits: interface scaling is set for 2560x1440 and 2560x1600 (x2) and 3840x2160 (x3); 1920x1200 waits for what '--ui-scale observe' shows of the main menu." },
        { 2560, 1440, new InstallOptions(Interface: InterfaceChoice.On, Hud: HudChoice.Original), "Interface scaling enlarges the HUD too, and pins it to the screen's edges: add --hud pinned." },
        { 2560, 1440, new InstallOptions(Resolution: ResolutionChoice.Off, Interface: InterfaceChoice.On), "'--ui-scale' needs widescreen: add --resolution native (or a size)." },
        { 2560, 1440, new InstallOptions(Resolution: ResolutionChoice.Off, Interface: InterfaceChoice.Observe), "'--ui-scale' needs widescreen: add --resolution native (or a size)." },
    };

    [Theory]
    [MemberData(nameof(Refusals))]
    public void What_the_scaler_cannot_do_is_refused_and_nothing_is_changed(int width, int height, InstallOptions options, string refusal)
    {
        var game = Installed(width, height);
        var before = game.Snapshot();

        Assert.Equal([refusal], Plan(game, options).Refusals);
        Assert.Equal(before, game.Snapshot());
    }

    [Fact]
    public void On_is_refused_with_a_first_install()
    {
        var game = FakeGame.Create();
        game.Display.Connect(new DisplayMode(2560, 1440, 32, 60));
        var before = game.Snapshot();

        Assert.Equal(["Interface scaling cannot be switched on with a first install. Install first and start the game once (with '--ui-scale observe' if you like), then run 'relight install --ui-scale on'."],
            Plan(game, new InstallOptions(Resolution: ResolutionChoice.Native, Interface: InterfaceChoice.On)).Refusals);
        Assert.Equal(before, game.Snapshot());
    }

    [Fact]
    public void On_is_refused_while_a_mod_has_interface_layouts_in_override_but_observe_still_goes_in()
    {
        var game = Installed();
        game.Add("Override/MainMenu8x6.gui", "a mod's layout");
        game.Add("Override/inventory.GUI", "a mod's layout");
        game.Add("Override/readme.txt", "not a layout");

        Assert.Equal(["The game's Override folder has interface layouts from a mod (inventory.GUI, MainMenu8x6.gui). Relight's list of panels is the game's own, so it does not enlarge them. '--ui-scale observe' still works."], Plan(game, On).Refusals);
        Assert.Empty(Plan(game, new InstallOptions(Interface: InterfaceChoice.Observe)).Refusals);
    }

    [Fact]
    public void A_repair_keeps_the_scaler_and_off_or_another_size_takes_it_out()
    {
        var game = Installed();
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install(On).Outcome);
        var scaled = game.Snapshot();

        game.SteamVerify();
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);     // nothing said: keep
        Assert.Equal(scaled, game.Snapshot());
        Assert.True(Plan(game, new InstallOptions()).NothingToDo);

        Assert.Equal(ChangeOutcome.Done, rig.Install(new InstallOptions(Interface: InterfaceChoice.Off)).Outcome);
        Assert.Equal(Qhd, Cfg(game));

        Assert.Equal(ChangeOutcome.Done, rig.Install(On).Outcome);
        game.Display.Connect(new DisplayMode(1920, 1080, 32, 60));
        var smaller = Plan(game, new InstallOptions(Resolution: ResolutionChoice.Exact, Size: new ScreenSize(1920, 1080)));
        Assert.Empty(smaller.Refusals);
        Assert.Contains(smaller.Notes, n => n.StartsWith("The interface goes back to its original size. At 1920x1080 no whole-number enlargement fits", StringComparison.Ordinal));
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(smaller).Outcome);
        Assert.DoesNotContain("ui", Cfg(game), StringComparison.Ordinal);
    }

    [Fact]
    public void A_kept_scaler_does_not_change_its_factor_or_go_over_a_mods_layouts()
    {
        // Safety review M10: a plain install keeps only what was set up and still fits; anything else needs 'on'.
        var game = Installed();
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install(On).Outcome);
        game.Display.Connect(new DisplayMode(3840, 2160, 32, 60));
        var bigger = Plan(game, new InstallOptions(Resolution: ResolutionChoice.Exact, Size: new ScreenSize(3840, 2160)));
        Assert.Empty(bigger.Refusals);
        Assert.Contains("The interface goes back to its original size. At 3840x2160 the factor is x3, not the x2 that was set up: '--ui-scale on' sets the new one.", bigger.Notes);
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(bigger).Outcome);
        Assert.DoesNotContain("ui=", Cfg(game), StringComparison.Ordinal);

        Assert.Equal(ChangeOutcome.Done, rig.Install(On).Outcome);
        Assert.EndsWith("ui=3\r\nuifonts=1\r\nuirows=1\r\n", Cfg(game), StringComparison.Ordinal);
        game.Add("Override/ménu.gui", "a mod's layout, installed after scaling was switched on");
        var plain = Plan(game, new InstallOptions());
        Assert.Empty(plain.Refusals);
        Assert.Contains("The interface goes back to its original size. The game's Override folder has interface layouts from a mod (m?nu.gui). Relight's list of panels is the game's own, so it does not enlarge them. '--ui-scale observe' still works.", plain.Notes);
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(plain).Outcome);
        Assert.DoesNotContain("ui=", Cfg(game), StringComparison.Ordinal);
    }

    [Fact]
    public void The_hud_original_or_widescreen_off_take_a_kept_scaler_out_with_a_note()
    {
        var original = Installed();
        Assert.Equal(ChangeOutcome.Done, original.Rig().Install(On).Outcome);
        var plan = Plan(original, new InstallOptions(Hud: HudChoice.Original));
        Assert.Empty(plan.Refusals);
        Assert.Contains(plan.Notes, n => n == "The interface goes back to its original size. Interface scaling enlarges the HUD too, and pins it to the screen's edges: add --hud pinned.");
        Assert.Equal(ChangeOutcome.Done, original.Rig().Engine.Install(plan).Outcome);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=2560\r\nheight=1440\r\nhud=0\r\n", Cfg(original));

        var narrow = Installed();
        Assert.Equal(ChangeOutcome.Done, narrow.Rig().Install(new InstallOptions(Interface: InterfaceChoice.Observe)).Outcome);
        var off = Plan(narrow, new InstallOptions(Resolution: ResolutionChoice.Off));
        Assert.Contains(off.Notes, n => n == "Widescreen is off, so the interface goes back to its original size, and observing it stops.");
        Assert.Equal(ChangeOutcome.Done, narrow.Rig().Engine.Install(off).Outcome);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\n", Cfg(narrow));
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
        Assert.Equal(0, state.Relight.InterfaceScale);   // ui=2 does not go with 1920x1200 (nor without hud=1) for loader 11

        var plan = rig.Planner.Plan(state, new InstallOptions(), "t");

        Assert.Contains(plan.Notes, n => n == "relight\\relight.cfg has interface settings the loader does not take (ui, uifonts, uirows): this install removes them. 'relight install --ui-scale on' (experimental) sets them anew.");
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(plan).Outcome);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=1920\r\nheight=1200\r\nhud=1\r\n", Cfg(game));
        Assert.True(Plan(game, new InstallOptions()).NothingToDo);
    }

    [Fact]
    public void A_crash_at_any_moment_of_switching_the_scaler_on_or_off_can_still_be_undone_exactly()
    {
        foreach (var (first, second) in new[] { (new InstallOptions(), On), (On, new InstallOptions(Interface: InterfaceChoice.Off)), (On, new InstallOptions(Resolution: ResolutionChoice.Off)) })
        {
            var count = 0;
            var probe = Installed().Rig();
            probe.Install(first);
            probe.Engine.Checkpoint = _ => count++;
            probe.Install(second);
            Assert.True(count > 0);

            for (var crashAt = 0; crashAt < count; crashAt++)
            {
                var game = FakeGame.Create();
                game.Display.Connect(new DisplayMode(2560, 1440, 32, 60));
                var before = game.Snapshot();
                var rig = game.Rig();
                rig.Install(new InstallOptions(Resolution: ResolutionChoice.Native));
                rig.Install(first);
                var seen = 0;
                rig.Engine.Checkpoint = name => { if (seen++ == crashAt) { throw new SimulatedCrash(name); } };
                var crash = Assert.Throws<SimulatedCrash>(() => rig.Install(second));

                var result = game.Rig().Uninstall();

                Assert.True(result.Outcome == ChangeOutcome.Done, $"crash at '{crash.Message}': {string.Join("; ", result.Problems)}");
                Assert.Equal(before, game.Snapshot());
            }
        }
    }

    [Theory]
    [InlineData("width=2560\r\nheight=1440\r\nhud=1\r\nui=2\r\nuifonts=1\r\nuirows=1\r\n", 2, null)]
    [InlineData("width=3840\r\nheight=2160\r\nhud=1\r\nui=3\r\n", 3, null)]
    [InlineData("width=1920\r\nheight=1200\r\nui=1\r\n", 1, null)]
    [InlineData("ui=1\r\n", 0, "ui=1 needs a widescreen size: the interface keeps its original size")]
    [InlineData("width=2560\r\nheight=1440\r\nui=2\r\n", 0, "ui=2 needs hud=1 (the enlarged HUD is pinned to the screen's edges): the interface keeps its original size")]
    [InlineData("width=2560\r\nheight=1440\r\nhud=1\r\nui=3\r\n", 0, "ui=3 does not go with 2560x1440 (that size takes ui=2): the interface keeps its original size")]
    [InlineData("width=1920\r\nheight=1200\r\nhud=1\r\nui=2\r\n", 0, "ui=2 does not go with 1920x1200 (no interface factor fits that size; ui=1 observes): the interface keeps its original size")]
    [InlineData("width=1920\r\nheight=1200\r\nui=1\r\nuifonts=1\r\n", 1, "uifonts and uirows do nothing without an interface factor (ui=2 or 3)")]
    public void A_setting_the_loader_would_not_honour_is_held_against_the_file(string lines, int scale, string? ignored)
    {
        var read = LoaderConfig.Parse("enabled=1\r\nk1dc=1\r\nmemfix=1\r\n" + lines);

        Assert.Equal(scale, read.InterfaceScale);
        Assert.Equal(ignored is null ? [] : [ignored], read.Ignored);
        Assert.Equal(scale >= 2 && lines.Contains("uifonts=1", StringComparison.Ordinal), read.Fonts);
    }

    private static CheckResult Verify(string log, InstallOptions? second = null)
    {
        var game = Installed();
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install(second ?? On).Outcome);
        game.Played(log);
        return LastRun.Check(rig.Inspector.Inspect(null));
    }

    private const string Start11 =
        "relight-loader 11 strikes=0 ui=on\r\napplying t=31\r\nk1dc loaded\r\nk1dc nul guard in\r\ngate reached\r\nmemfix applied 4/4 waited=3 ms\r\nsavefix off\r\nwide applied 2560x1440\r\n";

    private const string Scaled11 =
        Start11 + "hud hooks in\r\napplying ui\r\nhud applied\r\nui applied s=2\r\nuirows applied 16/16\r\nuiwrap applied\r\nuifonts applied\r\ngate released held=6 ms\r\ndone\r\n"
        + "layout 0x0A001000 mainmenu8x6\r\npanel 0x0A001000 mainmenu8x6 0,0,800,600 controls=14 scaled\r\nfont fnt_d16x16b scaled\r\n"
        + "layout 0x0A002000 inventory\r\npanel 0x0A002000 inventory 0,0,640,480 controls=37 scaled\r\npanel 0x0A004000 fade 0,0,640,480 controls=1 left: the census leaves it alone\r\nhealthy\r\n";

    [Fact]
    public void The_scalers_lines_of_loader_11_are_read()
    {
        var check = Verify(Scaled11 + "\r\nexit t=95000\r\n");

        Assert.Equal(CheckStatus.Pass, check.Status);
        Assert.Contains("interface x2 with text: 2 panel(s) enlarged, 1 left at original size", check.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_scaler_that_stopped_is_a_worry_that_names_the_panel()
    {
        var check = Verify(Scaled11 + "ui stopped: its layout is not on the census list (panel mipcmod 0,0,800,600 controls=40); fonts set back: 3\r\n\r\nexit t=95000\r\n");

        Assert.Equal(CheckStatus.Warn, check.Status);
        Assert.Contains("the interface scaling stopped after 2 panel(s): its layout is not on the census list (panel mipcmod 0,0,800,600 controls=40); fonts set back: 3. The rest of that session kept the original size; please send 'relight report'", check.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Observing_counts_the_panels_written_down_but_not_their_controls()
    {
        var log = Start11 + "hud hooks in\r\nhud applied\r\nui observing\r\ngate released held=6 ms\r\ndone\r\n"
            + "ui seen mainmenu8x6 0x0A001000 0,0,800,600 controls=14 flags=0x02 census=main menu\r\nui seen control 0x0A005000 12,20,100,30 screen=2560x1440\r\n"
            + "ui seen mipc28x6 0x0A002000 0,0,800,600 controls=105 flags=0x00 census=hud\r\nhealthy\r\n\r\nexit t=95000\r\n";

        var check = Verify(log, new InstallOptions(Interface: InterfaceChoice.Observe));

        Assert.Equal(CheckStatus.Pass, check.Status);
        Assert.Contains("interface observed: 2 panel(s) written down ('relight report' collects them)", check.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_scaler_set_up_but_not_reported_by_loader_11_is_a_worry()
    {
        var check = Verify(Start11 + "hud hooks in\r\nhud applied\r\ngate released held=6 ms\r\ndone\r\nhealthy\r\n\r\nexit t=95000\r\n");

        Assert.Equal(CheckStatus.Warn, check.Status);
        Assert.Contains("interface x2 was set up but the loader did not report it", check.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_start_that_died_with_the_scaler_in_says_the_guard_took_out_the_scaler_and_the_hud()
    {
        var check = Verify(Start11 + "hud hooks in\r\napplying ui\r\nhud applied\r\nui applied s=2\r\ngate released held=6 ms\r\ndone\r\n");

        Assert.Equal(CheckStatus.Warn, check.Status);
        Assert.Equal("The last start did not finish after the interface was changed. Relight's crash guard has switched the interface scaling or observing, and the HUD pinning, off; everything else stays on.", check.Detail);
        Assert.StartsWith("Interface scaling is experimental: 'relight install' keeps it off and pins the HUD again; 'relight install --ui-scale on' tries it again.", check.Advice, StringComparison.Ordinal);
    }

    [Fact]
    public void Install_resets_the_crash_guard_and_leaves_the_scaler_off_until_it_is_asked_for_again()
    {
        var game = Installed();
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install(On).Outcome);
        game.Add("relight/relight.log", "relight-loader 11 strikes=0 ui=off\r\napplying t=31\r\nmemfix applied 4/4 waited=3 ms\r\nui skipped: a start or session with the interface changed did not end normally; off until 'relight install --ui-scale on' or 'observe' is run\r\ndone\r\nhealthy\r\n");

        var plan = Plan(game, new InstallOptions());

        // A plain install (the general advice after a guard stop) does not put the experiment back (safety review M10).
        Assert.True(plan.ClearGuard);
        Assert.Contains("The crash guard switched the interface scaling off after a start that did not end well: this install leaves it off. '--ui-scale on' tries it again.", plan.Notes);
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(plan).Outcome);
        Assert.False(game.Files.File.Exists(game.InGame("relight/relight.log")));
        Assert.DoesNotContain("ui=", Cfg(game), StringComparison.Ordinal);
        Assert.Contains("hud=1\r\n", Cfg(game), StringComparison.Ordinal);

        // Named, it goes in again.
        game.Add("relight/relight.log", "relight-loader 11 strikes=0 ui=off\r\napplying t=31\r\nui skipped: a start or session with the interface changed did not end normally; off until 'relight install --ui-scale on' or 'observe' is run\r\ndone\r\nhealthy\r\nexit t=90000\r\n");
        var again = Plan(game, On);
        Assert.True(again.ClearGuard);
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(again).Outcome);
        Assert.EndsWith("ui=2\r\nuifonts=1\r\nuirows=1\r\n", Cfg(game), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, "hud hooks in\r\napplying ui\r\nhud applied\r\nui applied s=2\r\ngate released held=6 ms\r\ndone\r\nhealthy\r\n")]   // guard case 46: no exit
    [InlineData(false, "hud hooks in\r\napplying ui\r\nhud applied\r\nui applied s=2\r\ndone\r\n")]                                     // guard case 49: died
    [InlineData(true, "applying ui\r\nui observing\r\ngate released held=6 ms\r\ndone\r\nhealthy\r\n")]                                  // guard case 48: observing, no exit
    public void A_plain_install_after_the_guard_judged_the_interface_leaves_it_off(bool observe, string rest)
    {
        // The log's first line still says ui=on: only the guard's verdict on this log (NextStart) says off (test review M10).
        var game = Installed();
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install(observe ? new InstallOptions(Interface: InterfaceChoice.Observe) : On).Outcome);
        game.Played(Start11 + rest);

        var plan = Plan(game, new InstallOptions());

        Assert.True(plan.ClearGuard);
        Assert.Contains(observe
            ? "The crash guard switched the interface observing off after a start that did not end well: this install leaves it off. '--ui-scale observe' tries it again."
            : "The crash guard switched the interface scaling off after a start that did not end well: this install leaves it off. '--ui-scale on' tries it again.", plan.Notes);
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(plan).Outcome);
        Assert.Equal(Qhd, Cfg(game));
    }

    [Fact]
    public void A_plain_install_does_not_switch_on_a_scaler_added_to_the_settings_file_by_hand()
    {
        // A 1.0 user adds ui=2 by hand (loader 10 ignored it); a plain install of 1.1 must not turn the experiment on
        // because the file says so (differential review M10). Relight keeps only what it wrote itself.
        var game = Installed();
        game.Add("relight/relight.cfg", Qhd + "ui=2\r\nuifonts=1\r\nuirows=1\r\n");
        Assert.Contains("relight\\relight.cfg was edited by hand. In effect: graphics fix on, crash fixes on, widescreen 2560x1440, HUD pinned to the screen edges, interface x2 (experimental). A plain 'relight install' takes the interface scaling out (an experiment, set only by Relight); 'relight install --ui-scale on' sets it.",
            game.Rig().Inspector.Inspect(null).Relight.Notes);

        var plan = Plan(game, new InstallOptions());

        Assert.Empty(plan.Refusals);
        Assert.Contains("relight\\relight.cfg asks for the interface enlarged x2, but the file was changed since Relight wrote it: this install leaves the interface as the game draws it. '--ui-scale on' sets it.", plan.Notes);
        Assert.Equal(ChangeOutcome.Done, game.Rig().Engine.Install(plan).Outcome);
        Assert.Equal(Qhd, Cfg(game));

        // Written by Relight, the same file is kept as it is.
        Assert.Equal(ChangeOutcome.Done, game.Rig().Install(On).Outcome);
        Assert.True(Plan(game, new InstallOptions()).NothingToDo);

        // Kept, but the Override folder cannot be listed now: a mod's layouts cannot be ruled out, so it goes.
        game.Add("Override/readme.txt", "a mod's notes");
        var faults = new Faults();
        faults.Unreadable.Add(game.InGame("Override"));
        var rig = game.Rig(faults);
        Assert.Contains("The interface goes back to its original size. The game's Override folder cannot be read, so Relight cannot tell whether a mod changes the panels: it does not enlarge them. Check the folder's permissions; '--ui-scale observe' still works.",
            rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t").Notes);

        // Another line edited by hand (the crash fixes off): the hand edit is kept, the scaling is not.
        game.Add("relight/relight.cfg", Cfg(game).Replace("memfix=1", "memfix=0", StringComparison.Ordinal));
        plan = Plan(game, new InstallOptions());
        Assert.Contains("relight\\relight.cfg asks for the interface enlarged x2, but the file was changed since Relight wrote it: this install leaves the interface as the game draws it. '--ui-scale on' sets it.", plan.Notes);
        Assert.Equal(ChangeOutcome.Done, game.Rig().Engine.Install(plan).Outcome);
        Assert.Equal(Qhd.Replace("memfix=1", "memfix=0", StringComparison.Ordinal), Cfg(game));
    }

    [Fact]
    public void Mod_layout_names_are_shown_in_printable_ascii_and_at_most_three()
    {
        var game = Installed();
        game.Add("Override/a\u00e9.gui", "a mod's layout");   // allowed in a Windows name, not ASCII
        game.Add("Override/t\u202eab.gui", "a mod's layout");  // right-to-left override: turns the text around
        game.Add("Override/x~.gui", "a mod's layout");
        game.Add("Override/z.gui", "a mod's layout");

        Assert.Equal(["The game's Override folder has interface layouts from a mod (a?.gui, t?ab.gui, x~.gui, ...). Relight's list of panels is the game's own, so it does not enlarge them. '--ui-scale observe' still works."], Plan(game, On).Refusals);
    }

    [Fact]
    public void An_override_folder_that_cannot_be_listed_is_not_taken_for_one_without_mod_layouts()
    {
        var game = Installed();
        game.Add("Override/readme.txt", "a mod's notes");
        var faults = new Faults();
        faults.Unreadable.Add(game.InGame("Override"));
        var rig = game.Rig(faults);

        var on = rig.Planner.Plan(rig.Inspector.Inspect(null), On, "t");
        Assert.Equal(["The game's Override folder cannot be read, so Relight cannot tell whether a mod changes the panels: it does not enlarge them. Check the folder's permissions; '--ui-scale observe' still works."], on.Refusals);
        Assert.Empty(rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(Interface: InterfaceChoice.Observe), "t").Refusals);
    }

    [Fact]
    public void A_session_still_running_is_not_judged_and_observe_not_reported_is_a_worry()
    {
        var game = Installed();
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install(On).Outcome);
        game.Played(Start11 + "hud hooks in\r\napplying ui\r\nhud applied\r\nui applied s=2\r\ngate released held=6 ms\r\ndone\r\nhealthy\r\n");
        game.Processes.Running.Add("swkotor");
        var running = LastRun.Check(rig.Inspector.Inspect(null));
        Assert.DoesNotContain("did not close normally", running.Detail, StringComparison.Ordinal);

        var observed = Verify(Start11 + "hud hooks in\r\nhud applied\r\ngate released held=6 ms\r\ndone\r\nhealthy\r\n\r\nexit t=95000\r\n", new InstallOptions(Interface: InterfaceChoice.Observe));
        Assert.Equal(CheckStatus.Warn, observed.Status);
        Assert.Contains("observing the interface was set up but the loader did not report it", observed.Detail, StringComparison.Ordinal);

        // Widescreen did not go in: the interface could not have been, and that is not said twice.
        var narrow = Verify(Start11.Replace("wide applied 2560x1440\r\n", string.Empty, StringComparison.Ordinal) + "gate released held=6 ms\r\ndone\r\nhealthy\r\n\r\nexit t=95000\r\n");
        Assert.Contains("widescreen 2560x1440 was set up but the loader did not report it", narrow.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("interface x2 was set up", narrow.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_session_with_the_scaler_that_ended_without_exit_keeps_it_off_and_verify_says_so()
    {
        // "healthy", then the game was gone without its "exit" (a crash 5 minutes in, or Task Manager): the guard's
        // ui_session rule (guard.c; tests/contract/guard 46 and 48).
        var log = Start11 + "hud hooks in\r\napplying ui\r\nhud applied\r\nui applied s=2\r\ngate released held=6 ms\r\ndone\r\nhealthy\r\n";
        var check = Verify(log);

        Assert.Equal(CheckStatus.Warn, check.Status);
        Assert.StartsWith("In the last session the game did not close normally (a crash, or it was ended from outside) while the interface was changed.", check.Detail, StringComparison.Ordinal);
        Assert.StartsWith("Interface scaling is experimental: 'relight install' keeps it off", check.Advice, StringComparison.Ordinal);

        // Observing: the advice names observe.
        var observed = Verify(Start11 + "applying ui\r\nui observing\r\ngate released held=6 ms\r\ndone\r\nhealthy\r\n", new InstallOptions(Interface: InterfaceChoice.Observe));
        Assert.StartsWith("In the last session the game did not close normally", observed.Detail, StringComparison.Ordinal);
        Assert.StartsWith("Observing the interface is experimental: 'relight install' keeps it off and pins the HUD again; 'relight install --ui-scale observe' tries it again.", observed.Advice, StringComparison.Ordinal);
    }

    private const string GoodLog7 =
        "relight-loader 3 strikes=0 ui=on\r\nk1dc loaded\r\ngate reached\r\napplying\r\nmemfix applied 4/4 waited=310 ms\r\nwide applied 1920x1200\r\n"
        + "applying ui\r\nui applied s=2\r\nuifonts applied\r\nuirows context 0x006B4FA9: 00 00 00 00 00 00 00 68 38 00 00 00\r\nuirows applied 16/16\r\nuinames applied\r\n"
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
        var ui = state.Relight.LastRun.Interface;

        Assert.NotNull(ui);
        Assert.True(ui is { Scale: 2, Fonts: true, Rows: true, SwitchedOff: false, PanelsScaled: 2, Problem: null, Observing: false, PanelsSeen: 0, Stopped: null });
        Assert.Equal(2, ui.PanelsLeft["not 640x480"]);
        var check = LastRun.Check(state);
        Assert.Equal(CheckStatus.Pass, check.Status);
        Assert.Contains("interface x2 with text: 2 panel(s) enlarged, 2 left at original size", check.Detail, StringComparison.Ordinal);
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

    [Fact]
    public void A_long_log_with_many_panel_lines_is_still_read_whole()
    {
        var game = Installed();
        var rig = game.Rig();
        rig.Install(On);
        var log = new System.Text.StringBuilder("relight-loader 11 strikes=0 ui=on\r\napplying t=31\r\napplying ui\r\nui applied s=2\r\n");
        for (var i = 0; i < 500; i++)
        {
            log.Append(System.Globalization.CultureInfo.InvariantCulture, $"panel 0x{i:X8} inventory 0,0,640,480 controls=9 scaled\r\n");
        }

        game.Add("relight/relight.log", log.Append("healthy\r\n").ToString());

        Assert.Equal(500, rig.Inspector.Inspect(null).Relight.LastRun.Interface!.PanelsScaled);
    }
}
