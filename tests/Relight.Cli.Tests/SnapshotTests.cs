using Relight.TestKit;

namespace Relight.Cli.Tests;

/// <summary>
/// What each command prints, kept as text files in snapshots/. A change in output shows up as a
/// diff in one of those files; review it line by line before accepting it (docs/testing.md).
/// </summary>
public class SnapshotTests
{
    private static readonly FakeGameOptions Troubled = new()
    {
        Exe = FakeExeChoice.Unknown,
        Kmrp = true,
        AsiLoader = true,
        Running = true,
        CompatibilityFlags = "~ WINXPSP3 HIGHDPIAWARE",
    };

    private static async Task Check(string name, FakeGameOptions? options, string[] args, bool color = false)
    {
        var result = await CliRunner.Run(FakeGame.Create(options), args, forceColor: color);
        Snapshot.Match(name, result.Out + "\n--- exit " + result.ExitCode + (result.Error.Length > 0 ? "\n--- stderr\n" + result.Error : string.Empty));
    }

    /// <summary>An everyday start as the current loader writes it (the test kit's builder): everything in, past half a minute, closed.</summary>
    private static string PlayedLog => LoaderLogBuilder.V9().NulGuardCounts(1, 67, 67).Healthy().Exit(95000);

    /// <summary>The log of the very first loader, which had neither a crash guard nor times: still read.</summary>
    private const string FirstLoadersLog = "relight-loader 1\r\nk1dc loaded\r\nmemfix applied 4/4 waited=345 ms\r\ndone\r\n";

    /// <summary>Snapshot of a command run on a game that something has already happened to.</summary>
    private static async Task CheckAfter(string name, Action<FakeGame> arrange, string[] args, string? typed = null)
    {
        var game = FakeGame.Create();
        arrange(game);
        var result = await CliRunner.Run(game, args, typed: typed);
        Snapshot.Match(name, result.Out + "\n--- exit " + result.ExitCode + (result.Error.Length > 0 ? "\n--- stderr\n" + result.Error : string.Empty));
    }

    private static void InstalledAndPlayed(FakeGame game)
    {
        game.Rig().Install();
        game.Played(PlayedLog);
    }

    [Fact]
    public Task Verify_with_a_log_of_the_first_loader() => CheckAfter(
        "verify.first-loader",
        g =>
        {
            g.Rig().Install();
            g.Played(FirstLoadersLog);
        },
        ["verify"]);

    [Fact]
    public Task Doctor_on_a_pc_with_intel_arc_graphics() => CheckAfter(
        "doctor.arc",
        g =>
        {
            const string Adapter = Relight.Core.Games.GraphicsAdapters.ClassKey + @"\0000";
            g.Registry.Machine[Adapter + "|DriverDesc"] = "Intel(R) Arc(TM) A770 Graphics";
            g.Registry.Machine[Adapter + "|ProviderName"] = "Intel Corporation";
            InstalledAndPlayed(g);
        },
        ["doctor"]);

    [Fact]
    public Task Install_dry_run() => Check("install.dry-run", null, ["install", "--dry-run"]);

    [Fact]
    public Task Install_asks_and_does_it() => CheckAfter("install.done", _ => { }, ["install"], typed: "y\n");

    [Fact]
    public Task Install_refused() => Check("install.refused", Troubled, ["install", "--yes"]);

    [Fact]
    public Task Install_when_already_installed() => CheckAfter("install.again", g => g.Rig().Install(), ["install", "--yes"]);

    [Fact]
    public Task Install_after_steam_put_its_file_back() => CheckAfter("install.repair", g => { g.Rig().Install(); g.SteamVerify(); }, ["install", "--yes"]);

    [Fact]
    public Task Status_when_installed() => CheckAfter("status.installed", InstalledAndPlayed, ["status"]);

    [Fact]
    public Task Verify_when_installed_and_played() => CheckAfter("verify.installed", InstalledAndPlayed, ["verify"]);

