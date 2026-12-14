using Relight.Core.Changes;
using Relight.Core.Doctor;
using Relight.Core.Games;
using Relight.Core.Ports;
using Relight.TestKit;

namespace Relight.Core.Tests;

/// <summary>
/// Milestone M4, first wave: the --ui-scale option and what the loader reports about it. Interface scaling is retired
/// for 1.0 (1.0.0-rc.9, ADR 0018): '--ui-scale auto' is refused and install removes the scaler's settings. The scaler's
/// log lines are still read (dormant code, kept for a later interface-scaling milestone), so their tests stay.
/// </summary>
public class InterfaceTests
{
    private static InstallOptions Scaled => new(Resolution: ResolutionChoice.Native, Interface: InterfaceChoice.Auto);

    private static string Cfg(FakeGame game) => game.Files.File.ReadAllText(game.InGame("relight/relight.cfg"));

    private static InstallPlan Plan(FakeGame game, InstallOptions options)
    {
        var rig = game.Rig();
        return rig.Planner.Plan(rig.Inspector.Inspect(null), options, "t");
    }

    [Fact]
    public void Ui_scale_auto_is_refused_as_retired_and_install_never_writes_the_scalers_settings()
    {
        var laptop = FakeGame.Create();
        var before = laptop.Snapshot();
        var rig = laptop.Rig();

        Assert.Equal([GameFiles.UiScaleRetired], Plan(laptop, Scaled).Refusals);
        Assert.Equal([GameFiles.UiScaleRetired], Plan(laptop, new InstallOptions(Interface: InterfaceChoice.Auto)).Refusals);
        Assert.Equal(laptop.Snapshot(), before);

        Assert.Equal(ChangeOutcome.Done, rig.Install(new InstallOptions(Resolution: ResolutionChoice.Native, Interface: InterfaceChoice.Off)).Outcome);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=1920\r\nheight=1200\r\nhud=1\r\n", Cfg(laptop));
        Assert.Equal(0, rig.Inspector.Inspect(null).Relight.InterfaceScale);

        var monitor = FakeGame.Create();
        monitor.Display.Connect(new DisplayMode(3840, 2160, 32, 60));
        Assert.Equal(ChangeOutcome.Done, monitor.Rig().Install(new InstallOptions(Resolution: ResolutionChoice.Native)).Outcome);
        Assert.DoesNotContain("ui", Cfg(monitor), StringComparison.Ordinal);
        Assert.Equal(4, new ScreenSize(3840, 2160).InterfaceScale);   // dormant: what a later scaler would use
        Assert.Equal(2, new ScreenSize(1920, 1080).InterfaceScale);
    }

