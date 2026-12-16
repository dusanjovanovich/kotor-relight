using Relight.Core.Changes;
using Relight.Core.Doctor;
using Relight.Core.Games;
using Relight.Core.Ports;
using Relight.TestKit;

namespace Relight.Core.Tests;

/// <summary>Milestone M3: the --resolution option, the screen checks and the loader's newer log.</summary>
public class WidescreenTests
{
    private static InstallOptions Native => new(Resolution: ResolutionChoice.Native);

    private static InstallOptions Exact(int width, int height) => new(Resolution: ResolutionChoice.Exact, Size: new ScreenSize(width, height));

    private static InstallPlan Plan(FakeGame game, InstallOptions options)
    {
        var rig = game.Rig();
        return rig.Planner.Plan(rig.Inspector.Inspect(null), options, "t");
    }

    private static string Ini(FakeGame game) => game.Files.File.ReadAllText(game.InGame("swkotor.ini"));

    private static string Cfg(FakeGame game) => game.Files.File.ReadAllText(game.InGame("relight/relight.cfg"));

    [Fact]
    public void Install_at_the_screens_size_sets_the_game_and_the_loader_and_undo_is_exact()
    {
        var game = FakeGame.Create();
        var before = game.Snapshot();
        var rig = game.Rig();

        Assert.Equal(ChangeOutcome.Done, rig.Install(Native).Outcome);

        Assert.Contains("Width=1920", Ini(game), StringComparison.Ordinal);
        Assert.Contains("Height=1200", Ini(game), StringComparison.Ordinal);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=1920\r\nheight=1200\r\nhud=1\r\n", Cfg(game));
        Assert.Equal("1920x1200", rig.Inspector.Inspect(null).Relight.Wide);

        Assert.Equal(ChangeOutcome.Done, rig.Uninstall().Outcome);
        Assert.Equal(before, game.Snapshot());
    }

    [Fact]
    public void Without_the_option_nothing_about_the_size_changes()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();

        rig.Install();