    [Fact]
    public Task Verify_when_not_installed() => Check("verify.not-installed", null, ["verify"]);

    [Fact]
    public Task Verify_after_steam_put_its_file_back() => CheckAfter("verify.reverted", g => { InstalledAndPlayed(g); g.SteamVerify(); }, ["verify"]);

    [Fact]
    public Task Verify_when_the_loader_stopped() => CheckAfter(
        "verify.stopped",
        g =>
        {
            g.Rig().Install();
            g.Add("relight/relight.log", LoaderLogBuilder.V9().Stopped("switched off in relight.cfg"));
        },
        ["verify"]);

    [Fact]
    public Task Verify_when_a_guard_was_not_applied() => CheckAfter(
        "verify.guards-missing",
        g =>
        {
            g.Rig().Install();
            g.Played(LoaderLogBuilder.V9().CrashGuardsNotApplied().NulGuardCounts(1, 67, 67).Healthy().Exit(95000));
        },
        ["verify"]);

    [Fact]
    public Task Doctor_when_installed() => CheckAfter("doctor.installed", InstalledAndPlayed, ["doctor"]);

    [Fact]
    public Task Uninstall_with_yes() => CheckAfter("uninstall.done", InstalledAndPlayed, ["uninstall", "--yes"]);

    [Fact]
    public Task Uninstall_purge_dry_run() => CheckAfter("uninstall.purge.dry-run", g => { g.Add("saves/000001 - Game1/savenfo.res", "a save"); InstalledAndPlayed(g); }, ["uninstall", "--purge", "--dry-run"]);

    [Fact]
    public Task Uninstall_purge_everything() => CheckAfter("uninstall.purge.all", g => { g.Add("saves/000001 - Game1/savenfo.res", "a save"); InstalledAndPlayed(g); }, ["uninstall", "--purge", "--delete-saves-backup", "--yes"]);

    [Fact]
    public Task Install_detailed_dry_run() => Check("install.detailed.dry-run", null, ["install", "--resolution", "native", "--dry-run", "--verbosity", "detailed"]);

    [Fact]
    public Task About_licenses() => Check("about.licenses", null, ["about", "--licenses"]);

    [Fact]
    public Task Uninstall_help() => Check("uninstall.help", null, ["uninstall", "--help"]);

    // The help of every other command: pins the whole command-line surface (M5c: one builder per command).
    [Theory]
    [InlineData("restore")]
    [InlineData("verify")]
    [InlineData("status")]
    [InlineData("doctor")]
    [InlineData("run")]
    [InlineData("report")]
    [InlineData("about")]
    public Task Help_of_each_command(string command) => Check(command + ".help", null, [command, "--help"]);

    [Fact]
    public Task Uninstall_when_not_installed() => Check("uninstall.nothing", null, ["uninstall", "--yes"]);

    [Fact]
    public Task Restore_dry_run() => CheckAfter("restore.dry-run", InstalledAndPlayed, ["restore", "--dry-run"]);

    [Fact]
    public Task Uninstall_without_a_record() => CheckAfter(
        "uninstall.orphan",
        g =>
        {
            g.Rig().Install();
            g.Files.Directory.Delete(g.Environment.DataFolder, recursive: true);
        },
        ["uninstall", "--yes"]);

    /// <summary>A start with widescreen and the HUD pinning in, still running past half a minute, the HUD not loaded yet (the main menu).</summary>
    private static string LoaderLogWide => LoaderLogBuilder.V9().Wide("1920x1200").NulGuardCounts(1, 67, 67).Healthy();

    private static void WideInstalledAndPlayed(FakeGame game)
    {
        game.Rig().Install(new Relight.Core.Changes.InstallOptions(Resolution: Relight.Core.Changes.ResolutionChoice.Native));
        game.Played(LoaderLogWide);
    }

