using Relight.Core.Changes;
using Relight.Core.Doctor;
using Relight.Core.Games;
using Relight.Core.Ports;
using Relight.TestKit;

namespace Relight.Core.Tests;

/// <summary>
/// M5h (1.0.0-rc.9): the game's HUD pinned to the screen's edges (relight.cfg hud=1, '--hud pinned|original'), what
/// loader 8 says about it, and verify's quieter view of old Windows crash records.
/// </summary>
public class HudTests
{

    /// <summary>A start of loader 8 (1.0.0-rc.9) with widescreen and the HUD pinning in, as the loader writes it (the test kit's builder).</summary>
    private static LoaderLogBuilder Start8 => LoaderLogBuilder.V8().Wide("1920x1200");

    private static string Cfg(FakeGame game) => game.Files.File.ReadAllText(game.InGame("relight/relight.cfg"));

    private static InstallPlan Plan(FakeGame game, InstallOptions options)
    {
        var rig = game.Rig();
        return rig.Planner.Plan(rig.Inspector.Inspect(null), options, "t");
    }

    private static InstallOptions Wide => new(Resolution: ResolutionChoice.Native);

    [Fact]
    public void A_first_install_with_widescreen_pins_the_hud_and_says_so()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();

        var plan = Plan(game, Wide);

