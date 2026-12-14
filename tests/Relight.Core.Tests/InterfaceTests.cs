using Relight.Core.Changes;
using Relight.Core.Doctor;
using Relight.Core.Games;
using Relight.Core.Ports;
using Relight.TestKit;

namespace Relight.Core.Tests;

/// <summary>Milestone M4, first wave: the --ui-scale option and what the loader reports about it.</summary>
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
    public void Scaling_is_written_for_the_loader_with_the_whole_number_that_goes_with_the_size()
    {
        var laptop = FakeGame.Create();
        var before = laptop.Snapshot();
        var rig = laptop.Rig();

        Assert.Equal(ChangeOutcome.Done, rig.Install(Scaled).Outcome);

        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=1920\r\nheight=1200\r\nui=2\r\nuifonts=1\r\nuirows=1\r\n", Cfg(laptop));
        Assert.Equal(2, rig.Inspector.Inspect(null).Relight.InterfaceScale);
        Assert.Equal(ChangeOutcome.Done, rig.Uninstall().Outcome);
        Assert.Equal(before, laptop.Snapshot());

        var monitor = FakeGame.Create();
        monitor.Display.Connect(new DisplayMode(3840, 2160, 32, 60));
        monitor.Rig().Install(Scaled);
        Assert.Contains("ui=4\r\n", Cfg(monitor), StringComparison.Ordinal);
        Assert.Equal(4, new ScreenSize(3840, 2160).InterfaceScale);
        Assert.Equal(2, new ScreenSize(1920, 1080).InterfaceScale);
    }

    [Fact]
    public void Scaling_needs_widescreen_and_goes_when_widescreen_goes()
    {
        var game = FakeGame.Create();
        Assert.Contains(Plan(game, new InstallOptions(Interface: InterfaceChoice.Auto)).Refusals, r => r.Contains("needs widescreen", StringComparison.Ordinal));

        var rig = game.Rig();
        rig.Install(Scaled);
        var off = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(Resolution: ResolutionChoice.Off), "t");
        Assert.Empty(off.Refusals);
        Assert.Contains(off.Notes, n => n.Contains("original size too", StringComparison.Ordinal));
        rig.Engine.Install(off);
        Assert.DoesNotContain("ui=", Cfg(game), StringComparison.Ordinal);
        Assert.Equal(0, rig.Inspector.Inspect(null).Relight.InterfaceScale);
    }

    [Fact]
    public void A_repair_keeps_the_choice_and_off_removes_only_the_scaling()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install(Scaled);
        var installed = game.Snapshot();

        game.SteamVerify();
        rig.Install();                              // nothing said: keep
        Assert.Equal(installed, game.Snapshot());
        Assert.True(Plan(game, new InstallOptions()).NothingToDo);

        rig.Install(new InstallOptions(Interface: InterfaceChoice.Off));
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=1920\r\nheight=1200\r\n", Cfg(game));
        Assert.Equal("1920x1200", rig.Inspector.Inspect(null).Relight.Wide);
    }

    [Fact]
    public void The_plan_says_plainly_what_the_first_version_does_not_cover()
    {
        var plan = Plan(FakeGame.Create(), Scaled);

        Assert.Contains(plan.Notes, n => n.Contains("EXPERIMENTAL", StringComparison.Ordinal) && n.Contains("HUD", StringComparison.Ordinal) && n.Contains("--ui-scale off", StringComparison.Ordinal));
        Assert.DoesNotContain(plan.Notes, n => n.Contains("small and centred", StringComparison.Ordinal));
        Assert.Contains(plan.Steps, s => s.Text.Contains("interface x2", StringComparison.Ordinal));
    }

    [Fact]
    public void A_crash_at_any_moment_of_switching_the_scaling_on_or_off_can_still_be_undone_exactly()
    {
        foreach (var (first, second) in new[] { (new InstallOptions(Resolution: ResolutionChoice.Native), Scaled), (Scaled, new InstallOptions(Interface: InterfaceChoice.Off)), (Scaled, new InstallOptions(Resolution: ResolutionChoice.Off)) })
        {
            var count = 0;
            var probe = FakeGame.Create().Rig();
            probe.Install(first);
            probe.Engine.Checkpoint = _ => count++;
            probe.Install(second);

            for (var crashAt = 0; crashAt < count; crashAt++)
            {
                var game = FakeGame.Create();
                var before = game.Snapshot();
                var rig = game.Rig();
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
        rig.Install(Scaled);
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
    [InlineData("relight-loader 3 strikes=0 ui=off\r\nk1dc loaded\r\ngate reached\r\napplying\r\nmemfix applied 4/4 waited=3 ms\r\nwide applied 1920x1200\r\nui skipped: the game did not survive a start with it; off until 'relight install' is run\r\ndone\r\nhealthy\r\n", "switched off because the game did not survive")]
    [InlineData("relight-loader 3 strikes=0 ui=on\r\nk1dc loaded\r\ngate missed\r\napplying\r\nmemfix applied 4/4 waited=3 ms\r\nwide not applied: too late, the game had already started (1920x1200)\r\nui not applied: widescreen is not in\r\ndone\r\nexit\r\n", "ui not applied: widescreen is not in")]
    [InlineData("relight-loader 3 strikes=0 ui=on\r\nk1dc loaded\r\ngate reached\r\napplying\r\nmemfix applied 4/4 waited=3 ms\r\nwide applied 1920x1200\r\ndone\r\nexit\r\n", "was set up but the loader did not report it")]
    public void Trouble_with_the_scaler_is_reported(string log, string says)
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install(Scaled);
        game.Add("relight/relight.log", log);
        game.Add("logs/K1DriverCompat.log", "hooks installed=28/28 waited=0.345\ncapability ati_fragment_shader=accepted\n");

        var check = LastRun.Check(rig.Inspector.Inspect(null));

        Assert.Equal(CheckStatus.Warn, check.Status);
        Assert.Contains(says, check.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Install_switches_a_scaler_the_crash_guard_turned_off_back_on()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install(Scaled);
        game.Add("relight/relight.log", "relight-loader 3 strikes=0 ui=off\r\napplying\r\nmemfix applied 4/4 waited=3 ms\r\nui skipped: x\r\ndone\r\nhealthy\r\n");

        var plan = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t");

        Assert.True(plan.ClearGuard);
        rig.Engine.Install(plan);
        Assert.False(game.Files.File.Exists(game.InGame("relight/relight.log")));
    }

    [Fact]
    public void A_long_log_with_many_panel_lines_is_still_read_whole()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install(Scaled);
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

        var plan = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(Resolution: ResolutionChoice.Native, Interface: InterfaceChoice.Auto), "t");

        Assert.Empty(plan.Refusals);
        Assert.Contains(plan.Notes, n => n.StartsWith($"At {width}x{height} the interface keeps its original size", StringComparison.Ordinal));
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(plan).Outcome);
        Assert.Equal($"enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth={width}\r\nheight={height}\r\n", game.Files.File.ReadAllText(game.InGame("relight/relight.cfg")));
    }
}
