using System.Text;
using Relight.Core.Changes;
using Relight.Core.Doctor;
using Relight.Core.Games;
using Relight.TestKit;

namespace Relight.Core.Tests;

/// <summary>How the tool reads the words of loader 5 (M5c): new reasons, size limits, the new order, and long logs.</summary>
public class LoaderLogTests
{

    /// <summary>The log of a start after an install that had the interface scaler set up (rc.8, retired since rc.9: dormant).</summary>
    private static CheckResult AfterScaled(string log) => After(log, scaled: true);

    private static CheckResult After(string log, InstallOptions? options = null, string? cfg = null, bool scaled = false)
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, (scaled ? rig.InstallWithRetiredScaling() : rig.Install(options)).Outcome);
        if (cfg is not null)
        {
            game.Files.File.WriteAllText(game.InGame("relight/relight.cfg"), cfg);
        }

        game.Played(log);
        return LastRun.Check(rig.Inspector.Inspect(null));
    }

    [Theory]
    [InlineData("relight-loader 5 strikes=0 ui=on\r\napplying\r\nk1dc loaded\r\nmemfix applied 4/4 waited=3 ms\r\ndone\r\n", true)]
    [InlineData("relight-loader 5 strikes=0 ui=on\r\napplying\r\nk1dc loaded\r\nmemfix applied 4/4 waited=3 ms\r\ndone\r\nhealthy\r\n", false)]
    [InlineData("relight-loader 5 strikes=0 ui=on\r\napplying\r\nk1dc loaded\r\nmemfix applied 4/4 waited=3 ms\r\ndone\r\n\r\nexit\r\n", false)]
    [InlineData("relight-loader 5 strikes=0 ui=on\r\nk1dc loaded\r\n", false)]
    [InlineData("relight-loader 6 strikes=0 ui=on\r\napplying t=31\r\nk1dc loaded\r\ngate reached\r\ndone\r\n\r\nexit t=3412\r\n", true)]
    [InlineData("relight-loader 6 strikes=0 ui=on\r\napplying t=40\r\nk1dc loaded\r\n\r\nexit t=600\r\n", false)] // Steam's wrapper hands the start on: no gate, no strike
    [InlineData("relight-loader 6 strikes=0 ui=on\r\napplying t=31\r\nk1dc loaded\r\ndone\r\n\r\nexit t=20031\r\n", false)]
    [InlineData("relight-loader 6 strikes=0 ui=on\r\napplying t=31\r\nk1dc loaded\r\ndone\r\n", true)]
    [MemberData(nameof(TimedStarts))]
    public void Install_and_verify_read_a_start_that_died_alike(string log, bool died)
    {
        // Pins the one "start that died" rule (began applying, no healthy, no exit) that the install plan's
        // crash-guard reset and verify's last-run check share.
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install();
        game.Played(log);
        var state = rig.Inspector.Inspect(null);

        Assert.Equal(died, rig.Planner.Plan(state, new InstallOptions(), "t").ClearGuard);
        Assert.Equal(died, LastRun.Check(state).Detail.StartsWith("The last start did not finish", StringComparison.Ordinal));
    }

    /// <summary>Starts of loader 6, whose times count from "applying": a late one, and one that missed the gate.</summary>
    public static TheoryData<string, bool> TimedStarts => new()
    {
        { LoaderLogBuilder.For(6).ApplyingAt(20000).Exit(23412), true },       // 3.4 s after a late "applying": it died
        { LoaderLogBuilder.For(6).ApplyingAt(40).GateMissed().Exit(600), false }, // the game's code ran before the gate: no strike, as with no gate line
    };

    [Fact]
    public void An_exit_three_seconds_after_applying_is_a_start_that_died_and_verify_says_why()
    {
        // M5f: the game's 2004 C runtime turned a crash in the graphics driver into an orderly close, so the loader
        // wrote "exit" and the start passed. Loader 6 writes the times; an exit this soon is no player's quit.
        var check = After("relight-loader 6 strikes=0 ui=on\r\napplying t=31\r\nk1dc loaded\r\ngate reached\r\nmemfix applied 4/4 waited=3 ms\r\ndone\r\n\r\nexit t=3412\r\n");

        Assert.Equal(CheckStatus.Warn, check.Status);
        Assert.StartsWith("The last start did not finish: the game closed 3.4 s after Relight began changing it", check.Detail, StringComparison.Ordinal);
        Assert.Contains("a crash", check.Detail, StringComparison.Ordinal);
        Assert.Contains("relight report", check.Advice, StringComparison.Ordinal);
    }

    [Fact]
    public void A_quit_after_twenty_seconds_with_times_is_a_normal_start()
    {
        var check = After("relight-loader 6 strikes=0 ui=on\r\napplying t=31\r\nk1dc loaded\r\nmemfix applied 4/4 waited=3 ms\r\nsavefix off\r\ndone\r\n\r\nexit t=20031\r\n");

        Assert.Equal(CheckStatus.Pass, check.Status);
    }

    [Fact]
    public void A_log_of_loader_5_with_applying_before_the_graphics_fix_is_a_normal_start()
    {
        var check = After("relight-loader 5 strikes=0 ui=on\r\napplying\r\nk1dc loaded\r\nmemfix applied 4/4 waited=3 ms\r\nsavefix off\r\ndone\r\nhealthy\r\nexit\r\n");

        Assert.Equal(CheckStatus.Pass, check.Status);
        Assert.Equal("Graphics fix loaded; crash guards applied; the fix reports: hooks installed=28/28 waited=0.345, accepted by the game.", check.Detail);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void A_start_that_died_after_the_scaler_went_in_switches_only_the_scaler_off(int strikes)
    {
        var check = AfterScaled($"relight-loader 5 strikes={strikes} ui=on\r\napplying\r\nk1dc loaded\r\nmemfix applied 4/4 waited=3 ms\r\napplying ui\r\nui applied s=2\r\ndone\r\n");

        Assert.Equal(CheckStatus.Warn, check.Status);
        Assert.Equal("The last start did not finish after the interface scaler went in. Relight's crash guard has switched the interface scaler off; everything else stays on.", check.Detail);
        Assert.Equal("That scaler is from a release before 1.0: 'relight install' removes its settings from relight\\relight.cfg. 'relight report' collects the log.", check.Advice);
    }

    [Theory]
    [InlineData("32", "another program has it open")]
    [InlineData("5", "Windows refused access to it")]
    public void A_settings_file_the_loader_could_not_read_is_its_own_reason(string error, string why)
    {
        var check = After($"relight-loader 5 strikes=0 ui=on\r\nstopped: relight\\relight.cfg cannot be read (error {error})\r\ndone\r\n");

        Assert.Equal(CheckStatus.Warn, check.Status);
        Assert.Equal($"The loader stopped: relight\\relight.cfg cannot be read (error {error}): {why}. Nothing was applied on that start.", check.Detail);
        Assert.Equal("Close any editor, backup or antivirus program that may hold relight\\relight.cfg, then start the game again. If it keeps happening, 'relight install' writes the file again.", check.Advice);
    }

    [Fact]
    public void A_clean_observe_is_worded_as_no_free_seen_not_as_proof()
    {
        var check = After("relight-loader 5 strikes=0 ui=on\r\napplying\r\nk1dc loaded\r\nmemfix applied 4/4 waited=3 ms\r\nsavefix applied mode=observe\r\ndone\r\nhealthy\r\nsavefix observed saves=2 hits=42 distinct=42 repeats=0 changed=0 refused=0\r\nexit\r\n", cfg: "enabled=1\r\nk1dc=1\r\nmemfix=1\r\nsavefix=2\r\n");

        Assert.Equal(CheckStatus.Pass, check.Status);
        Assert.Contains("save fix observing: 42 save buffer(s) looked at over 2 saves; no free was seen (none handed out again, none changed). That is not proof that the game never frees it: Windows may leave a freed buffer as it was and hand its place out much later. Send the report: the decision to switch it on is taken from it", check.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("what a forgotten buffer looks like", check.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void The_size_limit_lines_are_not_mistaken_for_trouble()
    {
        var check = After(LoaderLogBuilder.For(5).SaveFix("observe").Healthy().SaveFixLogLimit().SaveFixObserved(3, 60, 60).Exit(0).Text().Replace("healthy\r\n", "healthy\r\nnotes: limit reached, no more panel lines in this log\r\n", StringComparison.Ordinal), cfg: "enabled=1\r\nk1dc=1\r\nmemfix=1\r\nsavefix=2\r\n");

        Assert.Equal(CheckStatus.Pass, check.Status);
        Assert.Contains("60 save buffer(s) looked at over 3 saves", check.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Save_fix_counts_cut_off_by_the_size_limit_of_a_start_that_did_not_exit_are_called_old()
    {
        var check = After(LoaderLogBuilder.For(5).SaveFix("observe").Healthy().SaveFixObserved(2, 42, 42).SaveFixLogLimit(), cfg: "enabled=1\r\nk1dc=1\r\nmemfix=1\r\nsavefix=2\r\n");

        Assert.Equal(CheckStatus.Warn, check.Status);
        Assert.Contains("the log reached its size limit and the game did not exit normally, so the save fix's newest counts are missing: judge nothing from this session", check.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_long_log_keeps_its_first_line_and_its_end()
    {
        var log = new StringBuilder("relight-loader 4 strikes=1 ui=on\r\nk1dc loaded\r\napplying\r\nmemfix applied 4/4 waited=3 ms\r\nsavefix applied mode=observe\r\nhealthy\r\n");
        for (var i = 0; i < 40000; i++)
        {
            log.Append("panel 0x0badf00d 0,0,640,480 controls=12 left: a control is not as documented\r\n");
            if (i % 1000 == 0)
            {
                log.Append("savefix observed saves=1 hits=").Append(i).Append(" distinct=1 repeats=0 changed=0 refused=0\r\n");
            }
        }

        log.Append("savefix observed saves=5 hits=99 distinct=99 repeats=0 changed=0 refused=0\r\nexit\r\n");
        Assert.True(log.Length > 3_000_000);
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install();
        game.Add("relight/relight.log", log.ToString());

        var run = rig.Inspector.Inspect(null).Relight.LastRun;

        Assert.Equal(1, run.Strikes);
        Assert.Equal("relight-loader 4 strikes=1 ui=on", run.Lines[0]);
        Assert.Equal("exit", run.Lines[^1]);
        Assert.True(run.SaveFix is { Mode: "observe", Saves: 5, Hits: 99 });
        Assert.All(run.Lines, l => Assert.True(l.StartsWith("panel ", StringComparison.Ordinal) ? l.EndsWith("documented", StringComparison.Ordinal) : true, l)); // no line cut in half at the seam
    }

    private static string V7(string guard, string end = "healthy\r\nk1dc nul guard handed=1 calls=3 terminated=2 passed=1 nomem=0 missing=0\r\n\r\nexit t=95000\r\n") =>
        LoaderLogBuilder.For(7).NulGuardLine(guard.Length == 0 ? null : guard.TrimEnd('\r', '\n')).Text() + end;

    private static LoaderRun Read(string log)
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install();
        game.Played(log);
        return rig.Inspector.Inspect(null).Relight.LastRun;
    }

    [Theory]
    [InlineData("relight-loader 9 strikes=0 ui=on", 9, 0)]
    [InlineData("relight-loader 10 strikes=1 ui=off", 10, 1)]     // M2: every digit of the number, not its first
    [InlineData("relight-loader 12 strikes=0 ui=on", 12, 0)]
    [InlineData("relight-loader 9999 strikes=2 ui=on", 9999, 2)]
    [InlineData("relight-loader 9", 9, 0)]
    [InlineData("relight-loader 8x strikes=0 ui=on", 0, 0)]       // a number ends at a space or at the line's end
    [InlineData("relight-loader 12345 strikes=0 ui=on", 0, 0)]    // more than four digits is no version the loader writes
    [InlineData("relight-loader  9 strikes=0 ui=on", 0, 0)]
    [InlineData("relight-loader x strikes=0 ui=on", 0, 0)]
    [InlineData("relight-loader ", 0, 0)]
    [InlineData("relight-loader", 0, 0)]
    [InlineData("the loader 9 strikes=0 ui=on", 0, 0)]
    public void The_loaders_version_is_every_digit_on_the_first_line(string header, int version, int strikes)
    {
        var run = Read(header + "\r\napplying t=31\r\nk1dc off in relight.cfg\r\ngate reached\r\nmemfix applied 4/4 waited=3 ms\r\nsavefix off\r\nwide off\r\ngate released held=6 ms\r\ndone\r\nhealthy\r\n\r\nexit t=95000\r\n");

        Assert.Equal(version, run.Version);
        Assert.Equal(strikes, run.Strikes);
    }

    [Fact]
    public void A_log_of_loader_10_is_read_as_a_current_one_not_as_loader_1()
    {
        // Read as version 1, the HUD and the nul guard of such a log were not looked at (M2).
        var run = Read("relight-loader 10 strikes=0 ui=on\r\napplying t=31\r\nk1dc loaded\r\nk1dc nul guard in\r\ngate reached\r\nmemfix applied 4/4 waited=3 ms\r\nsavefix off\r\nwide applied 1920x1200\r\nhud hooks in\r\nhud applied\r\ngate released held=6 ms\r\ndone\r\napplying hud\r\nhud pinned mipc28x6 800x600 to 1920x1200: moved=9 kept=14\r\nhealthy\r\n\r\nexit t=95000\r\n");

        Assert.Equal(10, run.Version);
        Assert.True(run.Hud is { Pinned: true, Moved: 9 });
        Assert.NotNull(run.NulGuard);
    }

    [Fact]
    public void The_nul_guard_is_read_with_its_newest_counts()
    {
        // M5g: loader 7 wraps the graphics fix's GetProcAddress so Intel's OpenGL driver gets NUL-terminated shader
        // text. It writes its counts again whenever they have grown: the last line is the newest.
        var run = Read(V7("k1dc nul guard in\r\n", "k1dc nul guard handed=1 calls=1 terminated=1 passed=0 nomem=0 missing=0\r\nhealthy\r\nk1dc nul guard handed=2 calls=9 terminated=7 passed=1 nomem=1 missing=4294967295\r\n\r\nexit t=95000\r\n"));

        Assert.Equal(7, run.Version);
        Assert.Equal(new NulGuardRun(true, null, 2, 9, 7, 1, 1, 4294967295), run.NulGuard);
    }

    [Fact]
    public void A_counts_line_with_a_number_past_32_bits_is_skipped_whole()
    {
        var run = Read(V7("k1dc nul guard in\r\n", "k1dc nul guard handed=1 calls=3 terminated=3 passed=0 nomem=0 missing=0\r\nhealthy\r\nk1dc nul guard handed=2 calls=9999999999 terminated=7 passed=1 nomem=0 missing=0\r\n\r\nexit t=95000\r\n"));

        Assert.Equal(new NulGuardRun(true, null, 1, 3, 3, 0, 0, 0), run.NulGuard);
    }

    [Theory]
    [InlineData("k1dc nul guard not in: the fix's image cannot be read", "the fix's image cannot be read")]
    [InlineData("k1dc nul guard not in: the fix does not import GetProcAddress by name", "the fix does not import GetProcAddress by name")]
    [InlineData("k1dc nul guard not in: its GetProcAddress slot is empty", "its GetProcAddress slot is empty")]
    [InlineData("k1dc nul guard not in: its GetProcAddress slot could not be written", "its GetProcAddress slot could not be written")]
    [InlineData("k1dc nul guard not in: its GetProcAddress slot is not aligned", "its GetProcAddress slot is not aligned")]
    [InlineData("k1dc nul guard off (test build)", "test build")]
    public void A_nul_guard_that_did_not_go_in_is_a_worry_with_its_reason(string line, string reason)
    {
        var log = V7(line + "\r\n", "healthy\r\nk1dc nul guard handed=0 calls=0 terminated=0 passed=0 nomem=0 missing=0\r\n\r\nexit t=95000\r\n");

        Assert.Equal(new NulGuardRun(false, reason, 0, 0, 0, 0, 0, 0), Read(log).NulGuard);
        var check = After(log);
        Assert.Equal(CheckStatus.Warn, check.Status);
        Assert.Contains("Relight's workaround for Intel's OpenGL driver is not in: " + reason + ". That matters on Intel Arc graphics, where the graphics fix then crashes the game", check.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_nul_guard_that_went_in_is_reported_with_the_programs_it_terminated()
    {
        var check = After(V7("k1dc nul guard in\r\n"));

        Assert.Equal(CheckStatus.Pass, check.Status);
        Assert.Equal("Graphics fix loaded; Intel driver workaround in: 2 program(s) handed over terminated; crash guards applied; the fix reports: hooks installed=28/28 waited=0.345, accepted by the game.", check.Detail);
    }

    [Fact]
    public void A_nul_guard_before_the_fix_compiled_its_programs_says_so()
    {
        var check = After(V7("k1dc nul guard in\r\n", "k1dc nul guard handed=1 calls=0 terminated=0 passed=0 nomem=0 missing=0\r\nhealthy\r\n\r\nexit t=95000\r\n"));

        Assert.Equal(CheckStatus.Pass, check.Status);
        Assert.Contains("Intel driver workaround in: the fix had not compiled its programs yet", check.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_nul_guard_that_terminated_none_of_its_calls_is_a_worry()
    {
        var check = After(V7("k1dc nul guard in\r\n", "healthy\r\nk1dc nul guard handed=1 calls=4 terminated=0 passed=4 nomem=0 missing=0\r\n\r\nexit t=95000\r\n"));

        Assert.Equal(CheckStatus.Warn, check.Status);
        Assert.Contains("the Intel driver workaround saw 4 program call(s) and terminated none of them, which matters on Intel Arc graphics", check.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_nul_guard_that_could_not_copy_or_call_is_a_worry()
    {
        var check = After(V7("k1dc nul guard in\r\n", "healthy\r\nk1dc nul guard handed=1 calls=5 terminated=2 passed=0 nomem=2 missing=1\r\n\r\nexit t=95000\r\n"));

        Assert.Equal(CheckStatus.Warn, check.Status);
        Assert.Contains("the Intel driver workaround passed 2 program(s) on unterminated for lack of memory and had no driver function for 1 call(s), which matters on Intel Arc graphics", check.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Loader_10_adds_the_lookups_it_declined_as_the_last_count_and_older_logs_have_none()
    {
        // Loader 10: "... missing=N declined=N" (a later lookup of a name that returned another address got the
        // driver's own function, unwrapped). Loaders 7 to 9 end at "missing=".
        var ten = Read(LoaderLogBuilder.V10().NulGuardCounts(1, 67, 67).Healthy().NulGuardCounts(2, 70, 67, declined: 3).Exit(95000));
        Assert.Equal(10, ten.Version);
        Assert.Equal(new NulGuardRun(true, null, 2, 70, 67, 0, 0, 0, 3), ten.NulGuard);
        Assert.Contains("k1dc nul guard handed=2 calls=70 terminated=67 passed=0 nomem=0 missing=0 declined=3", ten.Lines);

        var nine = Read(LoaderLogBuilder.V9().NulGuardCounts(1, 67, 67).Healthy().Exit(95000));
        Assert.Equal(new NulGuardRun(true, null, 1, 67, 67, 0, 0, 0), nine.NulGuard);
        Assert.Equal(0u, nine.NulGuard!.Declined);
        Assert.DoesNotContain("declined", LoaderLogBuilder.V9().NulGuardCounts(1, 67, 67).Text(), StringComparison.Ordinal);
        Assert.DoesNotContain("declined", LoaderLogBuilder.V8().NulGuardCounts(1, 67, 67).Text(), StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => LoaderLogBuilder.V9().NulGuardCounts(1, 67, 67, declined: 1));

        // The new count is the LAST field and a whole number of 32 bits: anything else is no counts line, and the one before it stands.
        var odd = Read(V7("k1dc nul guard in\r\n", "k1dc nul guard handed=1 calls=3 terminated=3 passed=0 nomem=0 missing=0 declined=1\r\nhealthy\r\n"
            + "k1dc nul guard handed=2 calls=9 terminated=9 passed=0 nomem=0 missing=0 declined=9999999999\r\n"
            + "k1dc nul guard handed=2 calls=9 terminated=9 passed=0 nomem=0 missing=0 declined=2 more=1\r\n"
            + "k1dc nul guard handed=2 calls=9 terminated=9 passed=0 nomem=0 declined=2 missing=0\r\n\r\nexit t=95000\r\n"));
        Assert.Equal(new NulGuardRun(true, null, 1, 3, 3, 0, 0, 0, 1), odd.NulGuard);
    }

    [Fact]
    public void A_nul_guard_that_declined_a_lookup_is_a_worry_and_none_is_not_mentioned()
    {
        var declined = After(LoaderLogBuilder.V10().NulGuardCounts(1, 67, 67).Healthy().NulGuardCounts(2, 70, 67, declined: 3).Exit(95000));
        Assert.Equal(CheckStatus.Warn, declined.Status);
        Assert.Contains("the Intel driver workaround had 3 lookup(s) declined (the graphics fix got the driver's own function there, unwrapped), which matters on Intel Arc graphics", declined.Detail, StringComparison.Ordinal);

        var none = After(LoaderLogBuilder.V10().NulGuardCounts(1, 67, 67).Healthy().Exit(95000));
        Assert.Equal(CheckStatus.Pass, none.Status);
        Assert.DoesNotContain("declined", none.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_reason_the_tool_has_never_seen_after_hud_not_pinned_is_shown_as_it_is()
    {
        // Loader 10 may leave the HUD with new reasons after the same prefix: the tool shows the loader's words, whatever they are.
        var log = LoaderLogBuilder.V9().Wide("1920x1200").Healthy().Exit(95000).Text()
            .Replace("hud: no HUD layout seen\r\n", "hud: no HUD layout seen\r\nlayout 0x0A3F1C20 mipc28x6\r\nhud not pinned: a reason of a later loader (7 of 9)\r\n", StringComparison.Ordinal);
        Assert.Contains("(7 of 9)", log, StringComparison.Ordinal);

        var check = After(log, new InstallOptions(Resolution: ResolutionChoice.Native));
        var run = Read(log);

        Assert.Equal(new HudRun(false, null, null, null, 0, 0, "a reason of a later loader (7 of 9)"), run.Hud);
        Assert.Equal(CheckStatus.Warn, check.Status);
        Assert.Contains("HUD not pinned: a reason of a later loader (7 of 9)", check.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Loader_10s_lost_hud_line_is_said_mildly_and_is_not_no_layout_seen()
    {
        // Loader 10: "hud: a HUD layout was seen; the line that says what became of it was lost" (its note found the
        // ring full, or the log had no room). The HUD did load: not "no layout seen yet", and no failure.
        string log = LoaderLogBuilder.V10().Wide("1920x1200").HudResultLost().Healthy().NulGuardCounts(1, 67, 67).Exit(95000);
        Assert.Contains("healthy\r\nhud: a HUD layout was seen; the line that says what became of it was lost\r\n", log, StringComparison.Ordinal);
        Assert.DoesNotContain("no HUD layout seen", log, StringComparison.Ordinal);

        var run = Read(log);
        var check = After(log, new InstallOptions(Resolution: ResolutionChoice.Native));

        Assert.Equal(new HudRun(false, null, null, null, 0, 0, HudRun.ResultLost), run.Hud);
        Assert.Equal(CheckStatus.Pass, check.Status);
        Assert.Contains("HUD pinning in; the game showed its HUD, but the log line that says what became of it was lost", check.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("no HUD layout seen yet", check.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_protection_the_loader_could_not_put_back_is_a_worry_each()
    {
        // Loader 10's two new warnings: the change itself worked, a page of imports stayed writable.
        string log = LoaderLogBuilder.V10().GateSlotsLeftWritable(2).NulGuardPageLeftWritable().Healthy().NulGuardCounts(1, 67, 67).Exit(95000);
        Assert.Contains("k1dc nul guard in\r\nk1dc nul guard: the protection of the fix's import page could not be put back\r\ngate reached\r\ngate: the protection of 2 import slot(s) could not be put back\r\n", log, StringComparison.Ordinal);

        var check = After(log);

        Assert.Equal(CheckStatus.Warn, check.Status);
        Assert.Contains("the start gate could not put the protection of 2 import slot(s) of the game back (the gate worked; that memory stayed writable)", check.Detail, StringComparison.Ordinal);
        Assert.Contains("the Intel driver workaround could not put the protection of the graphics fix's import page back (the workaround is in; that memory stayed writable)", check.Detail, StringComparison.Ordinal);
        Assert.Contains("Intel driver workaround in: 67 program(s) handed over terminated", check.Detail, StringComparison.Ordinal);

        var clean = After(LoaderLogBuilder.V10().Healthy().NulGuardCounts(1, 67, 67).Exit(95000));
        Assert.Equal(CheckStatus.Pass, clean.Status);
        Assert.DoesNotContain("protection", clean.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Loader_13s_new_lines_read_as_before_and_a_code_page_left_writable_is_a_worry()
    {
        // Announced for loader 13 (2026-12-18): times, the heartbeat, the died start's log kept, a code page's protection.
        string good = LoaderLogBuilder.For(13).Times().NulGuardCounts(1, 67, 67).Healthy().Exit(95000);
        Assert.Contains("k1dc loaded\r\nk1dc t=412\r\n", good, StringComparison.Ordinal);
        Assert.Contains("gate reached\r\ngate t=1388\r\n", good, StringComparison.Ordinal);
        Assert.Contains("alive t=15031\r\nhealthy\r\n", good, StringComparison.Ordinal);
        var clean = After(good);
        Assert.Equal(CheckStatus.Pass, clean.Status);
        Assert.Equal(After(LoaderLogBuilder.For(13).NulGuardCounts(1, 67, 67).Healthy().Exit(95000)).Detail, clean.Detail); // the new lines add nothing

        var rx = After(LoaderLogBuilder.For(13).Times().CodePageLeft("memfix", writable: false).NulGuardCounts(1, 67, 67).Healthy().Exit(95000));
        Assert.Equal(CheckStatus.Pass, rx.Status); // read and execute: the code cannot be written

        var writable = After(LoaderLogBuilder.For(13).Times().CodePageLeft("memfix", writable: true).NulGuardCounts(1, 67, 67).Healthy().Exit(95000));
        Assert.Equal(CheckStatus.Warn, writable.Status);
        Assert.Contains("a page of the game's code that memfix changed could not get its protection back (the change is in; that memory stayed writable for that session; if it happens at every start, send 'relight report')", writable.Detail, StringComparison.Ordinal);
        Assert.False(string.IsNullOrEmpty(writable.Advice));

        // A skipped start that kept the died start's log reads as the skipped start it is.
        var skipped = After(LoaderLogBuilder.For(13).Strikes(1).DiedLogKept(48213).SkippedByGuard().Exit(20000));
        Assert.Equal(After(LoaderLogBuilder.For(13).Strikes(1).SkippedByGuard().Exit(20000)).Status, skipped.Status);
        Assert.StartsWith("The loader stopped: the last start did not finish", skipped.Detail, StringComparison.Ordinal);
        foreach (var line in new[] { LoaderLogBuilder.For(13).DiedLogKept(1048576, longer: true).Text(), LoaderLogBuilder.For(13).DiedLogKept(512, error: 112).Text(), LoaderLogBuilder.For(13).DiedLogKept(null).Text() })
        {
            Assert.Contains("\r\ndied log ", line, StringComparison.Ordinal);
        }

        // A group put back after a failed write reads as loader 12's failed write did.
        string putBack = LoaderLogBuilder.For(13).PuttingBack("memfix").NulGuardCounts(1, 67, 67).Healthy().Exit(95000);
        Assert.Contains("putting back memfix after a failed write at 0x00401000\r\nmemfix not applied: write failed at 0x00401000\r\n", putBack, StringComparison.Ordinal);
        Assert.Equal(CheckStatus.Warn, After(putBack).Status);
        Assert.Throws<InvalidOperationException>(() => LoaderLogBuilder.For(12).Times());

        // Loader 14 (M14/N1): a refused put-back leaves the page writable; "read and execute now" was loader 13's alone.
        Assert.Throws<InvalidOperationException>(() => LoaderLogBuilder.For(14).CodePageLeft("memfix", writable: false));
        Assert.Equal(CheckStatus.Warn, After(LoaderLogBuilder.For(14).Times().CodePageLeft("memfix", writable: true).NulGuardCounts(1, 67, 67).Healthy().Exit(95000)).Status);
    }

    [Fact]
    public void A_page_left_writable_while_its_group_was_put_back_is_not_called_a_change_that_is_in()
    {
        // Native review of 1.3.0: a write fails part way, the group is put back, and Windows refuses a page its
        // protection during that (loader-run's failwrite scenario). The lines are in the loader's order.
        string log = LoaderLogBuilder.For(14).Times().PuttingBack("memfix").CodePageLeft("memfix", writable: true).NulGuardCounts(1, 67, 67).Healthy().Exit(95000);
        const string PuttingBack = "putting back memfix after a failed write at 0x00401000\r\n";
        const string Page = "code page 0x00401000 (memfix): the protection could not be put back; it stays writable (error 5)\r\n";
        Assert.Contains(Page, log, StringComparison.Ordinal);
        log = log.Replace(Page, string.Empty, StringComparison.Ordinal).Replace(PuttingBack, PuttingBack + Page, StringComparison.Ordinal);

        var check = After(log);

        Assert.Equal(CheckStatus.Warn, check.Status);
        Assert.DoesNotContain("the change is in", check.Detail, StringComparison.Ordinal);
        Assert.Contains("a page of the game's code could not get its protection back while memfix was going in (memfix was not applied; that memory stayed writable for that session; if it happens at every start, send 'relight report')", check.Detail, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("headers not readable")]
    [InlineData("odd optional header size")]
    [InlineData("odd code section")]
    public void A_new_reason_why_this_is_not_the_steam_game_is_shown_as_the_loader_wrote_it(string reason)
    {
        var check = After(LoaderLogBuilder.V10().Stopped($"this is not the Steam game Relight knows ({reason})").Exit(61000));

        Assert.Equal(CheckStatus.Warn, check.Status);
        Assert.Equal($"The loader stopped: this is not the Steam game Relight knows ({reason})", check.Detail);
    }

    private const string Loader10Reason = "stopped after some controls were moved: the panel can no longer be written";

    [Theory]
    [InlineData("stopped part-way: some controls could not be put back and stay moved")]
    [InlineData("a control changed while the panel was being moved; every control was put back (at control 4 of 108)")]
    [InlineData("the set-rectangle function is not as documented; HUD pinning stopped, some controls stay moved")]
    [InlineData(Loader10Reason)]
    public void A_reason_for_a_hud_put_back_or_left_part_way_is_shown_as_it_was_written(string reason)
    {
        // Loader 10 wrote its own words for a HUD left half pinned; a 1.1 tool still reads its log (verify before the
        // first start with the new loader). The builder holds lines to today's words, so that one is swapped in.
        const string Stand = "stopped part-way: some controls could not be put back and stay moved";
        string log = LoaderLogBuilder.V10().Wide("1920x1200").HudLeft(reason == Loader10Reason ? Stand : reason).Healthy().NulGuardCounts(1, 67, 67).Exit(95000);
        log = log.Replace("hud not pinned: " + Stand, "hud not pinned: " + reason, StringComparison.Ordinal);

        Assert.Equal(new HudRun(false, null, null, null, 0, 0, reason), Read(log).Hud);
        var check = After(log, new InstallOptions(Resolution: ResolutionChoice.Native));
        Assert.Equal(CheckStatus.Warn, check.Status);
        Assert.Contains("HUD not pinned: " + reason, check.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_loader_7_log_without_the_nul_guard_is_a_worry()
    {
        var log = V7(string.Empty, "healthy\r\n\r\nexit t=95000\r\n");

        Assert.Null(Read(log).NulGuard);
        var check = After(log);
        Assert.Equal(CheckStatus.Warn, check.Status);
        Assert.Contains("the loader did not report its Intel driver workaround", check.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void The_nul_guard_means_nothing_to_older_logs_or_without_the_graphics_fix()
    {
        var older = After(V7(string.Empty, "healthy\r\n\r\nexit t=95000\r\n").Replace("relight-loader 7", "relight-loader 6", StringComparison.Ordinal));
        Assert.Equal(CheckStatus.Pass, older.Status);
        Assert.Equal("Graphics fix loaded; crash guards applied; the fix reports: hooks installed=28/28 waited=0.345, accepted by the game.", older.Detail);

        var off = After("relight-loader 7 strikes=0 ui=on\r\napplying t=31\r\nk1dc off in relight.cfg\r\ngate reached\r\nmemfix applied 4/4 waited=3 ms\r\nsavefix off\r\ndone\r\nhealthy\r\n\r\nexit t=95000\r\n", cfg: "enabled=1\r\nk1dc=0\r\nmemfix=1\r\n");
        Assert.Equal(CheckStatus.Pass, off.Status);
        Assert.DoesNotContain("Intel", off.Detail, StringComparison.Ordinal);
    }
}