    [Fact]
    public Task Install_widescreen_dry_run() => Check("install.wide.dry-run", null, ["install", "--resolution", "native", "--dry-run"]);

    [Fact]
    public Task Install_widescreen_refused_for_a_size_off_the_list() => Check("install.wide.refused", null, ["install", "--resolution", "2560x1080", "--yes"]);

    [Fact]
    public Task Install_switching_widescreen_off() => CheckAfter("install.wide.off", WideInstalledAndPlayed, ["install", "--resolution", "off", "--yes"]);

    [Fact]
    public Task Status_with_widescreen() => CheckAfter("status.wide", WideInstalledAndPlayed, ["status"]);

    [Fact]
    public Task Verify_with_widescreen() => CheckAfter("verify.wide", WideInstalledAndPlayed, ["verify"]);

    [Fact]
    public Task Verify_when_widescreen_came_too_late() => CheckAfter(
        "verify.wide.late",
        g =>
        {
            WideInstalledAndPlayed(g);
            g.Add("relight/relight.log", LoaderLogBuilder.V9().WideTooLate("1920x1200").NulGuardCounts(1, 67, 67).Healthy().Exit(95000));
        },
        ["verify"]);

    [Fact]
    public Task Verify_after_the_crash_guard_switched_off() => CheckAfter(
        "verify.guard",
        g =>
        {
            WideInstalledAndPlayed(g);
            g.Add("relight/relight.log", LoaderLogBuilder.V9().Strikes(2).SkippedByGuard());
        },
        ["verify"]);

    [Fact]
    public Task Doctor_with_a_record_that_cannot_be_read() => CheckAfter(
        "doctor.record-unreadable",
        g =>
        {
            // M6/TL-SCREEN: the Screen row advised 'relight install --resolution', which refuses in this state.
            WideInstalledAndPlayed(g);
            var journal = g.Files.Directory.EnumerateFiles(g.Files.Path.Combine(g.Environment.DataFolder, "games"), "journal.json", SearchOption.AllDirectories).Single();
            g.Files.File.WriteAllText(journal, "{ not json");
        },
        ["doctor"]);

    [Fact]
    public Task Doctor_after_moving_to_another_screen() => CheckAfter(
        "doctor.wide.other-screen",
        g =>
        {
            WideInstalledAndPlayed(g);
            g.Display.Connect(new Relight.Core.Ports.DisplayMode(3840, 2160, 32, 60), new Relight.Core.Ports.DisplayMode(1920, 1080, 32, 60));
        },
        ["doctor"]);

    private const string LoaderLogUi =
        "relight-loader 3 strikes=0 ui=on\r\nk1dc loaded\r\ngate reached\r\napplying\r\nmemfix applied 4/4 waited=310 ms\r\nwide applied 1920x1200\r\n"
        + "applying ui\r\nui applied s=2\r\nuifonts applied\r\nuirows applied 16/16\r\nuinames applied\r\ngate released held=6 ms\r\ndone\r\n"
        + "layout 0x0A001000 mainmenu16x12\r\npanel 0x0A001000 0,0,800,600 controls=14 left: not 640x480\r\nfont fnt_d16x16b scaled\r\n"
        + "panel 0x0A002000 0,0,640,480 controls=37 scaled\r\npanel 0x0A003000 0,0,640,480 controls=12 scaled\r\nhealthy\r\n";

    /// <summary>An install with the interface scaler as rc.8 made it (retired from rc.9 to 1.0.0), and a start of that loader.</summary>
    private static void Rc8ScaledInstalledAndPlayed(FakeGame game)
    {
        game.Rig().InstallWithRetiredScaling();
        game.Played(LoaderLogUi);
    }

