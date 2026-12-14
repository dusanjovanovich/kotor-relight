using Relight.Core.Changes;
using Relight.Core.Doctor;
using Relight.Core.Games;
using Relight.Core.Ports;
using Relight.TestKit;

namespace Relight.Core.Tests;

/// <summary>
/// The planning half of the interface scaler ('--ui-scale auto'), retired for 1.0 (ADR 0018) and kept DORMANT: the
/// code stays, and so do its tests (the project's rule for retired features). The shipped tool always runs with
/// <see cref="GameFiles.InterfaceScalingRetired"/>; these tests switch the scaler back on through the one seam,
/// <see cref="StateReader.InterfaceScalingRetired"/>, as a later interface-scaling milestone would. They are the
/// planning tests of 1.0.0-rc.8, adapted to the hud line that install writes since.
/// </summary>
public class DormantScalerPlanTests
{
    private static InstallOptions Scaled => new(Resolution: ResolutionChoice.Native, Interface: InterfaceChoice.Auto);

    private static string Cfg(FakeGame game) => game.Files.File.ReadAllText(game.InGame("relight/relight.cfg"));

    /// <summary>The Core services on a fake PC as <see cref="Rig"/> wires them, with interface scaling not retired.</summary>
    private sealed class ScalerRig
    {
        public ScalerRig(FakeGame game)
        {
            var journals = new JournalStore(game.Files, game.Environment, game.Profiles);
            Reader = new StateReader(game.Files, game.Registry, journals) { InterfaceScalingRetired = false };
            Inspector = new GameInspector(game.Files, game.Registry, game.Processes, game.Profiles, new GameLocator(game.Files, game.Registry, game.Environment, game.Profiles), Reader, game.Display, game.Token);
            Planner = new InstallPlanner(game.Files, game.Registry, game.Payload, journals, Reader, game.Profiles);
            Engine = new ChangeEngine(game.Files, game.Registry, game.Payload, journals, Reader, game.Profiles, game.Clock);
            Journals = journals;
        }

        public JournalStore Journals { get; }

        public StateReader Reader { get; }

        public GameInspector Inspector { get; }

        public InstallPlanner Planner { get; }

        public ChangeEngine Engine { get; }

        public InstallPlan Plan(InstallOptions options) => Planner.Plan(Inspector.Inspect(null), options, "t");

        public ChangeResult Install(InstallOptions? options = null) => Engine.Install(Plan(options ?? new InstallOptions()));

        public ChangeResult Uninstall() => Engine.Remove(Journals.Read(Inspector.Inspect(null).Location.Path!)!, false);
    }

    [Fact]
    public void The_shipped_tool_has_the_scaler_retired()
    {
        var game = FakeGame.Create();

        Assert.True(GameFiles.InterfaceScalingRetired);
        Assert.True(game.Rig().Reader.InterfaceScalingRetired);
        Assert.Equal([GameFiles.UiScaleRetired], game.Rig().Planner.Plan(game.Rig().Inspector.Inspect(null), Scaled, "t").Refusals);
    }

    [Fact]
    public void Scaling_is_written_for_the_loader_with_the_whole_number_that_goes_with_the_size()
    {
        var laptop = FakeGame.Create();
        var before = laptop.Snapshot();
        var rig = new ScalerRig(laptop);

        Assert.Equal(ChangeOutcome.Done, rig.Install(Scaled).Outcome);

        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=1920\r\nheight=1200\r\nhud=1\r\nui=2\r\nuifonts=1\r\nuirows=1\r\n", Cfg(laptop));
        Assert.Equal(2, rig.Inspector.Inspect(null).Relight.InterfaceScale);
        Assert.DoesNotContain(rig.Inspector.Inspect(null).Relight.Notes, n => n.Contains("retired", StringComparison.Ordinal));
        Assert.Equal(ChangeOutcome.Done, rig.Uninstall().Outcome);
        Assert.Equal(before, laptop.Snapshot());

        var monitor = FakeGame.Create();
        monitor.Display.Connect(new DisplayMode(3840, 2160, 32, 60));
        Assert.Equal(ChangeOutcome.Done, new ScalerRig(monitor).Install(Scaled).Outcome);
        Assert.Contains("ui=4\r\n", Cfg(monitor), StringComparison.Ordinal);
    }

