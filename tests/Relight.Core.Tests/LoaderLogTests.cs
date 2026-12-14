using System.Text;
using Relight.Core.Changes;
using Relight.Core.Doctor;
using Relight.Core.Games;
using Relight.TestKit;

namespace Relight.Core.Tests;

/// <summary>How the tool reads the words of loader 5 (M5c): new reasons, size limits, the new order, and long logs.</summary>
public class LoaderLogTests
{
    private const string FixLog = "hooks installed=28/28 waited=0.3\ncapability ati_fragment_shader=accepted\n";

    private static InstallOptions Scaled => new(Resolution: ResolutionChoice.Native, Interface: InterfaceChoice.Auto);

    private static CheckResult After(string log, InstallOptions? options = null, string? cfg = null)
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install(options);
        if (cfg is not null)
        {
            game.Files.File.WriteAllText(game.InGame("relight/relight.cfg"), cfg);
        }

        game.Add("relight/relight.log", log);
        game.Add("logs/K1DriverCompat.log", FixLog);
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
    public void Install_and_verify_read_a_start_that_died_alike(string log, bool died)
    {
        // Pins the one "start that died" rule (began applying, no healthy, no exit) that the install plan's
        // crash-guard reset and verify's last-run check share.
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install();
        game.Add("relight/relight.log", log);
        game.Add("logs/K1DriverCompat.log", FixLog);
        var state = rig.Inspector.Inspect(null);

        Assert.Equal(died, rig.Planner.Plan(state, new InstallOptions(), "t").ClearGuard);
        Assert.Equal(died, LastRun.Check(state).Detail.StartsWith("The last start did not finish", StringComparison.Ordinal));
    }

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
        Assert.Equal("Graphics fix loaded; crash guards applied; the fix reports: hooks installed=28/28 waited=0.3, accepted by the game.", check.Detail);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void A_start_that_died_after_the_scaler_went_in_switches_only_the_scaler_off(int strikes)
    {
        var check = After($"relight-loader 5 strikes={strikes} ui=on\r\napplying\r\nk1dc loaded\r\nmemfix applied 4/4 waited=3 ms\r\napplying ui\r\nui applied s=2\r\ndone\r\n", Scaled);

        Assert.Equal(CheckStatus.Warn, check.Status);
        Assert.Equal("The last start did not finish after the interface scaler went in. Relight's crash guard has switched the interface scaler off; everything else stays on.", check.Detail);
        Assert.Equal("The scaler stays off until you run 'relight install', which tries it again. To keep it off for good: 'relight install --ui-scale off'. 'relight report' collects the log.", check.Advice);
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
        var check = After("relight-loader 5 strikes=0 ui=on\r\napplying\r\nk1dc loaded\r\nmemfix applied 4/4 waited=3 ms\r\nsavefix applied mode=observe\r\ndone\r\nhealthy\r\nnotes: limit reached, no more panel lines in this log\r\nsavefix: log size limit reached; the counts are written once more when the game exits\r\nsavefix observed saves=3 hits=60 distinct=60 repeats=0 changed=0 refused=0\r\nexit\r\n", cfg: "enabled=1\r\nk1dc=1\r\nmemfix=1\r\nsavefix=2\r\n");

        Assert.Equal(CheckStatus.Pass, check.Status);
        Assert.Contains("60 save buffer(s) looked at over 3 saves", check.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Save_fix_counts_cut_off_by_the_size_limit_of_a_start_that_did_not_exit_are_called_old()
    {
        var check = After("relight-loader 5 strikes=0 ui=on\r\napplying\r\nk1dc loaded\r\nmemfix applied 4/4 waited=3 ms\r\nsavefix applied mode=observe\r\ndone\r\nhealthy\r\nsavefix observed saves=2 hits=42 distinct=42 repeats=0 changed=0 refused=0\r\nsavefix: log size limit reached; the counts are written once more when the game exits\r\n", cfg: "enabled=1\r\nk1dc=1\r\nmemfix=1\r\nsavefix=2\r\n");

        Assert.Equal(CheckStatus.Warn, check.Status);
        Assert.Contains("the log reached its size limit and the game did not exit normally, so the save fix's newest counts are missing: judge nothing from this session", check.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void The_panel_count_says_when_the_log_stopped_listing_panels()
    {
        var check = After("relight-loader 5 strikes=0 ui=on\r\napplying\r\nk1dc loaded\r\nmemfix applied 4/4 waited=3 ms\r\nwide applied 1920x1200\r\napplying ui\r\nui applied s=2\r\nuifonts applied\r\npanel 0x1 0,0,640,480 controls=3 scaled\r\nnotes: limit reached, no more panel lines in this log\r\ndone\r\nhealthy\r\nexit\r\n", Scaled);

        Assert.Contains("interface x2 with text: 1 menu(s) enlarged, 0 panel(s) left at original size (the log stopped listing panels at its size limit, so there were more)", check.Detail, StringComparison.Ordinal);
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
}