    /// <summary>A start of loader 11 with the interface enlarged x2 at 2560x1440 (experimental, ADR 0019).</summary>
    private const string LoaderLogUi11 =
        "relight-loader 11 strikes=0 ui=on\r\napplying t=31\r\nk1dc loaded\r\nk1dc nul guard in\r\ngate reached\r\nmemfix applied 4/4 waited=3 ms\r\nsavefix off\r\nwide applied 2560x1440\r\n"
        + "hud hooks in\r\napplying ui\r\nhud applied\r\nui applied s=2\r\nuirows applied 16/16\r\nuiwrap applied\r\nuifonts applied\r\ngate released held=6 ms\r\ndone\r\n"
        + "k1dc nul guard handed=1 calls=67 terminated=67 passed=0 nomem=0 missing=0 declined=0\r\nhealthy\r\n"
        + "layout 0x0A001000 mainmenu8x6\r\npanel 0x0A001000 mainmenu8x6 0,0,800,600 controls=14 scaled\r\nfont fnt_d16x16b scaled\r\n"
        + "layout 0x0A002000 inventory\r\npanel 0x0A002000 inventory 0,0,640,480 controls=37 scaled\r\npanel 0x0A004000 fade 0,0,640,480 controls=1 left: the census leaves it alone\r\n"
        + "applying hud t=41250\r\nlayout 0x0A3F1C20 mipc28x6\r\nhud pinned mipc28x6 1600x1200 to 2560x1440: moved=75 kept=30 stretched=3\r\nhud held\r\n\r\nexit t=95000\r\n";

    /// <summary>Relight installed with widescreen at 2560x1440, the screen's own size.</summary>
    private static void QhdInstalled(FakeGame game)
    {
        game.Display.Connect(new Relight.Core.Ports.DisplayMode(2560, 1440, 32, 60));
        game.Rig().Install(new Relight.Core.Changes.InstallOptions(Resolution: Relight.Core.Changes.ResolutionChoice.Native));
    }

    /// <summary>Then '--ui-scale on', and a start of loader 11 with it.</summary>
    private static void ScaledInstalledAndPlayed(FakeGame game)
    {
        QhdInstalled(game);
        game.Rig().Install(new Relight.Core.Changes.InstallOptions(Interface: Relight.Core.Changes.InterfaceChoice.On));
        game.Played(LoaderLogUi11);
    }

    [Fact]
    public Task Install_with_the_interface_enlarged_is_refused_at_a_size_without_a_factor() => Check("install.ui.refused", null, ["install", "--resolution", "native", "--ui-scale", "on", "--dry-run"]);

    [Fact]
    public Task Install_with_the_interface_enlarged_dry_run() => CheckAfter("install.ui.on", QhdInstalled, ["install", "--ui-scale", "on", "--dry-run"]);

    [Fact]
    public Task Install_over_an_rc8_install_with_the_interface_enlarged() => CheckAfter("install.ui.removed", Rc8ScaledInstalledAndPlayed, ["install", "--dry-run"]);

    [Fact]
    public Task Install_hud_pinned_without_widescreen_is_refused() => Check("install.hud.refused", null, ["install", "--hud", "pinned", "--yes"]);

    [Fact]
    public Task Install_widescreen_with_the_games_own_hud_dry_run() => Check("install.hud.original.dry-run", null, ["install", "--resolution", "native", "--hud", "original", "--dry-run"]);

    /// <summary>A whole session of loader 8 (1.0.0-rc.9) with the HUD pinned, as that loader wrote it.</summary>
    private static string LoaderLogHud => LoaderLogBuilder.V8().Wide("1920x1200").NulGuardCounts(1, 67, 67).HudPinned(9, 14).Healthy().Exit(95000);

    private static void HudInstalledAndPlayed(FakeGame game)
    {
        game.Rig().Install(new Relight.Core.Changes.InstallOptions(Resolution: Relight.Core.Changes.ResolutionChoice.Native));
        game.Played(LoaderLogHud);
    }

    [Fact]
    public Task Status_with_the_hud_pinned() => CheckAfter("status.hud", HudInstalledAndPlayed, ["status"]);

