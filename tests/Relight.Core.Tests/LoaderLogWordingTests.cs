using System.Text.RegularExpressions;
using Relight.Core.Changes;
using Relight.Core.Doctor;
using Relight.Core.Games;
using Relight.TestKit;

namespace Relight.Core.Tests;

/// <summary>
/// The loader (C) writes relight.log and the tool (C#) reads it; nothing but these tests ties the two wordings
/// together on the build machine (test review T1). The reader's words are held against the loader's source, the test
/// kit's log builder writes whole logs in the loader's order, and one whole log of each version is read back.
/// </summary>
public partial class LoaderLogWordingTests
{
    private static string Source(params string[] path) => File.ReadAllText(Path.Combine([RepoPaths.Root, .. path]));

    /// <summary>The texts the tool's log reader compares a line with: what stands in StartsWith, Contains, Has and the like.</summary>
    [GeneratedRegex("(?:StartsWith|EndsWith|Contains|Has|TimeOf|IndexOf)\\((?:[A-Za-z\\[\\]. ]+, )?\"((?:[^\"\\\\]|\\\\.)*)\"|(?:==|!=|\\bis|\\bor|const string \\w+ =) \"((?:[^\"\\\\]|\\\\.)*)\"")]
    private static partial Regex Compared();

    /// <summary>
    /// Texts in the reader's code that are not the loader's log: the graphics fix's own log, module names of crash
    /// records, relight.cfg's words, and the tool's own sentences. Everything else the reader compares must be loader wording.
    /// </summary>
    private static readonly string[] NotTheLoadersLog =
    [
        "hooks ", "ati_fragment_shader=accepted", "installed=28/28",              // logs\K1DriverCompat.log
        "ig", "nvogl", "atio", "atig", ".asi", "ntdll.dll", "kernelbase.dll", "kernel32.dll", "c0000374",  // Windows' crash record
        "32", "33", "5",                                                           // Windows error numbers after "(error "
        "observe", "ui applied s=2", "ui applied s=4",                           // values after a prefix that is checked
        "install", "last-run", "Last game start", "Relight", "windows-record", "Windows crash record", "files", "payload", "backups", "exe", "settings", "loader", "k1dc",
        "interface scaling is retired", " ", " left: ", "=", "name",
    ];

    /// <summary>
    /// Words only older loaders wrote, still read from an old log and no longer in the source: the scaler's guard line
    /// (before loader 8), and the interface scaler's lines of loader 11 (gone with loader 12).
    /// </summary>
    private static readonly string[] OlderLoadersOnly =
    [
        "ui skipped", "applying ui", "ui not applied", "uifonts applied", "uirows applied", "panel ", " scaled", "ui applied s=", "ui observing", "ui stopped: ", "ui seen ", "ui seen control ",
    ];