        Assert.Contains("Width=1280", Ini(game), StringComparison.Ordinal);
        Assert.DoesNotContain("width=", Cfg(game), StringComparison.Ordinal);
        Assert.Null(rig.Inspector.Inspect(null).Relight.Wide);
        Assert.DoesNotContain(rig.Journals.Read(game.GameFolder)!.Ops, o => o.Key is "Width" or "Height");
    }

    [Fact]
    public void A_repair_or_update_keeps_the_size_that_was_set_up()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install(Native);
        var installed = game.Snapshot();

        game.SteamVerify();
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome); // no --resolution this time

        Assert.Equal(installed, game.Snapshot());
        Assert.True(Plan(game, new InstallOptions()).NothingToDo);
    }

    [Fact]
    public void The_size_can_be_changed_and_switched_off_and_everything_still_undoes_exactly()
    {
        var game = FakeGame.Create();
        var before = game.Snapshot();
        var rig = game.Rig();
        rig.Install(Native);

        Assert.Equal(ChangeOutcome.Done, rig.Install(Exact(1920, 1080)).Outcome);
        Assert.Contains("Height=1080", Ini(game), StringComparison.Ordinal);
        Assert.Contains("height=1080", Cfg(game), StringComparison.Ordinal);
        Assert.Equal("960", rig.Journals.Read(game.GameFolder)!.Ops.Single(o => o.Key == "Height").Before);

        Assert.Equal(ChangeOutcome.Done, rig.Install(new InstallOptions(Resolution: ResolutionChoice.Off)).Outcome);
        Assert.Contains("Width=1280", Ini(game), StringComparison.Ordinal);
        Assert.Contains("Height=960", Ini(game), StringComparison.Ordinal);
        Assert.DoesNotContain("width=", Cfg(game), StringComparison.Ordinal);
        Assert.Null(rig.Inspector.Inspect(null).Relight.Wide);
        Assert.Equal(RelightStatus.Installed, rig.Inspector.Inspect(null).Relight.Status);

        Assert.Equal(ChangeOutcome.Done, rig.Uninstall().Outcome);
        Assert.Equal(before, game.Snapshot());
    }

    [Fact]
    public void A_crash_at_any_moment_of_switching_widescreen_on_or_off_can_still_be_undone_exactly()
    {
        foreach (var (first, second) in new[] { (new InstallOptions(), Native), (Native, new InstallOptions(Resolution: ResolutionChoice.Off)), (Native, Exact(1920, 1080)) })
        {
            var count = 0;
            var probe = FakeGame.Create().Rig();
            probe.Install(first);
            probe.Engine.Checkpoint = _ => count++;
            probe.Install(second);
            Assert.True(count >= 5);

            for (var crashAt = 0; crashAt < count; crashAt++)
            {
                var game = FakeGame.Create();
                var before = game.Snapshot();
                var rig = game.Rig();
                rig.Install(first);
                var seen = 0;
                rig.Engine.Checkpoint = name => { if (seen++ == crashAt) { throw new SimulatedCrash(name); } };
                var crash = Assert.Throws<SimulatedCrash>(() => rig.Install(second));

                var fresh = game.Rig();
                var result = fresh.Uninstall();

                Assert.True(result.Outcome == ChangeOutcome.Done, $"crash at '{crash.Message}': {string.Join("; ", result.Problems)}");
                Assert.Equal(before, game.Snapshot());
            }
        }
    }

    [Fact]
    public void A_size_that_is_not_on_the_list_or_not_offered_by_the_screen_is_refused()
    {
        var game = FakeGame.Create();
        var before = game.Snapshot();

        Assert.Contains(Plan(game, Exact(1366, 768)).Refusals, r => r.Contains("not a size Relight sets.", StringComparison.Ordinal));
        Assert.Contains(Plan(game, Exact(1366, 768)).Refusals, r => r.Contains("1600x900, 1680x1050, 1920x1080, 1920x1200, 2560x1440, 2560x1600, 3840x2160", StringComparison.Ordinal));
        Assert.Contains(Plan(game, Exact(2560, 1440)).Refusals, r => r.Contains("does not offer 2560x1440", StringComparison.Ordinal));
        Assert.Contains(Plan(game, Exact(3840, 2160)).Refusals, r => r.Contains("does not offer 3840x2160", StringComparison.Ordinal));

        game.Display.Connect(new DisplayMode(2560, 1080, 32, 60));
        Assert.Contains(Plan(game, Native).Refusals, r => r.Contains("2560x1080 is not a size", StringComparison.Ordinal));

        game.Display.Current = null;
        Assert.Contains(Plan(game, Native).Refusals, r => r.Contains("cannot be read", StringComparison.Ordinal));
        Assert.Equal(before, game.Snapshot());
    }

    [Fact]
    public void A_colour_depth_other_than_32_bit_does_not_count_as_offered()
    {
        var game = FakeGame.Create();
        game.Display.Connect(new DisplayMode(1920, 1080, 16, 60));

        Assert.Contains(Plan(game, Exact(1920, 1080)).Refusals, r => r.Contains("does not offer", StringComparison.Ordinal));
    }

    [Fact]
    public void Widescreen_is_refused_not_skipped_when_the_settings_file_cannot_be_written()
    {
        var none = FakeGame.Create(new FakeGameOptions { Ini = false });
        Assert.Contains(Plan(none, Native).Refusals, r => r.Contains("does not exist yet", StringComparison.Ordinal));

        var locked = FakeGame.Create();
        locked.Files.File.SetAttributes(locked.InGame("swkotor.ini"), FileAttributes.ReadOnly);
        Assert.Contains(Plan(locked, Native).Refusals, r => r.Contains("read-only", StringComparison.Ordinal));
        Assert.Empty(Plan(locked, new InstallOptions()).Refusals); // a plain install still works
    }

    [Fact]
    public void The_refresh_rate_written_is_one_the_screen_offers_at_that_size()
    {
        // A fast panel that has no 60 Hz mode at its native size.
        var fast = FakeGame.Create();
        fast.Display.Connect(new DisplayMode(1920, 1200, 32, 165), new DisplayMode(1920, 1200, 32, 120));
        var plan = Plan(fast, Native);
        Assert.Empty(plan.Refusals);
        Assert.Equal("120", plan.Journal!.Ops.Single(o => o.Key == "RefreshRate").After);
        Assert.Contains(plan.Notes, n => n.Contains("only at 120, 165 Hz", StringComparison.Ordinal));

        // The same rule for a plain 4:3 install: the game's 1280x960 offered only at 75 Hz.
        var old = FakeGame.Create();
        old.Display.Offered.RemoveAll(m => m is { Width: 1280, Height: 960 });
        old.Display.Offered.Add(new DisplayMode(1280, 960, 32, 75));
        Assert.Equal("75", Plan(old, new InstallOptions()).Journal!.Ops.Single(o => o.Key == "RefreshRate").After);

        // 60 is preferred whenever it is offered, and used when the screen cannot be read at all.
        Assert.Equal("60", Plan(FakeGame.Create(), Native).Journal!.Ops.Single(o => o.Key == "RefreshRate").After);
        var unknown = FakeGame.Create();
        unknown.Display.Offered.Clear();
        Assert.Equal("60", Plan(unknown, new InstallOptions()).Journal!.Ops.Single(o => o.Key == "RefreshRate").After);
    }

    [Fact]
    public void The_plan_says_plainly_that_menus_stay_small_and_whether_the_start_gate_can_be_set()
    {
        var plan = Plan(FakeGame.Create(), Native);
        Assert.Contains(plan.Notes, n => n.Contains("small and centred", StringComparison.Ordinal));
        Assert.DoesNotContain(plan.Notes, n => n.Contains("import table", StringComparison.Ordinal));

        var state = FakeGame.Create().Rig().Inspector.Inspect(null);
        Assert.Equal(["GetVersionExA", "GetStartupInfoA", "GetCommandLineA"], state.Exe.StartCalls);
    }

    [Fact]
    public void Reading_imports_never_throws_on_damaged_files()
    {
        var exe = FakeExe.Build(FakeExeLayout.Steam);
        Assert.Contains("HeapCreate", PeImage.Imports(exe, "kernel32.dll"));
        Assert.Empty(PeImage.Imports(exe, "user32.dll"));
        Assert.Empty(PeImage.Imports(FakeExe.Build(FakeExeLayout.Clean), "kernel32.dll"));
        Assert.Empty(PeImage.Imports([], "kernel32.dll"));

        // A wrong byte anywhere in the headers or the table, and every truncation of the table.
        for (var i = 0; i < 0x1000; i += 1)
        {
            var bad = (byte[])exe.Clone();
            bad[0x900 + (i % 0x300)] = 0xFF;
            bad[0x34_0000 + i] = 0xFF;
            _ = PeImage.Imports(bad, "kernel32.dll");
        }

        for (var length = 0x34_0000; length < 0x34_0500; length += 5)
        {
            _ = PeImage.Imports(exe.AsSpan(0, length), "kernel32.dll");
        }
    }

    [Fact]
    public void The_loaders_newer_log_is_read()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install(Native);
        game.Played("relight-loader 2 strikes=0\r\nk1dc loaded\r\ngate reached\r\napplying\r\nmemfix applied 4/4 waited=310 ms\r\nwide applied 1920x1200\r\ngate released held=4 ms\r\ndone\r\nhealthy\r\n");

        var state = rig.Inspector.Inspect(null);
        var run = state.Relight.LastRun;

        Assert.True(run is { FixLoaded: true, GuardsApplied: true, GateReached: true, Strikes: 0, Wide: "1920x1200" });
        var check = LastRun.Check(state);
        Assert.Equal(CheckStatus.Pass, check.Status);
        Assert.Contains("widescreen 1920x1200 in place", check.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_start_from_before_widescreen_was_set_up_is_not_blamed_for_it()
    {
        // IMP-01: after 'relight install --resolution native' and before the next start, the log is the last start's:
        // "wide off", because widescreen was off then. That is no trouble; the old sentence said the loader had not
        // reported it, with the advice to read the log.
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install(Native);
        game.Played(LoaderLogBuilder.V9().NulGuardCounts(1, 3, 3).Healthy().Exit(60000));

        var check = LastRun.Check(rig.Inspector.Inspect(null));

        Assert.Equal(CheckStatus.Pass, check.Status);
        Assert.Equal("Graphics fix loaded; Intel driver workaround in: 3 program(s) handed over terminated; crash guards applied; widescreen 1920x1200 was set up after that start: it goes in at the next start; the fix reports: hooks installed=28/28 waited=0.345, accepted by the game.", check.Detail);
        Assert.DoesNotContain("did not report it", check.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("HUD", check.Detail, StringComparison.Ordinal);   // no hud line in a log without widescreen: nothing to say
    }

    /// <summary>The game's first call came before the start gate was set: widescreen too late for that session.</summary>
    public static TheoryData<string, CheckStatus, string> TooLate => new()
    {
        { LoaderLogBuilder.For(6).WideTooLate("1920x1200").Healthy().Exit(95000), CheckStatus.Warn, "too late" },
    };

    [Theory]
    [InlineData("relight-loader 2 strikes=0\r\nk1dc loaded\r\ngate missed\r\napplying\r\nmemfix applied 4/4 waited=400 ms\r\nwide not applied: too late, the game had already started (1920x1200)\r\ndone\r\nexit\r\n", CheckStatus.Warn, "too late")]   // untimed, no healthy line
    [InlineData("relight-loader 2 strikes=0\r\nk1dc loaded\r\napplying\r\nmemfix applied 4/4 waited=400 ms\r\ndone\r\nexit\r\n", CheckStatus.Warn, "did not report it")]
    [InlineData("relight-loader 2 strikes=1\r\nstopped: the last start did not finish; nothing is applied this time\r\ndone\r\n", CheckStatus.Warn, "did not finish")]
    [InlineData("relight-loader 2 strikes=2\r\nstopped: two starts in a row did not finish; switched off until 'relight install' is run\r\ndone\r\n", CheckStatus.Fail, "two starts in a row")]
    [MemberData(nameof(TooLate))]
    public void Trouble_at_the_last_start_is_reported_with_advice(string log, CheckStatus status, string says)
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install(Native);
        game.Played(log);

        var check = LastRun.Check(rig.Inspector.Inspect(null));

        Assert.Equal(status, check.Status);
        Assert.Contains(says, check.Detail, StringComparison.Ordinal);
        Assert.False(string.IsNullOrEmpty(check.Advice));
    }

    [Fact]
    public void Install_resets_the_crash_guard_and_only_install_does()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install();
        game.Add("relight/relight.log", "relight-loader 2 strikes=2\r\nstopped: two starts in a row did not finish; switched off until 'relight install' is run\r\n");

        var state = rig.Inspector.Inspect(null);
        Assert.Equal(2, state.Relight.LastRun.Strikes);
        Assert.True(game.Files.File.Exists(game.InGame("relight/relight.log"))); // reading it changed nothing
        var plan = rig.Planner.Plan(state, new InstallOptions(), "t");
        Assert.False(plan.NothingToDo);
        Assert.Contains(plan.Steps, s => s.Text.Contains("crash guard", StringComparison.Ordinal));

        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(plan).Outcome);

        Assert.False(game.Files.File.Exists(game.InGame("relight/relight.log")));
        Assert.True(rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t").NothingToDo);
    }

    [Fact]
    public void A_crash_guard_log_held_for_a_moment_is_moved_aside_on_the_next_try()
    {
        // M5e A4: the game or a scanner may hold relight.log for a moment; the reset tries again, as AtomicFile does.
        using var noPauses = AtomicFile.WithoutRetryPauses();
        var game = FakeGame.Create();
        game.Rig().Install();
        game.Add("relight/relight.log", "relight-loader 5 strikes=1\r\napplying\r\n");
        var faults = new Faults();
        var held = 1;
        faults.Watcher = (_, line) =>
        {
            if (line.Contains(" move ", StringComparison.Ordinal) && line.Contains("relight.log ->", StringComparison.Ordinal) && held-- > 0)
            {
                throw new IOException("The process cannot access the file because it is being used by another process.");
            }
        };
        var rig = game.Rig(faults);

        var result = rig.Engine.Install(rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t"));

        Assert.Equal(ChangeOutcome.Done, result.Outcome);
        Assert.False(game.Files.File.Exists(game.InGame("relight/relight.log")));
        Assert.True(game.Files.File.Exists(game.InGame("relight/relight.previous.log")));
    }

    [Fact]
    public void Install_clears_staging_files_an_earlier_run_left_behind()
    {
        // M5e A4: a write cut short leaves "<file>.relight-new"; install removes those of earlier runs.
        var game = FakeGame.Create();
        game.Add("binkw32.dll" + AtomicFile.StagingSuffix, "half a library");
        game.Add("swkotor.ini" + AtomicFile.StagingSuffix, "half a settings file");
        game.Add("relight/relight.cfg" + AtomicFile.StagingSuffix, "enab");
        var rig = game.Rig();

        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);

        Assert.DoesNotContain(game.Files.AllFiles, f => f.EndsWith(AtomicFile.StagingSuffix, StringComparison.Ordinal));
    }

    [Fact]
    public void Two_changes_of_size_in_a_row_that_stop_half_way_can_still_be_undone()
    {
        // M5c/C7: the record keeps one earlier value per file and setting ("Prior"), and took it from the record
        // before it, not from the disk. A change of size that stopped before it wrote anything, followed by another
        // that stopped the same way, left a record that knew the second and the third size while the ini still held
        // the first: Relight's own value, which no command would put back any more.
        var game = FakeGame.Create();
        game.Display.Connect(new DisplayMode(1920, 1200, 32, 60), new DisplayMode(1920, 1080, 32, 60), new DisplayMode(1600, 900, 32, 60), new DisplayMode(640, 480, 32, 60));
        var before = game.Snapshot();
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install(Exact(1920, 1200)).Outcome);

        foreach (var (w, h) in new[] { (1920, 1080), (1600, 900) })
        {
            rig.Engine.Checkpoint = name => { if (name == "journal") { throw new SimulatedCrash("the PC went off after the record was written"); } };
            Assert.Throws<SimulatedCrash>(() => rig.Install(Exact(w, h)));
            rig.Engine.Checkpoint = null;
        }

        Assert.Contains("Height=1200", game.Files.File.ReadAllText(game.InGame("swkotor.ini")), StringComparison.Ordinal); // still the first size
        var height = rig.Journals.Read(game.GameFolder)!.Ops.Single(o => o.Key == "Height");
        Assert.Equal(("960", "900", "1200"), (height.Before, height.After, height.Prior)); // what is on the disk is what is remembered

        Assert.Equal(ChangeOutcome.Done, rig.Uninstall().Outcome);
        Assert.Equal(before, game.Snapshot());
    }

    [Theory]
    [InlineData("{ not json", "Run 'relight uninstall --forget-record' first (install refuses while Relight's record cannot be read), then run 'relight install --resolution 1920x1200' if that is the size you want.")]
    [InlineData(null, "Use that newer version of Relight to change or remove this install.")]
    public void The_screen_row_advises_what_works_when_the_record_cannot_be_used(string? record, string advice)
    {
        // M6/TL-SCREEN: with a record that cannot be read (or a newer Relight's), install refuses; the row said to run it.
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install(Native);
        var journal = game.Files.Path.Combine(rig.Journals.FolderFor(game.GameFolder), "journal.json");
        game.Files.File.WriteAllText(journal, record ?? game.Files.File.ReadAllText(journal).Replace("\"schema\": 1", "\"schema\": 99", StringComparison.Ordinal));

        var row = new ScreenCheck().Run(rig.Inspector.Inspect(null));

        Assert.Equal(CheckStatus.Warn, row.Status);
        Assert.Equal(advice, row.Advice);

        // The other advice that names install: a size this screen does not offer.
        game.Display.Connect(new DisplayMode(1920, 1080, 32, 60), new DisplayMode(640, 480, 32, 60));
        var moved = new ScreenCheck().Run(rig.Inspector.Inspect(null));
        Assert.Equal(CheckStatus.Warn, moved.Status);
        Assert.Equal(record is null, !moved.Advice!.Contains("relight install", StringComparison.Ordinal));
        Assert.Equal(record is not null, moved.Advice.Contains("'relight uninstall --forget-record' first", StringComparison.Ordinal));
    }

    [Fact]
    public void Doctor_warns_when_the_screen_cannot_show_what_the_game_is_set_to()
    {
        static CheckResult Screen(FakeGame game) => new ScreenCheck().Run(game.Rig().Inspector.Inspect(null));

        var game = FakeGame.Create();
        Assert.Equal(CheckStatus.Pass, Screen(game).Status);

        game.Rig().Install(Native);
        Assert.Equal(CheckStatus.Pass, Screen(game).Status);

        // The laptop is now on the 16:9 monitor: the saved 1920x1200 is not offered there.
        game.Display.Connect(new DisplayMode(1920, 1080, 32, 60));
        var moved = Screen(game);
        Assert.Equal(CheckStatus.Warn, moved.Status);
        Assert.Contains("relight install --resolution ", moved.Advice, StringComparison.Ordinal);
        Assert.DoesNotContain("native", moved.Advice, StringComparison.Ordinal);

        // A widescreen size typed into the ini by hand, without Relight's widescreen.
        var byHand = FakeGame.Create();
        byHand.Files.File.WriteAllText(byHand.InGame("swkotor.ini"), FakeGame.Ini.Replace("Width=1280", "Width=1920", StringComparison.Ordinal).Replace("Height=960", "Height=1200", StringComparison.Ordinal));
        Assert.Contains("only accepts with Relight's widescreen", Screen(byHand).Detail, StringComparison.Ordinal);

        // A refresh rate the screen does not have at that size.
        var rate = FakeGame.Create();
        rate.Files.File.WriteAllText(rate.InGame("swkotor.ini"), FakeGame.Ini.Replace("RefreshRate=60", "RefreshRate=75", StringComparison.Ordinal));
        Assert.Contains("75 Hz", Screen(rate).Detail, StringComparison.Ordinal);

        // No 640x480 for the game's movies.
        var movies = FakeGame.Create();
        movies.Display.Offered.RemoveAll(m => m.Width == 640);
        Assert.Contains("640x480", Screen(movies).Detail, StringComparison.Ordinal);
        Assert.Contains("crash", Screen(movies).Detail, StringComparison.Ordinal); // M5e A6: not only "movies may not show"
        Assert.Contains("scaling", Screen(movies).Advice, StringComparison.Ordinal);
        Assert.Contains("custom resolution", Screen(movies).Advice, StringComparison.Ordinal);

        var unreadable = FakeGame.Create();
        unreadable.Display.Offered.Clear();
        Assert.Equal(CheckStatus.Skip, Screen(unreadable).Status);
    }

    [Fact]
    public void A_size_is_never_written_when_the_screen_cannot_be_asked()
    {
        var game = FakeGame.Create();
        game.Display.Offered.Clear();

        Assert.Contains(Plan(game, Exact(1920, 1080)).Refusals, r => r.Contains("cannot be read", StringComparison.Ordinal));
    }

    [Fact]
    public void Switching_widescreen_off_picks_the_refresh_rate_for_the_size_the_game_goes_back_to()
    {
        // A panel with 1920x1200 only at 120 Hz, and the usual 4:3 sizes at 60.
        var game = FakeGame.Create();
        game.Display.Connect(new DisplayMode(1920, 1200, 32, 120));
        var before = game.Snapshot();
        var rig = game.Rig();

        rig.Install(Native);
        Assert.Contains("RefreshRate=120", Ini(game), StringComparison.Ordinal);

        rig.Install(new InstallOptions(Resolution: ResolutionChoice.Off));
        Assert.Contains("Width=1280", Ini(game), StringComparison.Ordinal);
        Assert.Contains("RefreshRate=60", Ini(game), StringComparison.Ordinal);

        rig.Uninstall();
        Assert.Equal(before, game.Snapshot());
    }

    [Fact]
    public void Switching_widescreen_off_is_refused_while_the_settings_file_cannot_be_written()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install(Native);
        game.Files.File.SetAttributes(game.InGame("swkotor.ini"), FileAttributes.ReadOnly);

        var plan = Plan(game, new InstallOptions(Resolution: ResolutionChoice.Off));

        Assert.Contains(plan.Refusals, r => r.Contains("cannot be written", StringComparison.Ordinal));
        Assert.Equal("1920x1200", rig.Inspector.Inspect(null).Relight.Wide); // still on, and still said to be on
    }

    [Fact]
    public void After_a_finished_size_change_a_value_the_player_sets_is_theirs_even_if_relight_once_wrote_it()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install(Native);                    // Height 1200
        rig.Install(Exact(1920, 1080));         // Height 1080, earlier value 1200 remembered
        var ini = game.InGame("swkotor.ini");
        game.Files.File.WriteAllText(ini, Ini(game).Replace("Height=1080", "Height=1200", StringComparison.Ordinal)); // the player, in the game's options

        Assert.Equal(ChangeOutcome.Done, rig.Uninstall().Outcome);

        Assert.Contains("Height=1200", Ini(game), StringComparison.Ordinal);
        Assert.Contains("Width=1280", Ini(game), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("relight-loader 2 strikes=1\r\nk1dc loaded\r\napplying\r\nmemfix applied 4/4 waited=3 ms\r\ndone\r\nhealthy\r\n", false)]
    [InlineData("relight-loader 2 strikes=0\r\nk1dc loaded\r\napplying\r\nmemfix applied 4/4 waited=3 ms\r\ndone\r\n\r\nexit\r\n", false)]
    [InlineData("relight-loader 2 strikes=0\r\nk1dc loaded\r\napplying\r\nmemfix applied 4/4 waited=3 ms\r\ndone\r\n", true)]
    [InlineData("relight-loader 2 strikes=1\r\nstopped: the last start did not finish; nothing is applied this time\r\ndone\r\n\r\nexit\r\n", true)]
    public void The_crash_guard_is_reset_only_when_it_has_something_against_the_last_start(string log, bool reset)
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install();
        game.Add("relight/relight.log", log);

        var plan = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t");

        Assert.Equal(reset, plan.ClearGuard);
        Assert.Equal(!reset, plan.NothingToDo);
    }

    [Theory]
    [InlineData(0, false, CheckStatus.Warn, "harmless")]
    [InlineData(1, false, CheckStatus.Fail, "second time in a row")]
    [InlineData(0, true, CheckStatus.Pass, "")] // still running: too young to judge
    public void A_start_that_died_is_reported_at_once_and_its_log_survives_the_repair(int strikes, bool running, CheckStatus expected, string says)
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install();
        var died = $"relight-loader 3 strikes={strikes} ui=on\r\nk1dc loaded\r\napplying\r\nmemfix applied 4/4 waited=3 ms\r\ndone\r\n";
        game.Played(died);
        if (running)
        {
            game.Processes.Running.Add("swkotor");
        }

        var check = LastRun.Check(rig.Inspector.Inspect(null));

        Assert.Equal(expected, check.Status);
        Assert.Contains(says, (check.Advice ?? string.Empty) + check.Detail, StringComparison.Ordinal);
        if (running)
        {
            return;
        }

        Assert.Contains("did not finish", check.Detail, StringComparison.Ordinal);
        var result = rig.Install(); // the repair: resets the guard
        Assert.Equal(ChangeOutcome.Done, result.Outcome);
        Assert.False(game.Files.File.Exists(game.InGame("relight/relight.log")));
        Assert.Equal(died, game.Files.File.ReadAllText(game.InGame("relight/relight.previous.log")));
        Assert.Contains(result.Done, d => d.Contains("relight.previous.log", StringComparison.Ordinal));

        rig.Uninstall();
        Assert.False(game.Files.Directory.Exists(game.InGame("relight"))); // the kept log goes with the rest
    }

    [Fact]
    public void Two_resets_of_the_crash_guard_keep_both_logs_and_the_report_holds_them()
    {
        // M5f: the crashed start's log must survive the next reset too, so one more generation is kept.
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install();
        var first = "relight-loader 6 strikes=0 ui=on\r\napplying t=31\r\nk1dc loaded\r\ngate reached\r\ndone\r\n\r\nexit t=3412\r\n";
        var second = "relight-loader 6 strikes=0 ui=on\r\napplying t=29\r\nk1dc loaded\r\n";
        game.Add("relight/relight.log", first);
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        game.Add("relight/relight.log", second);

        var result = rig.Install();

        Assert.Equal(ChangeOutcome.Done, result.Outcome);
        Assert.Equal(second, game.Files.File.ReadAllText(game.InGame("relight/relight.previous.log")));
        Assert.Equal(first, game.Files.File.ReadAllText(game.InGame("relight/relight.previous2.log")));
        Assert.Contains(result.Done, d => d.Contains("relight.previous2.log", StringComparison.Ordinal));
        var builder = new Relight.Core.Reports.ReportBuilder(game.Files, game.Environment, game.Payload, rig.Journals, rig.Reader, TimeProvider.System, game.Crashes, game.Profiles);
        var entries = builder.Build(rig.Inspector.Inspect(null), "9.9.9", []);
        Assert.Equal(first, entries.Single(e => e.Name == "game/relight.previous2.log").Text);

        rig.Uninstall();
        Assert.False(game.Files.Directory.Exists(game.InGame("relight"))); // both kept logs go with the rest
    }

    [Fact]
    public void A_crash_guard_that_has_switched_relight_off_says_so_and_how_to_switch_it_back_on()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install();
        game.Add("relight/relight.log", "relight-loader 3 strikes=2 ui=on\r\nstopped: two starts in a row did not finish; switched off until 'relight install' is run\r\ndone\r\n\r\nexit\r\n");

        var check = LastRun.Check(rig.Inspector.Inspect(null));

        Assert.Equal(CheckStatus.Fail, check.Status);
        Assert.Contains("relight install", check.Advice, StringComparison.Ordinal);
    }

    [Fact]
    public void The_installer_and_the_loader_agree_on_the_list_of_sizes()
    {
        var source = File.ReadAllText(Path.Combine(RepoPaths.Root, "native", "loader", "cfg.c"));
        var inLoader = System.Text.RegularExpressions.Regex.Matches(source, @"width == (\d+) && height == (\d+)").Select(m => $"{m.Groups[1].Value}x{m.Groups[2].Value}").ToList();

        Assert.Equal(ScreenSize.Allowed.Select(s => s.ToString()), inLoader);
        Assert.Null(ScreenSize.Parse("1920"));
        Assert.Null(ScreenSize.Parse("1920x"));
        Assert.Null(ScreenSize.Parse("-1920x1200"));
        Assert.Null(ScreenSize.Parse("1920x1200x32"));
        Assert.Equal(new ScreenSize(1920, 1200), ScreenSize.Parse("1920X1200"));
    }
}