    [Fact]
    public void A_plain_install_over_an_install_with_the_scaler_removes_it_with_a_note()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.InstallWithRetiredScaling().Outcome);
        Assert.Contains("ui=2\r\nuifonts=1\r\nuirows=1\r\n", Cfg(game), StringComparison.Ordinal);
        var state = rig.Inspector.Inspect(null);
        Assert.Equal(RelightStatus.Installed, state.Relight.Status);
        Assert.Equal(0, state.Relight.InterfaceScale);
        Assert.Contains(state.Relight.Notes, n => n == "relight\\relight.cfg still has the interface scaler's settings (ui, uifonts, uirows). Interface scaling is retired in 1.0 and the loader ignores them; 'relight install' removes them.");

        var plan = rig.Planner.Plan(state, new InstallOptions(), "t");

        Assert.False(plan.NothingToDo);
        Assert.Contains(plan.Notes, n => n == "Interface scaling is retired in 1.0 (it enlarged the text but not every screen, so labels vanished): this install removes ui, uifonts, uirows from relight\\relight.cfg.");
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(plan).Outcome);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=1920\r\nheight=1200\r\nhud=1\r\n", Cfg(game));
        Assert.DoesNotContain(rig.Inspector.Inspect(null).Relight.Notes, n => n.Contains("interface scaler", StringComparison.Ordinal));
        Assert.True(Plan(game, new InstallOptions()).NothingToDo);
    }

    [Fact]
    public void Ui_scale_off_and_widescreen_off_remove_the_scalers_settings_too()
    {
        var off = FakeGame.Create();
        off.Rig().InstallWithRetiredScaling();
        Assert.Equal(ChangeOutcome.Done, off.Rig().Install(new InstallOptions(Interface: InterfaceChoice.Off)).Outcome);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=1920\r\nheight=1200\r\nhud=1\r\n", Cfg(off));
        Assert.Equal("1920x1200", off.Rig().Inspector.Inspect(null).Relight.Wide);

        var narrow = FakeGame.Create();
        narrow.Rig().InstallWithRetiredScaling();
        Assert.Equal(ChangeOutcome.Done, narrow.Rig().Install(new InstallOptions(Resolution: ResolutionChoice.Off)).Outcome);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\n", Cfg(narrow));
    }

    [Fact]
    public void The_plan_no_longer_offers_interface_scaling()
    {
        var plan = Plan(FakeGame.Create(), new InstallOptions(Resolution: ResolutionChoice.Native));

        Assert.DoesNotContain(plan.Notes, n => n.Contains("--ui-scale", StringComparison.Ordinal) || n.Contains("EXPERIMENTAL", StringComparison.Ordinal));
        Assert.Contains(plan.Notes, n => n == "The game's menus keep their original pixel size: at 1920x1200 they are small and centred.");
        Assert.DoesNotContain(plan.Steps, s => s.Text.Contains("interface", StringComparison.Ordinal));
    }

    [Fact]
    public void A_crash_at_any_moment_of_removing_the_scalers_settings_can_still_be_undone_exactly()
    {
        foreach (var second in new[] { new InstallOptions(), new InstallOptions(Interface: InterfaceChoice.Off), new InstallOptions(Resolution: ResolutionChoice.Off) })
        {
            var count = 0;
            var probe = FakeGame.Create().Rig();
            probe.InstallWithRetiredScaling();
            probe.Engine.Checkpoint = _ => count++;
            probe.Install(second);
            Assert.True(count > 0);

            for (var crashAt = 0; crashAt < count; crashAt++)
            {
                var game = FakeGame.Create();
                var before = game.Snapshot();
                var rig = game.Rig();
                rig.InstallWithRetiredScaling();
                var seen = 0;
                rig.Engine.Checkpoint = name => { if (seen++ == crashAt) { throw new SimulatedCrash(name); } };
                var crash = Assert.Throws<SimulatedCrash>(() => rig.Install(second));

                var result = game.Rig().Uninstall();

                Assert.True(result.Outcome == ChangeOutcome.Done, $"crash at '{crash.Message}': {string.Join("; ", result.Problems)}");
                Assert.Equal(before, game.Snapshot());
            }
        }
    }

    private const string GoodLog =
        "relight-loader 3 strikes=0 ui=on\r\nk1dc loaded\r\ngate reached\r\napplying\r\nmemfix applied 4/4 waited=310 ms\r\nwide applied 1920x1200\r\n"
        + "applying ui\r\nui applied s=2\r\nuifonts applied\r\nuirows context 0x006B4FA9: 00 00 00 00 00 00 00 68 38 00 00 00\r\nuirows applied 16/16\r\nuinames applied\r\n"
        + "gate released held=6 ms\r\ndone\r\nlayout 0x0A001000 mainmenu16x12\r\npanel 0x0A001000 0,0,800,600 controls=14 left: not 640x480\r\nfont fnt_d16x16b scaled\r\n"
        + "layout 0x0A002000 inventory\r\npanel 0x0A002000 0,0,640,480 controls=37 scaled\r\npanel 0x0A003000 0,0,640,480 controls=12 scaled\r\n"
        + "panel 0x0A004000 174,210,292,60 controls=3 left: not 640x480\r\nhealthy\r\n";

    [Fact]
    public void The_loaders_notes_about_the_interface_are_read()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.InstallWithRetiredScaling();
        game.Add("relight/relight.log", GoodLog);
        game.Add("logs/K1DriverCompat.log", "hooks installed=28/28 waited=0.345\ncapability ati_fragment_shader=accepted\n");

        var state = rig.Inspector.Inspect(null);
        var ui = state.Relight.LastRun.Interface;

        Assert.NotNull(ui);
        Assert.True(ui is { Scale: 2, Fonts: true, Rows: true, SwitchedOff: false, PanelsScaled: 2, Problem: null });
        Assert.Equal(2, ui.PanelsLeft["not 640x480"]);
        var check = LastRun.Check(state);
        Assert.Equal(CheckStatus.Pass, check.Status);
        Assert.Contains("interface x2 with text: 2 menu(s) enlarged, 2 panel(s) left at original size", check.Detail, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("relight-loader 3 strikes=0 ui=off\r\nk1dc loaded\r\ngate reached\r\napplying\r\nmemfix applied 4/4 waited=3 ms\r\nwide applied 1920x1200\r\nui skipped: the game did not survive a start with it; off until 'relight install' is run\r\ndone\r\nhealthy\r\n", "the interface scaler was switched off by the crash guard because the game did not survive a start with it; interface scaling is retired in 1.0, and 'relight install' removes its settings and resets the guard.")]
    [InlineData("relight-loader 3 strikes=0 ui=on\r\nk1dc loaded\r\ngate missed\r\napplying\r\nmemfix applied 4/4 waited=3 ms\r\nwide not applied: too late, the game had already started (1920x1200)\r\nui not applied: widescreen is not in\r\ndone\r\nexit\r\n", "ui not applied: widescreen is not in")]
    public void Trouble_with_the_scaler_is_reported(string log, string says)
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.InstallWithRetiredScaling();
        game.Add("relight/relight.log", log);
        game.Add("logs/K1DriverCompat.log", "hooks installed=28/28 waited=0.345\ncapability ati_fragment_shader=accepted\n");

        var check = LastRun.Check(rig.Inspector.Inspect(null));

        Assert.Equal(CheckStatus.Warn, check.Status);
        Assert.Contains(says, check.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_scaler_set_up_but_not_reported_is_no_worry_now_that_it_is_retired()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.InstallWithRetiredScaling();
        game.Add("relight/relight.log", "relight-loader 3 strikes=0 ui=on\r\nk1dc loaded\r\ngate reached\r\napplying\r\nmemfix applied 4/4 waited=3 ms\r\nwide applied 1920x1200\r\ndone\r\nexit\r\n");
        game.Add("logs/K1DriverCompat.log", "hooks installed=28/28 waited=0.345\ncapability ati_fragment_shader=accepted\n");

        var check = LastRun.Check(rig.Inspector.Inspect(null));

        Assert.Equal(CheckStatus.Pass, check.Status);
        Assert.DoesNotContain("interface", check.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Install_resets_the_crash_guard_that_switched_the_scaler_off_and_removes_the_scaler()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.InstallWithRetiredScaling();
        game.Add("relight/relight.log", "relight-loader 3 strikes=0 ui=off\r\napplying\r\nmemfix applied 4/4 waited=3 ms\r\nui skipped: x\r\ndone\r\nhealthy\r\n");

        var plan = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t");

        Assert.True(plan.ClearGuard);
        rig.Engine.Install(plan);
        Assert.False(game.Files.File.Exists(game.InGame("relight/relight.log")));
        Assert.DoesNotContain("ui", Cfg(game), StringComparison.Ordinal);
    }

    [Fact]
    public void A_long_log_with_many_panel_lines_is_still_read_whole()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.InstallWithRetiredScaling();
        var log = new System.Text.StringBuilder("relight-loader 3 strikes=0 ui=on\r\napplying\r\napplying ui\r\nui applied s=2\r\n");
        for (var i = 0; i < 500; i++)
        {
            log.Append(System.Globalization.CultureInfo.InvariantCulture, $"panel 0x{i:X8} 0,0,640,480 controls=9 scaled\r\n");
        }

        game.Add("relight/relight.log", log.Append("healthy\r\n").ToString());

        Assert.Equal(500, rig.Inspector.Inspect(null).Relight.LastRun.Interface!.PanelsScaled);
    }

    [Fact]
    public void The_installer_and_the_loader_agree_on_the_scale_for_each_size()
    {
        var source = File.ReadAllText(Path.Combine(RepoPaths.Root, "native", "loader", "cfg.c"));

        Assert.Contains("if (width == 3840) {\n        return 4;\n    }\n    return width == 1920 ? 2 : 0;", source.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.All(ScreenSize.Allowed, s => Assert.Equal(s.Width switch { 3840 => 4, 1920 => 2, _ => 0 }, s.InterfaceScale));
    }
    [Theory]
    [InlineData(2560, 1440)]
    [InlineData(2560, 1600)]
    [InlineData(1600, 900)]
    [InlineData(1680, 1050)]
    public void The_added_sizes_get_widescreen_with_the_interface_at_its_original_size(int width, int height)
    {
        var game = FakeGame.Create();
        game.Display.Connect(new Relight.Core.Ports.DisplayMode(width, height, 32, 60));
        var rig = game.Rig();

        var plan = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(Resolution: ResolutionChoice.Native), "t");

        Assert.Empty(plan.Refusals);
        Assert.Contains(plan.Notes, n => n == $"The game's menus keep their original pixel size: at {width}x{height} they are small and centred.");
        Assert.DoesNotContain(plan.Notes, n => n.StartsWith("At 3840x2160", StringComparison.Ordinal));
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(plan).Outcome);
        Assert.Equal($"enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth={width}\r\nheight={height}\r\nhud=1\r\n", game.Files.File.ReadAllText(game.InGame("relight/relight.cfg")));
    }
}