    [Fact]
    public void Every_text_the_tool_looks_for_in_the_loaders_log_is_one_the_loader_writes()
    {
        var reader = Source("src", "Relight.Core", "Changes", "StateReader.cs");
        var verifier = Source("src", "Relight.Core", "Changes", "Verifier.cs");
        var run = Source("src", "Relight.Core", "Games", "GameState.cs");
        // StateReader from ReadLastRun on, verify's LastRun class, and LoaderRun: the code that reads the loader's log.
        var code = reader[reader.IndexOf("private LoaderRun ReadLastRun", StringComparison.Ordinal)..]
            + verifier[verifier.IndexOf("public static partial class LastRun", StringComparison.Ordinal)..]
            + run[run.IndexOf("public sealed record LoaderRun", StringComparison.Ordinal)..run.IndexOf("public sealed record SaveFixRun", StringComparison.Ordinal)];
        code = string.Join('\n', code.Split('\n').Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)));   // not the comments
        var compared = Compared().Matches(code)
            .Select(m => Regex.Unescape(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value))
            .Where(t => t.Length > 0 && !NotTheLoadersLog.Contains(t, StringComparer.Ordinal) && !OlderLoadersOnly.Contains(t, StringComparer.Ordinal))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        // The scan finds them: these are the reader's words, each as it stands in the code.
        Assert.Superset(
            new HashSet<string>(["k1dc loaded", "memfix applied ", "wide applied ", "wide not applied", "gate reached", "healthy", "applying", "exit", "applying hud",
                "hud pinned ", "hud not pinned: ", "hud skipped: ", "hud skipped:", "hud: no HUD layout seen", "hud off in relight.cfg", "k1dc nul guard in", "k1dc nul guard not in: ",
                "k1dc nul guard off (test build)", "savefix applied mode=", "savefix not applied", "savefix observed ", "savefix freed=", "savefix: log size limit reached",
                "notes: limit reached", "stopped:", "did not finish", " off in relight.cfg", "strikes=", "ui=off", "relight-loader ", " disarmed=1",
                "stopped: relight\\relight.cfg cannot be read (error "]),
            new HashSet<string>(compared));
        var unknown = compared.Where(text => !LoaderWords.LogsOrWill(text)).ToList(); // "or will": announced for the loader, not yet in this branch's source
        Assert.True(unknown.Count == 0, "The tool looks for these in the loader's log, and no log_text call in native/loader writes them: \"" + string.Join("\", \"", unknown) + "\"");

        // The two patterns the reader matches whole lines with, piece by piece.
        foreach (var piece in new[] { "hud pinned ", " to ", ": moved=", " kept=", " stretched=", "k1dc nul guard handed=", " calls=", " terminated=", " passed=", " nomem=", " missing=" })
        {
            Assert.Contains(piece, reader, StringComparison.Ordinal);
            Assert.True(LoaderWords.Logs(piece), piece);
        }

        // Loader 10's last count: read already, and written by the loader's source or still only announced for it.
        Assert.Contains(" declined=", reader, StringComparison.Ordinal);
        Assert.True(LoaderWords.LogsOrWill(" declined="));
    }

    [GeneratedRegex("const struct rl_group rl_(\\w+) = \\{ \"(\\w+)\"")]
    private static partial Regex Group();

    [Fact]
    public void A_patch_group_that_does_not_go_in_leaves_a_line_the_tool_reads()
    {
        // apply_group writes "<group> not applied: <why>" (apply.c). For each group the shipped loader applies, verify
        // must make something of that: M1 was "hud not applied", which nothing read.
        var groups = Group().Matches(Source("native", "loader", "patches.c")).Select(m => m.Groups[2].Value).ToList();
        Assert.Equal(["memfix", "wide", "hud", "uinames", "savefix"], groups);
        Assert.True(LoaderWords.Logs(" not applied: these places do not hold the expected code:"));

        foreach (var group in new[] { "memfix", "wide", "savefix" })
        {
            var check = Check(LoaderLogBuilder.V9().Wide("1920x1200").Healthy().Exit(95000), log => log.Replace(group == "memfix" ? "memfix applied 4/4 waited=3 ms" : group == "wide" ? "wide applied 1920x1200" : "savefix off",
                group + " not applied: these places do not hold the expected code:\r\n  0x005DDE2C holds 8B 4E 04 51 E8", StringComparison.Ordinal));

            Assert.Equal(CheckStatus.Warn, check.Status);
            Assert.Contains(group + " not applied", check.Detail, StringComparison.Ordinal);
        }

        // The HUD pinning's two groups: the loader adds the line the tool reads after apply_group's own.
        var hud = Check(LoaderLogBuilder.V9().Wide("1920x1200").HudCallNotIn().Healthy().Exit(95000), log => log);
        Assert.Equal(CheckStatus.Warn, hud.Status);
        Assert.Contains("HUD not pinned: the panel-loaded call did not go in", hud.Detail, StringComparison.Ordinal);
        var interfaceC = Source("native", "loader", "interface.c");
        // Loader 12 says it for the HUD alone (loader 11 also said "ui not applied: " for the interface scaler).
        Assert.Matches(@"if \(!apply_group\(&rl_uinames, &values\)\) \{\s+rl_ui_stop\(\);\s+log_text\(""hud not pinned: the layout-name call did not go in\\r\\n""\);", interfaceC);
        Assert.Matches(@"if \(!apply_group\(&rl_hud, &values\)\) \{[^}]*log_text\(""hud not pinned: the panel-loaded call did not go in\\r\\n""\);", interfaceC);
    }

    private static CheckResult Check(string log, Func<string, string> change)
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install(new InstallOptions(Resolution: ResolutionChoice.Native)).Outcome);
        game.Played(change(log));
        return LastRun.Check(rig.Inspector.Inspect(null));
    }

    [Fact]
    public void The_log_builder_writes_a_start_in_the_loaders_order()
    {
        // The order of loader_thread (loader.c), then of the session: read against the source once, here.
        Assert.Equal(
            "relight-loader 9 strikes=0 ui=on\r\napplying t=31\r\nk1dc loaded\r\nk1dc nul guard in\r\ngate reached\r\nmemfix applied 4/4 waited=3 ms\r\nsavefix off\r\nwide applied 1920x1200\r\nui off\r\n"
            + "hud hooks in\r\nhud applied\r\ngate released held=6 ms\r\ndone\r\nk1dc nul guard handed=1 calls=3 terminated=3 passed=0 nomem=0 missing=0\r\nhealthy\r\nhud: no HUD layout seen\r\n"
            + "applying hud t=41250\r\nlayout 0x0A3F1C20 mipc28x6\r\nhud control 548,6 -> 1668,6\r\nhud stretch 3,129 -> 3,129 1914x933\r\nhud pinned mipc28x6 800x600 to 1920x1200: moved=75 kept=30 stretched=3\r\nhud held\r\n\r\nexit t=95000\r\n",
            LoaderLogBuilder.V9().Wide("1920x1200").NulGuardCounts(1, 3, 3).Healthy().HudPinned().Exit(95000).ToString());
        Assert.Equal(
            "relight-loader 8 strikes=0 ui=on\r\napplying t=31\r\nk1dc loaded\r\nk1dc nul guard in\r\ngate reached\r\nmemfix applied 4/4 waited=3 ms\r\nsavefix off\r\nwide applied 1920x1200\r\nui off\r\n"
            + "hud hooks in\r\nhud applied\r\ngate released held=6 ms\r\ndone\r\nlayout 0x0A3F1C20 mipc28x6\r\nhud control 548,6 -> 1668,6\r\napplying hud\r\nhud pinned mipc28x6 800x600 to 1920x1200: moved=9 kept=14\r\nhealthy\r\n",
            LoaderLogBuilder.V8().Wide("1920x1200").HudPinned(9, 14).Healthy().ToString());
        Assert.Equal("relight-loader 9 strikes=1 ui=on\r\nstopped: the last start did not finish; nothing is applied this time\r\ndone\r\n\r\nexit t=8000\r\n", LoaderLogBuilder.V9().Strikes(1).SkippedByGuard().Exit(8000).ToString());
        Assert.Equal(
            "relight-loader 9 strikes=0 ui=off\r\napplying t=31\r\nk1dc off in relight.cfg\r\ngate missed\r\nmemfix off in relight.cfg\r\nsavefix off\r\nwide not applied: too late, the game had already started (1920x1080)\r\nui retired: ignored\r\n"
            + "hud skipped: the game did not survive a start with it; off until 'relight install' is run\r\ndone\r\n",
            LoaderLogBuilder.V9().GuardKeepsHudOff().GraphicsFixOff().CrashGuardsOff().WideTooLate("1920x1080").UiRetired().ToString());
        // Loader 11 does not blame the HUD alone: the flag covers the whole interface step (native review M10). Loader 12
        // keeps that line, and writes no "ui off": it has no interface scaler.
        Assert.Contains(LoaderLogBuilder.HudSkipped11 + "\r\n", LoaderLogBuilder.For(11).Wide("1920x1200").GuardKeepsHudOff().ToString(), StringComparison.Ordinal);
        Assert.Equal(
            "relight-loader 12 strikes=0 ui=off\r\napplying t=31\r\nk1dc loaded\r\nk1dc nul guard in\r\ngate reached\r\nmemfix applied 4/4 waited=3 ms\r\nsavefix off\r\nwide applied 1920x1200\r\n"
            + LoaderLogBuilder.HudSkipped11 + "\r\ngate released held=6 ms\r\ndone\r\n",
            LoaderLogBuilder.For(12).Wide("1920x1200").GuardKeepsHudOff().ToString());
        Assert.DoesNotContain("ui off", LoaderLogBuilder.For(12).Wide("1920x1200").Healthy().ToString(), StringComparison.Ordinal);

        // In order in the source too: each of these lines is logged after the one before it in loader_thread.
        var loader = Source("native", "loader", "loader.c");
        var thread = loader[loader.IndexOf("log_text(\"relight-loader \"", StringComparison.Ordinal)..];
        var at = 0;
        foreach (var text in new[] { "\"stopped: ", "\"applying t=\"", "load_graphics_fix();", "\"gate reached\\r\\n\"", "\"memfix applied \"", "apply_savefix();", "\"wide applied \"", "apply_interface();", "\"gate released held=\"", "\"done\\r\\n\"", "\"healthy\\r\\n\"", "report_hud_unseen();", "\"exit t=\"" })
        {
            var next = thread.IndexOf(text, at, StringComparison.Ordinal);
            Assert.True(next >= 0, $"{text} does not come after the line before it in loader.c");
            at = next;
        }
    }

    [Fact]
    public void A_log_in_words_the_loader_does_not_have_cannot_be_built()
    {
        Assert.Contains("the loader has no text", Assert.Throws<InvalidOperationException>(() => LoaderLogBuilder.V9().GraphicsFixRefused("not loaded").ToString()).Message, StringComparison.OrdinalIgnoreCase);
        Assert.Throws<InvalidOperationException>(() => LoaderLogBuilder.V9().Wide("1920x1200").HudLeft("not the configured size (1024x768)").ToString());
        Assert.Throws<InvalidOperationException>(() => LoaderLogBuilder.V9().HudPinned());   // without widescreen nothing is pinned
        Assert.Null(LoaderWords.Unknown("memfix not applied: after 10000 ms these places did not hold the expected code:"));
        Assert.Equal("ms these sites did not hold the expected code:", LoaderWords.Unknown("memfix not applied: after 10000 ms these sites did not hold the expected code:")?.Trim());
    }

    [Fact]
    public void A_line_announced_for_the_loader_is_allowed_only_until_the_loader_writes_it()
    {
        // "applying hud t=N" came with loader 9 this way; " declined=" is coming with loader 10 (the tool reads both
        // forms of the counts line already). Once native/loader writes an announced text, it must leave LoaderWords.Announced.
        Assert.All(LoaderWords.Announced, text => Assert.False(LoaderWords.Logs(text), $"native/loader now writes \"{text}\": take it out of LoaderWords.Announced"));
        Assert.True(LoaderLogBuilder.V9().Wide("1920x1200").HudChangedAt(41250).HudPinned().Text().Contains("\r\napplying hud t=41250\r\n", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(12)]
    public void A_whole_log_as_the_loader_writes_it_is_read_as_a_good_start(int version)
    {
        var log = LoaderLogBuilder.For(version).Wide("1920x1200").NulGuardCounts(1, 3, 3).HudPinned(9, 14, 2).Healthy().Exit(95000);
        var game = FakeGame.Create();
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install(new InstallOptions(Resolution: ResolutionChoice.Native)).Outcome);
        game.Played(log);

        var state = rig.Inspector.Inspect(null);
        var check = LastRun.Check(state);

        var run = state.Relight.LastRun;
        Assert.Equal(version, run.Version);
        Assert.False(run.DiedAfterApplying());
        Assert.True(run.AppliedHud());
        Assert.True(run is { FixLoaded: true, GuardsApplied: true, GateReached: true, Wide: "1920x1200", Strikes: 0 });
        Assert.Equal(new NulGuardRun(true, null, 1, 3, 3, 0, 0, 0), run.NulGuard);
        Assert.Equal(new HudRun(true, "mipc28x6", "800x600", "1920x1200", 9, 14, null) { Stretched = version == 8 ? 0 : 2 }, run.Hud);
        Assert.Equal(CheckStatus.Pass, check.Status);
        Assert.Equal($"Graphics fix loaded; Intel driver workaround in: 3 program(s) handed over terminated; crash guards applied; widescreen 1920x1200 in place; HUD pinned to 1920x1200 (9 element(s) moved{(version == 8 ? string.Empty : ", 2 stretched")}); the fix reports: hooks installed=28/28 waited=0.345, accepted by the game.", check.Detail);
    }
}