        Assert.Contains(plan.Notes, n => n == "The game's HUD is pinned to the screen's edges at its original size. '--hud original' keeps the game's own layout (top-left corner).");
        Assert.Contains(plan.Steps, s => s.Text == "Add relight\\relight.cfg  (graphics fix on, crash fixes on, widescreen 1920x1200, HUD pinned to the screen edges)");
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(plan).Outcome);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=1920\r\nheight=1200\r\nhud=1\r\n", Cfg(game));
        var state = rig.Inspector.Inspect(null);
        Assert.True(state.Relight.Hud);
        Assert.True(Plan(game, new InstallOptions()).NothingToDo);
    }

    [Fact]
    public void Without_widescreen_no_hud_line_is_written_and_pinned_is_refused()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();

        var plain = Plan(game, new InstallOptions());
        Assert.DoesNotContain(plain.Notes, n => n.Contains("HUD", StringComparison.Ordinal));
        Assert.DoesNotContain(plain.Steps, s => s.Text.Contains("HUD", StringComparison.Ordinal));
        Assert.Equal(["Pinning the HUD needs widescreen: add --resolution native (or a size)."], Plan(game, new InstallOptions(Hud: HudChoice.Pinned)).Refusals);
        Assert.Equal(ChangeOutcome.Done, rig.Install(new InstallOptions(Hud: HudChoice.Original)).Outcome);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\n", Cfg(game));
        Assert.False(rig.Inspector.Inspect(null).Relight.Hud);

        // Widescreen switched off later takes the hud line with it.
        Assert.Equal(ChangeOutcome.Done, rig.Install(Wide).Outcome);
        Assert.Contains("hud=1\r\n", Cfg(game), StringComparison.Ordinal);
        Assert.Equal(ChangeOutcome.Done, rig.Install(new InstallOptions(Resolution: ResolutionChoice.Off)).Outcome);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\n", Cfg(game));
    }

    [Fact]
    public void Hud_original_keeps_the_games_layout_and_a_plain_install_keeps_that_choice()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();

        var plan = Plan(game, Wide with { Hud = HudChoice.Original });
        Assert.Contains(plan.Notes, n => n == "The game's HUD keeps its own layout: at 1920x1200 it sits in the top-left corner. '--hud pinned' pins it to the screen's edges.");
        Assert.Contains(plan.Steps, s => s.Text.EndsWith("widescreen 1920x1200, HUD original layout)", StringComparison.Ordinal));
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(plan).Outcome);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=1920\r\nheight=1200\r\nhud=0\r\n", Cfg(game));   // said, so a plain install keeps it

        Assert.True(Plan(game, new InstallOptions()).NothingToDo);         // not said: keep
        Assert.Equal(ChangeOutcome.Done, rig.Install(new InstallOptions(Hud: HudChoice.Pinned)).Outcome);
        Assert.Contains("height=1200\r\nhud=1\r\n", Cfg(game), StringComparison.Ordinal);
        Assert.Equal(ChangeOutcome.Done, rig.Install(new InstallOptions(Hud: HudChoice.Original)).Outcome);
        Assert.Contains("height=1200\r\nhud=0\r\n", Cfg(game), StringComparison.Ordinal);
    }

    [Fact]
    public void A_settings_file_from_before_rc9_without_hud_gets_it_pinned_and_a_hand_set_hud0_is_kept()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install(Wide with { Hud = HudChoice.Original }).Outcome);
        // An rc.8 install wrote widescreen without a hud line. A plain install over such a file pins the HUD.
        game.Files.File.WriteAllText(game.InGame("relight/relight.cfg"), "enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=1920\r\nheight=1200\r\nsavefix=0\r\n");
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        Assert.Contains("hud=1\r\n", Cfg(game), StringComparison.Ordinal);

        game.Files.File.WriteAllText(game.InGame("relight/relight.cfg"), "enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=1920\r\nheight=1200\r\nhud=0\r\n");
        var state = rig.Inspector.Inspect(null);
        Assert.Contains(state.Relight.Notes, n => n.Contains("In effect: graphics fix on, crash fixes on, widescreen 1920x1200, HUD original layout.", StringComparison.Ordinal));
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        Assert.Contains("height=1200\r\nhud=0\r\n", Cfg(game), StringComparison.Ordinal);
    }

    [Fact]
    public void At_3840x2160_the_plan_advises_1920x1080_for_the_1080p_size()
    {
        var game = FakeGame.Create();
        game.Display.Connect(new DisplayMode(3840, 2160, 32, 60), new DisplayMode(1920, 1080, 32, 60));

        var four = Plan(game, Wide);
        var full = Plan(game, new InstallOptions(Resolution: ResolutionChoice.Exact, Size: new ScreenSize(1920, 1080)));

        Assert.Contains(four.Notes, n => n == "At 3840x2160 the game's interface keeps its original pixel size and is small. For the size it has on a 1080p screen, use --resolution 1920x1080: a 4K screen enlarges it exactly 2x (switch on integer scaling in Intel's or AMD's graphics settings for a sharp picture).");
        Assert.DoesNotContain(full.Notes, n => n.StartsWith("At 3840x2160", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("hud=1\r\n", true, true)]
    [InlineData("hud=0\r\n", false, true)]
    [InlineData("hud=2\r\n", false, true)]
    [InlineData("hud=1 \r\n", true, true)]   // trailing blanks are cut, as for every key
    [InlineData("", false, true)]
    [InlineData("hud\r\n", false, true)]     // a bare key: no value, nothing set (as for the other keys)
    public void The_settings_file_reads_hud_as_a_switch(string line, bool hud, bool sound)
    {
        var read = LoaderConfig.Parse("enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=1920\r\nheight=1080\r\n" + line);

        Assert.Equal(hud, read.Hud);
        Assert.Equal(sound, read.Sound);
        Assert.Equal(line.StartsWith("hud=", StringComparison.Ordinal), read.Present.Contains("hud"));
        Assert.EndsWith(hud ? ", HUD pinned to the screen edges" : ", HUD original layout", read.Describe(), StringComparison.Ordinal);
    }

    private static GameState After(string log, InstallOptions? options = null, string? cfg = null)
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install(options ?? Wide).Outcome);
        if (cfg is not null)
        {
            game.Files.File.WriteAllText(game.InGame("relight/relight.cfg"), cfg);
        }

        game.Played(log);
        return rig.Inspector.Inspect(null);
    }

    [Fact]
    public void A_pinned_hud_is_read_with_its_layout_sizes_and_counts()
    {
        var state = After(Start8.NulGuardCounts(1, 3, 3).HudPinned(9, 14).Healthy().Exit(95000));

        Assert.Equal(new HudRun(true, "mipc28x6", "800x600", "1920x1200", 9, 14, null), state.Relight.LastRun.Hud);
        var check = LastRun.Check(state);
        Assert.Equal(CheckStatus.Pass, check.Status);
        Assert.Contains("; widescreen 1920x1200 in place; HUD pinned to 1920x1200 (9 element(s) moved);", check.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Loader_9_says_how_many_elements_it_stretched_and_verify_passes_that_on()
    {
        // Loader 9 (HUD rule v2): "... moved=N kept=M stretched=K", with "hud stretch" lines beside the "hud control" ones.
        var state = After(Start9.HudPinned(75, 14, 3).Healthy().Exit(95000));

        Assert.Equal(new HudRun(true, "mipc28x6", "800x600", "1920x1200", 75, 14, null) { Stretched = 3 }, state.Relight.LastRun.Hud);
        var check = LastRun.Check(state);
        Assert.Equal(CheckStatus.Pass, check.Status);
        Assert.Contains("; HUD pinned to 1920x1200 (75 element(s) moved, 3 stretched);", check.Detail, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("hud pinned mipc28x6 800x600 to 1920x1200: moved=9 kept=14", true, 0)]                 // loader 8
    [InlineData("hud pinned mipc28x6 800x600 to 1920x1200: moved=9 kept=14 stretched=0", true, 0)]
    [InlineData("hud pinned mipc28x6 800x600 to 1920x1200: moved=9 kept=14 stretched=123456789", true, 123456789)]
    [InlineData("hud pinned mipc28x6 800x600 to 1920x1200: moved=9 kept=14 stretched=", false, 0)]
    [InlineData("hud pinned mipc28x6 800x600 to 1920x1200: moved=9 kept=14 stretched=3 more", false, 0)]
    [InlineData("hud pinned mipc28x6 800x600 to 1920x1200: moved=9 kept=14  stretched=3", false, 0)]
    [InlineData("hud pinned mipc28x6 800x600 to 1920x1200: moved=9 kept=14 stretched=1234567890", false, 0)]
    public void The_pinned_line_is_read_with_or_without_its_stretched_count(string line, bool pinned, int stretched)
    {
        // The line by hand (some of these the loader cannot write): after a start as the loader writes it.
        var hud = After(Start8.Text() + "applying hud\r\n" + line + "\r\nhealthy\r\n").Relight.LastRun.Hud;

        Assert.Equal(pinned, hud is { Pinned: true });
        Assert.Equal(stretched, hud?.Stretched ?? 0);
    }

    [Fact]
    public void The_newest_hud_line_wins()
    {
        var notAfterPinned = After(Start8.HudPinned(9, 14).Healthy().HudLeft("a control is not as documented"));
        Assert.Equal(new HudRun(false, null, null, null, 0, 0, "a control is not as documented"), notAfterPinned.Relight.LastRun.Hud);

        var pinnedAfterNot = After(Start8.HudLeft("the game is not at the configured size").HudPinned(9, 14).Healthy());
        Assert.True(pinnedAfterNot.Relight.LastRun.Hud!.Pinned);
    }

    [Theory]
    [InlineData("left", "a control is not as documented")]
    [InlineData("not in", "no memory")]
    [InlineData("skipped", "the game did not survive a start with it; off until 'relight install' is run")]
    public void A_hud_not_pinned_although_asked_for_is_a_worry(string how, string reason)
    {
        // Left alone when the game loaded it ("hud not pinned: ..."), not put in at the start ("hud not pinned: ..."
        // before "done"), or skipped at the start by the crash guard ("hud skipped: ...", with "ui=off" on the first line).
        var state = After(how switch
        {
            "skipped" => LoaderLogBuilder.V8().GuardKeepsHudOff().Wide("1920x1200").Healthy(),
            "not in" => Start8.HudNotIn(reason).Healthy(),
            _ => Start8.HudLeft(reason).Healthy(),
        });

        Assert.Equal(reason, state.Relight.LastRun.Hud!.Problem);
        var check = LastRun.Check(state);
        Assert.Equal(CheckStatus.Warn, check.Status);
        Assert.Contains("HUD not pinned: " + reason, check.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("interface scaler", check.Detail, StringComparison.Ordinal);   // "ui=off" is the HUD's mark since loader 8
    }

    [Fact]
    public void A_hud_not_pinned_is_no_worry_when_relight_cfg_does_not_ask_for_it_or_widescreen_did_not_go_in()
    {
        var original = After(Start8.HudOff().Healthy(), Wide with { Hud = HudChoice.Original });
        Assert.Equal(new HudRun(false, null, null, null, 0, 0, "off in relight.cfg"), original.Relight.LastRun.Hud);
        Assert.Equal(CheckStatus.Pass, LastRun.Check(original).Status);

        var late = After(LoaderLogBuilder.V8().WideTooLate("1920x1200").Healthy());
        var check = LastRun.Check(late);
        Assert.DoesNotContain("HUD not pinned", check.Detail, StringComparison.Ordinal);
        Assert.Contains("wide not applied", check.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_start_from_before_the_hud_pinning_was_set_up_is_not_blamed_for_it()
    {
        // IMP-01: the last start ran with widescreen and hud=0 ("hud off in relight.cfg"); then 'relight install --hud
        // pinned'. The log is older than the setting: no worry, and it says so.
        var state = After(Start9.HudOff().Healthy().Exit(95000));   // installed with the HUD pinned (the default)

        Assert.True(state.Relight.Hud);
        Assert.Equal(HudRun.OffInSettings, state.Relight.LastRun.Hud!.Problem);
        var check = LastRun.Check(state);
        Assert.Equal(CheckStatus.Pass, check.Status);
        Assert.Contains("; HUD pinning was set up after that start: it goes in at the next start;", check.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("HUD not pinned", check.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void No_hud_layout_seen_yet_is_a_note_not_a_worry()
    {
        var state = After(Start8.Healthy());   // the loader adds "hud: no HUD layout seen" after "healthy"
        Assert.Contains("hud: no HUD layout seen", state.Relight.LastRun.Lines);

        Assert.Equal(HudRun.NoLayoutYet, state.Relight.LastRun.Hud!.Problem);
        var check = LastRun.Check(state);
        Assert.Equal(CheckStatus.Pass, check.Status);
        Assert.Contains("HUD pinning in, no HUD layout seen yet", check.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void An_older_loaders_log_says_nothing_about_the_hud()
    {
        var state = After(Start8.HudPinned(9, 14).Healthy().Text().Replace("relight-loader 8", "relight-loader 7", StringComparison.Ordinal));

        Assert.Null(state.Relight.LastRun.Hud);
        Assert.DoesNotContain("HUD", LastRun.Check(state).Detail, StringComparison.Ordinal);
        Assert.Null(After(LoaderLogBuilder.V8().Healthy(), new InstallOptions()).Relight.LastRun.Hud);   // loader 8 without widescreen: no hud line
    }

    [Fact]
    public void A_start_that_died_after_the_hud_went_in_switches_only_the_hud_pinning_off()
    {
        var state = After(Start8.HudChangedOnly().Exit(2200));

        Assert.True(state.Relight.LastRun.DiedAfterApplying());
        var check = LastRun.Check(state);
        Assert.Equal(CheckStatus.Warn, check.Status);
        Assert.Equal("The last start did not finish after the HUD was pinned. Relight's crash guard has switched the HUD pinning off; everything else stays on.", check.Detail);
        Assert.Equal("It stays off until you run 'relight install', which tries it again. To keep the game's own HUD layout: 'relight install --hud original'. 'relight report' collects the log.", check.Advice);

        // The next start runs with the pinning off (ui=off on its first line): install resets the guard.
        var next = After(LoaderLogBuilder.V8().GuardKeepsHudOff().Wide("1920x1200").Healthy());
        var after = LastRun.Check(next);
        Assert.Equal(CheckStatus.Warn, after.Status);
        Assert.Contains("HUD not pinned: the game did not survive a start with it; off until 'relight install' is run (Relight's crash guard left the HUD pinning off; 'relight install' switches it back on, 'relight install --hud original' keeps the game's own layout)", after.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("interface scaler", after.Detail, StringComparison.Ordinal);
    }

    /// <summary>"Now" for the tests of verify's reading of Windows' crash record: a clock that stands still, in a zone that is not UTC (T7).</summary>
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);

    private static FixedClock Clock => new(Now);

    private static (FakeGame Game, Verifier Verifier, Rig Rig) Installed(string log, DateTimeOffset logWritten)
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        game.Played(log);
        game.Files.File.SetLastWriteTimeUtc(game.InGame("relight/relight.log"), logWritten.UtcDateTime);
        return (game, new Verifier(game.Files, game.Payload, rig.Journals, rig.Reader, game.Profiles, game.Crashes, Clock), rig);
    }

    /// <summary>A good start of loader 8 without widescreen: past half a minute, closed after ten minutes.</summary>
    private static string GoodStart => LoaderLogBuilder.V8().Healthy().Exit(600000);

    [Fact]
    public void Crash_records_from_before_the_last_good_start_are_past()
    {
        var now = Now;
        var (game, verifier, rig) = Installed(GoodStart, now.AddHours(-1));       // that start ran from 70 to 60 minutes ago
        game.Crashes.Records.Add(new CrashRecord(now.AddDays(-2), CrashKind.Crash, "igxe2lpgicd32.dll", "c0000005") { Offset = "0x000e10ed" });
        game.Crashes.Records.Add(new CrashRecord(now.AddDays(-3), CrashKind.Crash, "swkotor.exe", "c0000005"));

        var check = verifier.WindowsRecord(rig.Inspector.Inspect(null));

        Assert.Equal(CheckStatus.Pass, check.Status);
        // The date as this PC's clock shows it: 12:00 UTC two days before is 17:30 there.
        Assert.Equal("Windows has recorded no crash of the game since the last good start. 2 older crash record(s) from before the last good start (the newest on 2026-12-11 17:30, in igxe2lpgicd32.dll (the graphics driver) at 0x000e10ed).", check.Detail);
    }

    [Fact]
    public void A_start_that_got_healthy_and_never_wrote_exit_makes_only_records_before_its_last_write_past()
    {
        // T4: "healthy" and no "exit" is a game still running, or one that crashed hard in mid-game. When that start
        // began is not known; it was before the log's last write. So a record older than that write is past, and one
        // newer than it (the crash that ended the session) is not.
        string running = LoaderLogBuilder.V8().Healthy();

        var (old, verifier, rig) = Installed(running, Now.AddHours(-1));
        old.Crashes.Records.Add(new CrashRecord(Now.AddDays(-2), CrashKind.Crash, "swkotor.exe", "c0000005"));
        var past = verifier.WindowsRecord(rig.Inspector.Inspect(null));
        Assert.Equal(CheckStatus.Pass, past.Status);
        Assert.Equal("Windows has recorded no crash of the game since the last good start. 1 older crash record(s) from before the last good start (the newest on 2026-12-11 17:30, in swkotor.exe (the game's own code)).", past.Detail);

        var (ended, verifier2, rig2) = Installed(running, Now.AddHours(-1));
        ended.Crashes.Records.Add(new CrashRecord(Now.AddMinutes(-30), CrashKind.Crash, "swkotor.exe", "c0000005"));
        var crashed = verifier2.WindowsRecord(rig2.Inspector.Inspect(null));
        Assert.Equal(CheckStatus.Warn, crashed.Status);
        Assert.StartsWith("On 2026-12-13 17:00 the game crashed in swkotor.exe (the game's own code), code c0000005", crashed.Detail, StringComparison.Ordinal);

        // At the very moment of the last write: not older than it, so not past.
        var (edge, verifier3, rig3) = Installed(running, Now.AddHours(-1));
        edge.Crashes.Records.Add(new CrashRecord(Now.AddHours(-1), CrashKind.Crash, "swkotor.exe", "c0000005"));
        Assert.Equal(CheckStatus.Warn, verifier3.WindowsRecord(rig3.Inspector.Inspect(null)).Status);
    }

    [Theory]
    [InlineData("running")]         // the game runs again: its log is being written, nothing is judged from it
    [InlineData("no record")]       // not on Windows: no crash record to read
    [InlineData("quick exit")]      // the log itself says the start died: its own sentence stands, the record's is not added
    public void The_crash_despite_exit_sentence_is_not_added_where_it_does_not_belong(string kind)
    {
        var game = FakeGame.Create(new FakeGameOptions { Running = kind == "running" });
        var rig = game.Rig();
        game.Processes.Running.Clear();
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        if (kind == "running")
        {
            game.Processes.Running.Add("swkotor");
        }

        game.Crashes.Available = kind != "no record";
        game.Played(kind == "quick exit" ? LoaderLogBuilder.V9().Exit(3000) : LoaderLogBuilder.V9().Healthy().Exit(600000));
        game.Files.File.SetLastWriteTimeUtc(game.InGame("relight/relight.log"), Now.AddHours(-1).UtcDateTime);
        game.Crashes.Records.Add(new CrashRecord(Now.AddMinutes(-65), CrashKind.Crash, "swkotor.exe", "c0000005"));

        var lastRun = new Verifier(game.Files, game.Payload, rig.Journals, rig.Reader, game.Profiles, game.Crashes, Clock).Verify(rig.Inspector.Inspect(null)).Checks.Single(c => c.Id == "last-run");

        Assert.DoesNotContain("The last start crashed: Windows recorded", lastRun.Detail, StringComparison.Ordinal);
        if (kind == "quick exit")
        {
            Assert.StartsWith("The last start did not finish: the game closed 3.0 s after Relight began changing it", lastRun.Detail, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_crash_record_during_or_after_the_last_good_start_still_warns()
    {
        var now = Now;
        var (game, verifier, rig) = Installed(GoodStart, now.AddHours(-1));
        game.Crashes.Records.Add(new CrashRecord(now.AddMinutes(-65), CrashKind.Crash, "swkotor.exe", "c0000005"));  // during it
        game.Crashes.Records.Add(new CrashRecord(now.AddDays(-2), CrashKind.Crash, "ntdll.dll", "c0000374"));

        var check = verifier.WindowsRecord(rig.Inspector.Inspect(null));

        Assert.Equal(CheckStatus.Warn, check.Status);
        Assert.Contains("crashed in swkotor.exe", check.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("2 records", check.Detail, StringComparison.Ordinal);
    }

    /// <summary>A start of loader 9 with widescreen and the HUD pinning in, up to "done", as the loader writes it.</summary>
    private static LoaderLogBuilder Start9 => LoaderLogBuilder.V9().Wide("1920x1200");

    private const string HudFirstAdvice = "The HUD was pinned in that start: if it happens again at the same place, try 'relight install --hud original' first (the game's own HUD layout), then 'relight install --graphics-fix off' to try without the graphics fix, or 'relight uninstall' to compare without Relight.";

    private static (CheckResult LastRun, CheckResult Windows) VerifyWide(string log, DateTimeOffset logWritten, InstallOptions? options, params CrashRecord[] records)
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install(options ?? Wide).Outcome);
        game.Played(log);
        game.Files.File.SetLastWriteTimeUtc(game.InGame("relight/relight.log"), logWritten.UtcDateTime);
        game.Crashes.Records.AddRange(records);
        var report = new Verifier(game.Files, game.Payload, rig.Journals, rig.Reader, game.Profiles, game.Crashes, Clock).Verify(rig.Inspector.Inspect(null));
        return (report.Checks.Single(c => c.Id == "last-run"), report.Checks.Single(c => c.Id == "windows-record"));
    }

    [Fact]
    public void A_game_that_ended_within_five_seconds_of_the_huds_first_change_is_said_so_also_after_a_good_start()
    {
        // Loader 9: "applying hud t=N" and no "hud held" after it, in a start that was "healthy" and closed with "exit".
        // The crash guard leaves the HUD pinning off at the next start (guard.c; contract cases 28 and 31).
        var early = Start9.Healthy().HudPinned(held: false).Exit(46800).Text();
        Assert.DoesNotContain("hud held", early, StringComparison.Ordinal);
        var (lastRun, _) = VerifyWide(early, Now.AddHours(-1), null);
        Assert.Equal(CheckStatus.Warn, lastRun.Status);
        Assert.StartsWith("In the last session the game ended within five seconds of its HUD first being pinned.", lastRun.Detail, StringComparison.Ordinal);
        Assert.Contains("'relight install --hud original'", lastRun.Advice, StringComparison.Ordinal);

        // With "hud held" the same session is a good one.
        var held = Start9.Healthy().HudPinned().Exit(3600000).Text();
        Assert.Contains("\r\nhud held\r\n", held, StringComparison.Ordinal);
        Assert.Equal(CheckStatus.Pass, VerifyWide(held, Now.AddHours(-2), null).Item1.Status);
    }

    [Theory]
    [InlineData("applying hud")]             // the line as loader 8 wrote it, without a time
    [InlineData("applying hud t=41250")]     // loader 9
    [InlineData("")]                         // the line lost: the pinned line alone says it
    public void A_crash_in_a_start_with_the_hud_pinned_names_the_original_hud_first(string applyingHud)
    {
        // The start ran from 70 to 60 minutes ago and its log ends in "exit" (the game's runtime closes it that way
        // after a crash); Windows recorded a crash of the game in between.
        var now = Now;
        var crash = new CrashRecord(now.AddMinutes(-65), CrashKind.Crash, "swkotor.exe", "c0000005") { Offset = "0x0012ab34" };

        var log = Start9.HudPinned().Healthy().Exit(600000).Text();
        Assert.Contains("\r\napplying hud t=41250\r\n", log, StringComparison.Ordinal);
        log = log.Replace("\r\napplying hud t=41250\r\n", applyingHud.Length == 0 ? "\r\n" : "\r\n" + applyingHud + "\r\n", StringComparison.Ordinal);

        var (lastRun, windows) = VerifyWide(log, now.AddHours(-1), null, crash);

        Assert.Equal(CheckStatus.Warn, lastRun.Status);
        Assert.StartsWith("The last start crashed: Windows recorded a crash of the game 300 s after it started, in swkotor.exe (the game's own code) at 0x0012ab34, code c0000005.", lastRun.Detail, StringComparison.Ordinal);
        Assert.StartsWith("Run 'relight report' and send the zip. " + HudFirstAdvice, lastRun.Advice, StringComparison.Ordinal);
        Assert.Equal(CheckStatus.Warn, windows.Status);
        Assert.Equal("Run 'relight report' and send the zip. This crash came after the last start began, and the HUD was pinned in that start: if it happens again at the same place, try 'relight install --hud original' first (the game's own HUD layout), then 'relight install --graphics-fix off'. A crash in the game's own code or the graphics driver can also happen without Relight; to compare, 'relight uninstall' and try the same place again.", windows.Advice);
    }

    [Fact]
    public void A_hard_crash_in_mid_game_with_the_hud_pinned_names_the_original_hud_first()
    {
        // No "exit": the game was gone at once, long after "healthy". The log was last written an hour ago; the crash
        // record is newer than that, so it is this start's.
        var now = Now;
        var crash = new CrashRecord(now.AddMinutes(-59), CrashKind.Crash, "swkotor.exe", "c0000005");

        var (_, windows) = VerifyWide(Start9.HudChangedAt(41250).HudPinned().Healthy(), now.AddHours(-1), null, crash);

        Assert.Equal(CheckStatus.Warn, windows.Status);
        Assert.Contains("try 'relight install --hud original' first (the game's own HUD layout), then 'relight install --graphics-fix off'.", windows.Advice, StringComparison.Ordinal);
    }

    [Fact]
    public void A_crash_in_a_start_without_the_hud_pinned_keeps_the_advice_it_had()
    {
        var now = Now;
        var crash = new CrashRecord(now.AddMinutes(-65), CrashKind.Crash, "swkotor.exe", "c0000005");
        var noHud = Start9.HudOff().Healthy().Exit(600000);

        var (lastRun, windows) = VerifyWide(noHud, now.AddHours(-1), Wide with { Hud = HudChoice.Original }, crash);

        Assert.Equal("Run 'relight report' and send the zip. If it happens again at the same place: 'relight install --graphics-fix off' to try without the graphics fix, or 'relight uninstall' to compare without Relight.", lastRun.Advice);
        Assert.Equal("Run 'relight report' and send the zip. A crash in the game's own code or the graphics driver can also happen without Relight; to compare, 'relight uninstall' and try the same place again.", windows.Advice);

        // The hooks in, but no HUD loaded in that start: nothing of the HUD was changed, so it is not named.
        var (hooksOnly, _) = VerifyWide(Start9.Healthy().Exit(600000), now.AddHours(-1), null, crash);
        Assert.DoesNotContain("--hud original", hooksOnly.Advice, StringComparison.Ordinal);
    }

    [Fact]
    public void An_older_crash_than_the_start_with_the_hud_pinned_does_not_name_the_hud()
    {
        // The last start (HUD pinned) did not end well (no "healthy", no "exit": it died; since 1.2.0 an orderly close
        // after ten seconds would be a good start), so the older record still warns; but it is from before that start,
        // and says nothing about the HUD.
        var now = Now;
        var crash = new CrashRecord(now.AddDays(-2), CrashKind.Crash, "swkotor.exe", "c0000005");

        var (_, windows) = VerifyWide(Start9.HudChangedAt(20250).HudPinned(), now.AddHours(-1), null, crash);

        Assert.Equal(CheckStatus.Warn, windows.Status);
        Assert.DoesNotContain("--hud original", windows.Advice, StringComparison.Ordinal);
    }

    [Fact]
    public void A_start_closed_in_an_orderly_way_after_ten_seconds_makes_older_records_past_also_without_healthy()
    {
        // The PC check of 1.2.0-rc.1 (2026-12-18): the last start was closed at the main menu after 23 s, before
        // "healthy"; a hang of the day before still came as a warning that "the next start" would lose its logs.
        // An orderly exit at least ten seconds after "applying" is not a start that died (DiedAfterApplying), so it
        // is a good start; a crash of that start itself is newer than its beginning and still warns.
        var now = Now;
        var closed = LoaderLogBuilder.V8().Exit(22828).Text();
        var (game, verifier, rig) = Installed(closed, now.AddHours(-1));
        game.Crashes.Records.Add(new CrashRecord(now.AddDays(-1), CrashKind.Hang, "swkotor.exe", "Unknown"));

        var check = verifier.WindowsRecord(rig.Inspector.Inspect(null));

        Assert.Equal(CheckStatus.Pass, check.Status);
        Assert.StartsWith("Windows has recorded no crash of the game since the last good start. 1 older record(s) of crashes or hangs from before the last good start", check.Detail, StringComparison.Ordinal);

        var (ended, verifier2, rig2) = Installed(closed, now.AddHours(-1));
        ended.Crashes.Records.Add(new CrashRecord(now.AddHours(-1).AddSeconds(-10), CrashKind.Crash, "swkotor.exe", "c0000005"));
        Assert.Equal(CheckStatus.Warn, verifier2.WindowsRecord(rig2.Inspector.Inspect(null)).Status);
    }

    [Fact]
    public void Heap_damage_with_the_save_fix_on_stays_a_warning_after_a_short_good_start()
    {
        // Rule 8b: a start closed at the menu says nothing about the save fix, which acts only while a save is written.
        var now = Now;
        var (game, verifier, rig) = Installed(LoaderLogBuilder.V8().Exit(22828).Text(), now.AddHours(-1));
        game.Files.File.SetLastWriteTimeUtc(game.Files.Path.Combine(rig.Journals.FolderFor(game.GameFolder), "journal.json"), now.AddDays(-2).UtcDateTime);
        game.Files.File.WriteAllText(game.InGame("relight/relight.cfg"), "enabled=1\r\nk1dc=1\r\nmemfix=1\r\nsavefix=1\r\n");
        game.Crashes.Records.Add(new CrashRecord(now.AddDays(-1), CrashKind.Crash, "ntdll.dll", "c0000374"));

        var check = verifier.WindowsRecord(rig.Inspector.Inspect(null));

        Assert.Equal(CheckStatus.Warn, check.Status);
        Assert.Contains("--save-fix off", check.Advice, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("died")]             // an exit three seconds in
    [InlineData("skipped")]          // the start the crash guard skipped, closed after twenty seconds: nothing applied
    [InlineData("gate missed")]      // a quick exit before the game's code: Steam's wrapper, no strike, no good start
    [InlineData("no gate")]          // an exit after twenty seconds without "gate reached": the game's code never ran
    [InlineData("old exit")]         // loader 5: an exit without its time
    public void Without_a_good_last_start_an_older_crash_record_still_warns(string kind)
    {
        var now = Now;
        var log = kind switch
        {
            "died" => LoaderLogBuilder.V8().Exit(3000).Text(),
            "skipped" => LoaderLog.Start(LoaderLog.Current, strikes: 1).SkippedByGuard().Exit(20000),
            "gate missed" => LoaderLogBuilder.V8().GateMissed().Exit(3000).Text(),
            "no gate" => string.Join("\r\n", LoaderLogBuilder.V8().Exit(20000).Text().Split("\r\n").Where(l => l != "gate reached")),
            _ => LoaderLogBuilder.For(5).Healthy().Exit(0),
        };
        var (game, verifier, rig) = Installed(log, now.AddHours(-1));
        game.Crashes.Records.Add(new CrashRecord(now.AddDays(-2), CrashKind.Crash, "ntdll.dll", "c0000005"));

        Assert.Equal(CheckStatus.Warn, verifier.WindowsRecord(rig.Inspector.Inspect(null)).Status);
    }

    [Fact]
    public void A_refusal_of_the_graphics_fix_is_not_made_past_by_a_good_start_without_it()
    {
        var now = Now;
        var (game, verifier, rig) = Installed(LoaderLogBuilder.V8().GraphicsFixRefused("Windows could not load it (error 1455)").Healthy().Exit(600000), now.AddHours(-1));
        game.Crashes.Records.Add(new CrashRecord(now.AddDays(-2), CrashKind.Blocked, "k1-modern-driver-compatibility.asi", string.Empty));

        Assert.Equal(CheckStatus.Fail, verifier.WindowsRecord(rig.Inspector.Inspect(null)).Status);
    }
}