    [Fact]
    public Task Verify_with_the_hud_pinned() => CheckAfter("verify.hud", HudInstalledAndPlayed, ["verify"]);

    [Fact]
    public Task Verify_when_the_hud_was_not_pinned() => CheckAfter(
        "verify.hud.not-pinned",
        g =>
        {
            HudInstalledAndPlayed(g);
            g.Add("relight/relight.log", LoaderLogBuilder.V8().Wide("1920x1200").NulGuardCounts(1, 67, 67).HudLeft("a control is not as documented").Healthy().Exit(95000));
        },
        ["verify"]);

    [Fact]
    public Task Status_with_the_interface_enlarged() => CheckAfter("status.ui", ScaledInstalledAndPlayed, ["status"]);

    [Fact]
    public Task Verify_with_the_interface_enlarged() => CheckAfter("verify.ui", ScaledInstalledAndPlayed, ["verify"]);

    [Fact]
    public Task Verify_after_the_scaler_was_switched_off_by_the_crash_guard() => CheckAfter(
        "verify.ui.guard",
        g =>
        {
            Rc8ScaledInstalledAndPlayed(g);
            g.Add("relight/relight.log", "relight-loader 3 strikes=0 ui=off\r\nk1dc loaded\r\ngate reached\r\napplying\r\nmemfix applied 4/4 waited=3 ms\r\nwide applied 1920x1200\r\nui skipped: the game did not survive a start with it; off until 'relight install' is run\r\ngate released held=2 ms\r\ndone\r\nhealthy\r\n");
        },
        ["verify"]);

    [Fact]
    public Task Install_help() => Check("install.help", null, ["install", "--help"]);

    [Fact]
    public Task Home() => Check("home", null, []);

    [Fact]
    public Task Home_in_colour() => Check("home.colour", null, [], color: true);

    [Fact]
    public Task Help() => Check("help", null, ["--help"]);

    [Fact]
    public Task Status_of_a_clean_steam_game() => Check("status.clean", null, ["status"]);

    [Fact]
    public Task Status_of_a_troubled_game() => Check("status.troubled", Troubled, ["status"]);

    [Fact]
    public Task Status_without_a_game() => Check("status.no-game", new FakeGameOptions { NoSteam = true }, ["status"]);

    [Fact]
    public Task Doctor_on_a_clean_steam_game() => Check("doctor.clean", null, ["doctor"]);

    [Fact]
    public Task Doctor_on_a_troubled_game() => Check("doctor.troubled", Troubled, ["doctor"]);

    [Fact]
    public Task Doctor_in_colour() => Check("doctor.colour", Troubled, ["doctor"], color: true);

    [Fact]
    public Task About() => Check("about", null, ["about"]);

    [Fact]
    public Task Unknown_command() => Check("usage-error", null, ["instal"]);

    private static void InstalledWide(FakeGame game) => Assert.Equal(0, CliRunner.Run(game, ["install", "--yes", "--resolution", "1920x1200"]).GetAwaiter().GetResult().ExitCode);

    [Fact]
    public Task Run_with_the_size_already_set_says_so_and_starts() => CheckAfter("run.resolution.same", InstalledWide, ["run", "--resolution", "1920x1200", "--no-wait"]);

    [Fact]
    public Task Run_with_a_new_size_shows_the_plan_changes_it_and_starts() => CheckAfter("run.resolution.change", InstalledWide, ["run", "--resolution", "1920x1080", "--yes", "--no-wait"]);

    [Fact]
    public Task Run_with_a_size_the_screen_does_not_offer_is_refused_and_starts_nothing() => CheckAfter("run.resolution.refused", InstalledWide, ["run", "--resolution", "3840x2160", "--yes", "--no-wait"]);

    [Fact]
    public Task Run_with_a_new_size_as_json() => CheckAfter("run.resolution.json", InstalledWide, ["run", "--resolution", "off", "--yes", "--no-wait", "--json"]);
}