    [Fact]
    public void Scaling_needs_widescreen_and_goes_when_widescreen_goes()
    {
        var game = FakeGame.Create();
        var rig = new ScalerRig(game);
        Assert.Equal(["Enlarging the interface needs widescreen: add --resolution native (or a size)."], rig.Plan(new InstallOptions(Interface: InterfaceChoice.Auto)).Refusals);

        Assert.Equal(ChangeOutcome.Done, rig.Install(Scaled).Outcome);
        var off = rig.Plan(new InstallOptions(Resolution: ResolutionChoice.Off));
        Assert.Empty(off.Refusals);
        Assert.Contains(off.Notes, n => n == "Widescreen is off, so the interface goes back to its original size too.");
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(off).Outcome);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\n", Cfg(game));
        Assert.Equal(0, rig.Inspector.Inspect(null).Relight.InterfaceScale);
    }

    [Fact]
    public void A_repair_keeps_the_choice_and_off_removes_only_the_scaling()
    {
        var game = FakeGame.Create();
        var rig = new ScalerRig(game);
        Assert.Equal(ChangeOutcome.Done, rig.Install(Scaled).Outcome);
        var installed = game.Snapshot();

        game.SteamVerify();
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);     // nothing said: keep
        Assert.Equal(installed, game.Snapshot());
        Assert.True(rig.Plan(new InstallOptions()).NothingToDo);

        Assert.Equal(ChangeOutcome.Done, rig.Install(new InstallOptions(Interface: InterfaceChoice.Off)).Outcome);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=1920\r\nheight=1200\r\nhud=1\r\n", Cfg(game));
        Assert.Equal("1920x1200", rig.Inspector.Inspect(null).Relight.Wide);
    }

    [Fact]
    public void The_plan_says_plainly_what_the_first_version_does_not_cover()
    {
        var plan = new ScalerRig(FakeGame.Create()).Plan(Scaled);

        Assert.Contains(plan.Notes, n => n == "Interface x2 is EXPERIMENTAL. The game's full-screen menus are enlarged; the main menu, the in-game HUD, popups, tooltips and dialogue are not and will look mismatched (large text in small boxes). Do not change the screen size in the game's own options while it is on. 'relight install --ui-scale off' switches it back.");
        Assert.DoesNotContain(plan.Notes, n => n.Contains("small and centred", StringComparison.Ordinal));
        Assert.Contains(plan.Steps, s => s.Text == "Add relight\\relight.cfg  (graphics fix on, crash fixes on, widescreen 1920x1200, HUD pinned to the screen edges, interface x2)");
    }

    [Theory]
    [InlineData(2560, 1440)]
    [InlineData(2560, 1600)]
    [InlineData(1600, 900)]
    [InlineData(1680, 1050)]
    public void A_size_no_whole_number_fits_gets_widescreen_with_the_interface_at_its_original_size(int width, int height)
    {
        var game = FakeGame.Create();
        game.Display.Connect(new DisplayMode(width, height, 32, 60));
        var rig = new ScalerRig(game);

        var plan = rig.Plan(Scaled);

        Assert.Empty(plan.Refusals);
        Assert.Contains(plan.Notes, n => n == $"At {width}x{height} the interface keeps its original size: the enlarger works by whole numbers, and none fits this size (x2 needs a 1920-wide size, x4 3840x2160).");
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(plan).Outcome);
        Assert.Equal($"enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth={width}\r\nheight={height}\r\nhud=1\r\n", Cfg(game));
    }

    [Fact]
    public void A_crash_at_any_moment_of_switching_the_scaling_on_or_off_can_still_be_undone_exactly()
    {
        foreach (var (first, second) in new[] { (new InstallOptions(Resolution: ResolutionChoice.Native), Scaled), (Scaled, new InstallOptions(Interface: InterfaceChoice.Off)), (Scaled, new InstallOptions(Resolution: ResolutionChoice.Off)) })
        {
            var count = 0;
            var probe = new ScalerRig(FakeGame.Create());
            probe.Install(first);
            probe.Engine.Checkpoint = _ => count++;
            probe.Install(second);
            Assert.True(count > 0);

            for (var crashAt = 0; crashAt < count; crashAt++)
            {
                var game = FakeGame.Create();
                var before = game.Snapshot();
                var rig = new ScalerRig(game);
                rig.Install(first);
                var seen = 0;
                rig.Engine.Checkpoint = name => { if (seen++ == crashAt) { throw new SimulatedCrash(name); } };
                var crash = Assert.Throws<SimulatedCrash>(() => rig.Install(second));

                var result = new ScalerRig(game).Uninstall();

                Assert.True(result.Outcome == ChangeOutcome.Done, $"crash at '{crash.Message}': {string.Join("; ", result.Problems)}");
                Assert.Equal(before, game.Snapshot());
            }
        }
    }

    [Fact]
    public void Install_switches_a_scaler_the_crash_guard_turned_off_back_on()
    {
        var game = FakeGame.Create();
        var rig = new ScalerRig(game);
        rig.Install(Scaled);
        game.Add("relight/relight.log", "relight-loader 3 strikes=0 ui=off\r\napplying\r\nmemfix applied 4/4 waited=3 ms\r\nui skipped: x\r\ndone\r\nhealthy\r\n");

        var plan = rig.Plan(new InstallOptions());

        Assert.True(plan.ClearGuard);
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(plan).Outcome);
        Assert.False(game.Files.File.Exists(game.InGame("relight/relight.log")));
        Assert.Contains("ui=2\r\nuifonts=1\r\nuirows=1\r\n", Cfg(game), StringComparison.Ordinal);   // kept: the guard is reset, the scaler tried again
    }

    [Fact]
    public void A_scaler_set_up_but_not_reported_by_the_loader_is_a_worry()
    {
        var game = FakeGame.Create();
        var rig = new ScalerRig(game);
        rig.Install(Scaled);
        game.Add("relight/relight.log", "relight-loader 3 strikes=0 ui=on\r\nk1dc loaded\r\ngate reached\r\napplying\r\nmemfix applied 4/4 waited=3 ms\r\nwide applied 1920x1200\r\ndone\r\nexit\r\n");
        game.Add("logs/K1DriverCompat.log", "hooks installed=28/28 waited=0.345\ncapability ati_fragment_shader=accepted\n");

        var check = LastRun.Check(rig.Inspector.Inspect(null));

        Assert.Equal(CheckStatus.Warn, check.Status);
        Assert.Equal("Graphics fix loaded; crash guards applied; widescreen 1920x1200 in place; the fix reports: hooks installed=28/28 waited=0.345, accepted by the game; interface x2 was set up but the loader did not report it.", check.Detail);
    }

    [Theory]
    [InlineData("enabled=1\r\nk1dc=1\r\nmemfix=1\r\nui=4\r\n", "ui=4 needs a widescreen size: the interface keeps its original size")]
    [InlineData("enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=1920\r\nheight=1080\r\nui=4\r\n", "ui=4 does not go with 1920x1080 (that size takes ui=2): the interface keeps its original size")]
    [InlineData("enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=2560\r\nheight=1440\r\nui=2\r\n", "ui=2 does not go with 2560x1440 (no interface scale fits that size): the interface keeps its original size")]
    [InlineData("enabled=1\r\nk1dc=1\r\nmemfix=1\r\nuifonts=1\r\n", "uifonts and uirows do nothing without ui")]
    public void A_scaler_setting_the_loader_would_not_honour_is_held_against_the_file_only_while_the_scaler_is_live(string cfg, string ignored)
    {
        Assert.Equal([ignored], LoaderConfig.Parse(cfg, interfaceScalingRetired: false).Ignored);
        Assert.Empty(LoaderConfig.Parse(cfg).Ignored);                 // retired: read, not acted on, not held against the file
        Assert.Equal(LoaderConfig.Parse(cfg).Effective(), LoaderConfig.Parse(cfg, interfaceScalingRetired: false).Effective());   // the contract's reading is one
    }
}
