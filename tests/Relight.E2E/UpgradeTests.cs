using System.Text.Json;
using Relight.Core.Changes;
using Relight.TestKit;

namespace Relight.E2E;

/// <summary>
/// The update to 1.0.0 over what the last two release candidates left in a game folder (as processes): 1.0.0-rc.8 with
/// the interface scaler's ui, uifonts and uirows in relight\relight.cfg and a loader 7 log, and 1.0.0-rc.9 with the
/// HUD pinned and a loader 8 log, and 1.1.0-rc.1 with the scaler back on (ui=2, uifonts=1, uirows=1) and a loader 11
/// log. Such a folder is in order ("Installed", never "Damaged"); a plain install takes the ui keys of the removed
/// interface scaling out, brings this Relight's loader and keeps every choice.
/// </summary>
public sealed class UpgradeTests : IDisposable
{
    private readonly SimulatedPc pc = new("relight-upgrade");

    public void Dispose() => pc.Dispose();

    private void Arrange(params FakeGraphicsCard[] cards)
    {
        pc.Arrange();
        pc.Screen("1920x1080@60", "2560x1440@60", "3840x2160@60");
        if (cards.Length > 0)
        {
            pc.GraphicsCards(cards);
        }
    }

    private static ScreenSize Size(string size) => ScreenSize.Parse(size)!;

    [Theory]
    [InlineData("1920x1080", 2)]
    [InlineData("3840x2160", 4)]
    public async Task A_folder_left_by_rc8_with_the_scaler_is_in_order_for_status_verify_and_doctor(string size, int scale)
    {
        Arrange();
        var cfg = await EarlierRelease.LeftByRc8(pc, size);
        Assert.Equal($"enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth={Size(size).Width}\r\nheight={Size(size).Height}\r\nui={scale}\r\nuifonts=1\r\nuirows=1\r\n", cfg);
        pc.Played(LoaderLog.Played(LoaderLog.Rc8, Size(size), scaler: true));
        var left = pc.Tree();

        var status = await pc.Run("status", "--json");
        Assert.Equal(0, status.Exit);
        var relight = status.Result.GetProperty("relight");
        Assert.Equal("Installed", relight.GetProperty("status").GetString());
        Assert.Empty(relight.GetProperty("problems").EnumerateArray());
        Assert.Equal(["relight\\relight.cfg has interface settings of an earlier version (ui, uifonts, uirows), and the loader in place is an earlier version's, which may act on them; 'relight install' puts in this version's loader and removes them."], relight.GetProperty("notes").EnumerateArray().Select(n => n.GetString()));
        Assert.Equal(size, relight.GetProperty("wide").GetString());
        Assert.False(relight.TryGetProperty("interfaceScale", out _)); // removed with interface scaling (--json schema 2)
        Assert.False(relight.GetProperty("hud").GetBoolean());             // rc.8 knew no HUD pinning
        Assert.Equal(LoaderLog.Rc8, relight.GetProperty("lastRun").GetProperty("version").GetInt32());
        Assert.Equal(JsonValueKind.Null, relight.GetProperty("lastRun").GetProperty("interface").ValueKind); // rc.8's scaler went in: no guard mark, no trouble
        Assert.Equal(JsonValueKind.Null, relight.GetProperty("lastRun").GetProperty("hud").ValueKind);
        Assert.DoesNotContain("[FAIL]", (await pc.Run("status")).Out, StringComparison.Ordinal);

        var verify = await pc.Run("verify", "--json");
        Assert.Equal(0, verify.Exit);
        Assert.True(verify.Result.GetProperty("healthy").GetBoolean());
        Assert.Equal(("Pass", "Installed."), verify.Row("install"));
        Assert.Equal(("Pass", "All 5 files have the fingerprints recorded at install."), verify.Row("files"));
        Assert.Equal(("Warn", "Installed by a different Relight version: binkw32.dll."), verify.Row("payload"));
        Assert.Equal("Pass", verify.Row("last-run").Status);
        Assert.Contains($"widescreen {size} in place; the interface scaling or observing of an earlier version was on", verify.Row("last-run").Detail, StringComparison.Ordinal);

        var doctor = await pc.Run("doctor", "--json");
        Assert.Equal(0, doctor.Exit);
        Assert.Equal(("Pass", "Installed."), doctor.Row("relight"));
        Assert.Equal("Pass", doctor.Row("last-run").Status);
        Assert.Equal(left, pc.Tree());
    }

    [Fact]
    public async Task A_plain_install_over_rc8_takes_the_ui_keys_out_and_keeps_the_rest()
    {
        Arrange();
        var cfg = await EarlierRelease.LeftByRc8(pc, "1920x1080", "--crash-fixes", "off");
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=0\r\nwidth=1920\r\nheight=1080\r\nui=2\r\nuifonts=1\r\nuirows=1\r\n", cfg);
        var log = LoaderLog.Played(LoaderLog.Rc8, Size("1920x1080"), scaler: true);
        pc.Played(log);
        var ini = await File.ReadAllTextAsync(pc.InGame("swkotor.ini"), TestContext.Current.CancellationToken);
        var left = pc.Tree();

        var plan = await pc.Run("install", "--dry-run", "--json");
        Assert.Equal(0, plan.Exit);
        Assert.Contains("relight\\relight.cfg has interface settings of an earlier version (ui, uifonts, uirows): interface scaling is removed from Relight, and this install takes them out.", plan.Texts("notes"));
        Assert.Equal(
            ["+ Add relight\\relight.cfg  (graphics fix on, crash fixes off, widescreen 1920x1080, HUD pinned to the screen edges)", "+ Replace binkw32.dll with Relight's loader (last, in one step)"],
            plan.Plan().Where(s => s.StartsWith('+')));
        Assert.Equal(left, pc.Tree());

        var install = await pc.Run("install", "--yes", "--json");
        Assert.Equal(0, install.Exit);
        Assert.Equal("done", install.Result.GetProperty("outcome").GetString());
        Assert.Equal(["Wrote relight\\relight.cfg", "Replaced binkw32.dll with Relight's loader"], install.Texts("done"));

        // The ui keys are gone, the HUD is pinned (a file from before rc.9 says nothing about it), the rest is as it was.
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=0\r\nwidth=1920\r\nheight=1080\r\nhud=1\r\n", pc.Cfg());
        Assert.Equal(ini, await File.ReadAllTextAsync(pc.InGame("swkotor.ini"), TestContext.Current.CancellationToken));
        Assert.Equal(log, await File.ReadAllTextAsync(pc.InGame("relight/relight.log"), TestContext.Current.CancellationToken)); // a good last start: the log stays
        Assert.Equal(FakeDll.RelightLoader(), await File.ReadAllBytesAsync(pc.InGame("binkw32.dll"), TestContext.Current.CancellationToken));
        Assert.Equal(FakeDll.Original(), await File.ReadAllBytesAsync(pc.InGame("relight_bink.dll"), TestContext.Current.CancellationToken));
        string[] changed = [Path.Combine("Steam", "steamapps", "common", "swkotor", "binkw32.dll"), Path.Combine("Steam", "steamapps", "common", "swkotor", "relight", "relight.cfg")];
        var now = pc.Tree();
        Assert.Equal(changed, left.Where(f => now[f.Key] != f.Value).Select(f => f.Key));
        Assert.Equal(left.Keys, now.Keys);

        var relight = (await pc.Run("status", "--json")).Result.GetProperty("relight");
        Assert.Equal("Installed", relight.GetProperty("status").GetString());
        Assert.Empty(relight.GetProperty("notes").EnumerateArray());
        Assert.True(relight.GetProperty("hud").GetBoolean());
        var verify = await pc.Run("verify", "--json");
        Assert.Equal(0, verify.Exit);
        Assert.Equal(("Pass", "The installed files are the ones this Relight carries."), verify.Row("payload"));
        Assert.Equal("nothing-to-do", (await pc.Run("install", "--yes", "--json")).Result.GetProperty("outcome").GetString());
    }

    [Fact]
    public async Task An_update_swaps_the_loader_in_last_so_the_game_can_start_at_every_moment()
    {
        Arrange();
        await EarlierRelease.LeftByRc8(pc, "1920x1080");
        pc.Played(LoaderLog.SwitchedOff(LoaderLog.Rc8)); // a crash-guard reset is part of this update too
        var trace = Path.Combine(pc.Temp, "trace.txt");

        var install = await pc.Run(["install", "--yes", "--json", "--resolution", "2560x1440"], new() { ["RELIGHT_E2E_TRACE"] = trace });

        Assert.Equal(0, install.Exit);
        Assert.Equal("+ Replace binkw32.dll with Relight's loader (last, in one step)", install.Plan()[^1]);
        Assert.Equal("Replaced binkw32.dll with Relight's loader", install.Texts("done")[^1]);
        // The host numbers every change to the disk and the registry: the last one in the game folder is the swap of the loader.
        var inGame = (await File.ReadAllLinesAsync(trace, TestContext.Current.CancellationToken)).Where(l => l.Contains(pc.Game, StringComparison.Ordinal)).ToList();
        Assert.Contains("binkw32.dll" + Relight.Core.Changes.AtomicFile.StagingSuffix + " -> ", inGame[^1], StringComparison.Ordinal);
        Assert.EndsWith("binkw32.dll", inGame[^1], StringComparison.Ordinal);
        Assert.Single(inGame, l => l.EndsWith("binkw32.dll", StringComparison.Ordinal) && l.Contains(" move ", StringComparison.Ordinal));
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=2560\r\nheight=1440\r\nhud=1\r\n", pc.Cfg());
    }

    [Fact]
    public async Task An_rc8_install_with_the_graphics_fix_off_on_intel_arc_keeps_it_off_and_says_what_switches_it_on()
    {
        // rc.8 left the graphics fix off on Intel Arc unless asked; since rc.9 'auto' is on there too. An update keeps k1dc=0.
        Arrange(FakeGraphicsCard.IntelArc);
        await EarlierRelease.LeftByRc8(pc, "1920x1080", "--graphics-fix", "off");

        var install = await pc.Run("install", "--yes", "--json");

        Assert.Equal(0, install.Exit);
        Assert.Contains("Intel Arc graphics found (Intel(R) Arc(TM) 140V GPU (16GB)): the graphics fix stays off, as set up. '--graphics-fix auto' now switches it on, with Relight's workaround for Intel's OpenGL driver (it worked on a real Arc PC).", install.Texts("notes"));
        Assert.Equal("enabled=1\r\nk1dc=0\r\nmemfix=1\r\nwidth=1920\r\nheight=1080\r\nhud=1\r\n", pc.Cfg());
        Assert.Equal(0, (await pc.Run("install", "--yes", "--graphics-fix", "auto")).Exit);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=1920\r\nheight=1080\r\nhud=1\r\n", pc.Cfg());
    }

    [Theory]
    [InlineData("1.1.0", EarlierRelease.Loader12)]
    [InlineData("1.2.0", EarlierRelease.Loader13)]
    public async Task A_folder_left_by_a_release_is_in_order_the_update_brings_only_the_loader_and_uninstall_leaves_the_pc_as_it_was(string release, int loader)
    {
        // 1.1.0 (2026-12-17) and 1.2.0 (2026-12-18) are what players have: the update from each must bring only the loader.
        Arrange();
        var pristine = pc.Tree();
        var cfg = release == "1.1.0" ? await EarlierRelease.LeftByV110(pc, "2560x1440") : await EarlierRelease.LeftByV120(pc, "2560x1440");
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=2560\r\nheight=1440\r\nhud=1\r\n", cfg);
        var log = LoaderLog.Played(loader, Size("2560x1440"));
        pc.Played(log);
        var left = pc.Tree();

        var status = await pc.Run("status", "--json");
        Assert.Equal(0, status.Exit);
        var relight = status.Result.GetProperty("relight");
        Assert.Equal("Installed", relight.GetProperty("status").GetString());
        Assert.Empty(relight.GetProperty("problems").EnumerateArray());
        Assert.Equal(loader, relight.GetProperty("lastRun").GetProperty("version").GetInt32());
        var verify = await pc.Run("verify", "--json");
        Assert.Equal(0, verify.Exit);
        Assert.Equal(("Warn", "Installed by a different Relight version: binkw32.dll."), verify.Row("payload"));
        Assert.Equal(left, pc.Tree());

        var install = await pc.Run("install", "--yes", "--json");
        Assert.Equal(0, install.Exit);
        Assert.Equal(["Replaced binkw32.dll with Relight's loader"], install.Texts("done"));
        Assert.Equal(cfg, pc.Cfg());
        Assert.Equal(log, await File.ReadAllTextAsync(pc.InGame("relight/relight.log"), TestContext.Current.CancellationToken));
        Assert.Equal(FakeDll.RelightLoader(), await File.ReadAllBytesAsync(pc.InGame("binkw32.dll"), TestContext.Current.CancellationToken));
        var now = pc.Tree();
        Assert.Equal([Path.Combine("Steam", "steamapps", "common", "swkotor", "binkw32.dll")], left.Where(f => now[f.Key] != f.Value).Select(f => f.Key));
        Assert.Equal("Pass", (await pc.Run("verify", "--json")).Row("payload").Status);

        var uninstall = await pc.Run("uninstall", "--yes", "--json");
        Assert.Equal(0, uninstall.Exit);
        Assert.Empty(uninstall.Texts("problems"));
        Assert.Equal(pristine, pc.Tree());
    }

    [Fact]
    public async Task A_folder_left_by_rc9_with_the_hud_pinned_is_in_order_and_verify_reports_the_hud()
    {
        Arrange();
        var cfg = await EarlierRelease.LeftByRc9(pc, "2560x1440");
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=2560\r\nheight=1440\r\nhud=1\r\n", cfg);
        var log = LoaderLog.Played(LoaderLog.Rc9, Size("2560x1440"));
        foreach (var line in new[] { LoaderLog.Header(LoaderLog.Rc9).TrimEnd(), "hud hooks in", "hud applied", "applying hud", "hud pinned mipc28x6 800x600 to 2560x1440: moved=67 kept=13", "hud control 548,6 -> 2308,6", "healthy", "exit t=95000" })
        {
            Assert.Contains(line + "\r\n", log, StringComparison.Ordinal); // the lines rc.9's loader writes for a pinned HUD
        }

        pc.Played(log);
        var left = pc.Tree();

        var status = await pc.Run("status", "--json");
        Assert.Equal(0, status.Exit);
        var relight = status.Result.GetProperty("relight");
        Assert.Equal("Installed", relight.GetProperty("status").GetString());
        Assert.Empty(relight.GetProperty("problems").EnumerateArray());
        Assert.Empty(relight.GetProperty("notes").EnumerateArray());
        Assert.True(relight.GetProperty("hud").GetBoolean());
        Assert.Equal("2560x1440", relight.GetProperty("wide").GetString());
        var run = relight.GetProperty("lastRun");
        Assert.Equal(LoaderLog.Rc9, run.GetProperty("version").GetInt32());
        Assert.Equal("2560x1440", run.GetProperty("wide").GetString());
        Assert.Equal(0, run.GetProperty("strikes").GetInt32());
        var hud = run.GetProperty("hud");
        Assert.True(hud.GetProperty("pinned").GetBoolean());
        Assert.Equal(("mipc28x6", "800x600", "2560x1440"), (hud.GetProperty("layout").GetString(), hud.GetProperty("base").GetString(), hud.GetProperty("screen").GetString()));
        Assert.Equal((67, 13), (hud.GetProperty("moved").GetInt32(), hud.GetProperty("kept").GetInt32()));
        Assert.Equal(JsonValueKind.Null, hud.GetProperty("problem").ValueKind);

        var verify = await pc.Run("verify", "--json");
        Assert.Equal(0, verify.Exit);
        Assert.Equal(("Pass", "Installed."), verify.Row("install"));
        Assert.Equal(("Warn", "Installed by a different Relight version: binkw32.dll."), verify.Row("payload"));
        Assert.Equal(("Pass", "Graphics fix loaded; Intel driver workaround in: 67 program(s) handed over terminated; crash guards applied; widescreen 2560x1440 in place; HUD pinned to 2560x1440 (67 element(s) moved); the fix reports: hooks installed=28/28 waited=0.345, accepted by the game."), verify.Row("last-run"));
        Assert.Contains("1 thing(s) worth a look; nothing is broken.", (await pc.Run("verify")).Out, StringComparison.Ordinal); // the older loader
        Assert.Equal(0, (await pc.Run("doctor")).Exit);
        Assert.Equal(left, pc.Tree());

        // The update: only the loader is this Relight's now; relight.cfg, the settings and the log of the good start stay.
        var install = await pc.Run("install", "--yes", "--json");
        Assert.Equal(0, install.Exit);
        Assert.Equal(["Replaced binkw32.dll with Relight's loader"], install.Texts("done"));
        Assert.DoesNotContain(install.Plan(), s => s.Contains("crash guard", StringComparison.Ordinal));
        Assert.Equal(cfg, pc.Cfg());
        Assert.Equal(log, await File.ReadAllTextAsync(pc.InGame("relight/relight.log"), TestContext.Current.CancellationToken));
        Assert.Equal(FakeDll.RelightLoader(), await File.ReadAllBytesAsync(pc.InGame("binkw32.dll"), TestContext.Current.CancellationToken));
        var now = pc.Tree();
        Assert.Equal([Path.Combine("Steam", "steamapps", "common", "swkotor", "binkw32.dll")], left.Where(f => now[f.Key] != f.Value).Select(f => f.Key));

        verify = await pc.Run("verify", "--json");
        Assert.Equal(0, verify.Exit);
        Assert.Equal("Pass", verify.Row("payload").Status);
        Assert.Contains("HUD pinned to 2560x1440 (67 element(s) moved)", verify.Row("last-run").Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_rc8_folder_whose_crash_guard_switched_the_scaler_off_gets_the_guard_reset_and_the_ui_keys_out()
    {
        Arrange();
        await EarlierRelease.LeftByRc8(pc, "1920x1080");
        var log = ScalerSwitchedOff();
        pc.Played(log);

        var status = (await pc.Run("status", "--json")).Result.GetProperty("relight");
        Assert.Equal("Installed", status.GetProperty("status").GetString());
        Assert.True(status.GetProperty("lastRun").GetProperty("interface").GetProperty("switchedOff").GetBoolean());
        Assert.Equal(["switchedOff", "problem"], status.GetProperty("lastRun").GetProperty("interface").EnumerateObject().Select(p => p.Name)); // --json schema 2
        var verify = await pc.Run("verify", "--json");
        Assert.Equal(0, verify.Exit);
        Assert.Equal("Warn", verify.Row("last-run").Status);
        Assert.Contains("the interface scaler was switched off by the crash guard because the game did not survive a start with it", verify.Row("last-run").Detail, StringComparison.Ordinal);

        var install = await pc.Run("install", "--yes", "--json");
        Assert.Equal(0, install.Exit);
        Assert.Equal("+ Reset the crash guard (the game did not survive a recent start with Relight in it)", install.Plan()[0]);
        Assert.Equal("Reset the crash guard (the log of the start that went wrong is kept as relight\\relight.previous.log)", install.Texts("done")[0]);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=1920\r\nheight=1080\r\nhud=1\r\n", pc.Cfg());
        Assert.False(File.Exists(pc.InGame("relight/relight.log")));
        Assert.Equal(log, await File.ReadAllTextAsync(pc.InGame("relight/relight.previous.log"), TestContext.Current.CancellationToken));
        Assert.Equal(("Skip", "The game has not been started since install."), (await pc.Run("verify", "--json")).Row("last-run"));
    }

    [Fact]
    public async Task Verify_does_not_promise_that_install_switches_the_retired_scaler_back_on()
    {
        Arrange();
        await EarlierRelease.LeftByRc8(pc, "1920x1080");
        pc.Played(ScalerSwitchedOff());

        var lastRun = (await pc.Run("verify", "--json")).Row("last-run");

        // Interface scaling is removed: 'relight install' takes ui, uifonts and uirows out (the test above), it does not
        // switch the scaler back on, and '--ui-scale off' is no longer needed (or known) to remove it.
        Assert.DoesNotContain("'relight install' switches it back on", lastRun.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_folder_left_by_rc1_with_the_scaler_on_is_in_order_and_a_plain_install_takes_the_scaler_out()
    {
        // Design review finding 15: 1.1.0-rc.1 with '--ui-scale on' at 2560x1440, and a session of its loader 11 with the
        // scaler in that ended without "exit" (a crash, or Task Manager): the guard keeps the interface step off.
        Arrange();
        var cfg = await EarlierRelease.LeftByRc1(pc);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=2560\r\nheight=1440\r\nhud=1\r\nui=2\r\nuifonts=1\r\nuirows=1\r\n", cfg);
        const string log = "relight-loader 11 strikes=0 ui=on\r\napplying t=31\r\nk1dc loaded\r\nk1dc nul guard in\r\ngate reached\r\nmemfix applied 4/4 waited=3 ms\r\nsavefix off\r\nwide applied 2560x1440\r\n"
            + "hud hooks in\r\napplying ui\r\nhud applied\r\nui applied s=2\r\nuirows applied 16/16\r\nuiwrap applied\r\nuifonts applied\r\ngate released held=6 ms\r\ndone\r\nhealthy\r\n"
            + "panel 0x0A002000 inventory 0,0,640,480 controls=37 scaled\r\n";
        pc.Played(log);
        var left = pc.Tree();

        var status = await pc.Run("status", "--json");
        Assert.Equal(0, status.Exit);
        var relight = status.Result.GetProperty("relight");
        Assert.Equal("Installed", relight.GetProperty("status").GetString());
        Assert.Empty(relight.GetProperty("problems").EnumerateArray());
        Assert.Equal(["relight\\relight.cfg has interface settings of an earlier version (ui, uifonts, uirows), and the loader in place is an earlier version's, which may act on them; 'relight install' puts in this version's loader and removes them."],
            relight.GetProperty("notes").EnumerateArray().Select(n => n.GetString()));
        Assert.True(relight.GetProperty("hud").GetBoolean());
        Assert.Equal(EarlierRelease.Loader11, relight.GetProperty("lastRun").GetProperty("version").GetInt32());
        var text = System.Text.RegularExpressions.Regex.Replace((await pc.Run("status")).Out, @"\s+", " ");   // the table wraps
        Assert.Contains("pinned to the screen edges in relight.cfg, but switched off by the crash guard until 'relight install' is run", text, StringComparison.Ordinal);

        var verify = await pc.Run("verify", "--json");
        Assert.Equal(0, verify.Exit);
        Assert.Equal(("Pass", "Installed."), verify.Row("install"));
        Assert.Equal("Warn", verify.Row("last-run").Status);
        Assert.StartsWith("In the last session the game did not close normally", verify.Row("last-run").Detail, StringComparison.Ordinal);
        var advice = verify.Check("last-run")!.Value.GetProperty("advice").GetString()!;
        Assert.DoesNotContain("--ui-scale", advice, StringComparison.Ordinal);
        Assert.Contains("'relight install'", advice, StringComparison.Ordinal);
        Assert.Equal(left, pc.Tree());

        // The update: the scaler's keys go, the guard is reset as for any start it holds something against, loader 12 goes in.
        var install = await pc.Run("install", "--yes", "--json");
        Assert.Equal(0, install.Exit);
        Assert.Equal("done", install.Result.GetProperty("outcome").GetString());
        Assert.Contains("relight\\relight.cfg has interface settings of an earlier version (ui, uifonts, uirows): interface scaling is removed from Relight, and this install takes them out.", install.Texts("notes"));
        Assert.Equal("+ Reset the crash guard (the game did not survive a recent start with Relight in it)", install.Plan()[0]);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=2560\r\nheight=1440\r\nhud=1\r\n", pc.Cfg());
        Assert.False(File.Exists(pc.InGame("relight/relight.log")));
        Assert.Equal(log, await File.ReadAllTextAsync(pc.InGame("relight/relight.previous.log"), TestContext.Current.CancellationToken));
        Assert.Equal(FakeDll.RelightLoader(), await File.ReadAllBytesAsync(pc.InGame("binkw32.dll"), TestContext.Current.CancellationToken));
        Assert.Equal(FakeDll.Original(), await File.ReadAllBytesAsync(pc.InGame("relight_bink.dll"), TestContext.Current.CancellationToken));

        relight = (await pc.Run("status", "--json")).Result.GetProperty("relight");
        Assert.Equal("Installed", relight.GetProperty("status").GetString());
        Assert.Empty(relight.GetProperty("notes").EnumerateArray());
        verify = await pc.Run("verify", "--json");
        Assert.Equal(0, verify.Exit);
        Assert.Equal(("Pass", "The installed files are the ones this Relight carries."), verify.Row("payload"));
        Assert.Equal(("Skip", "The game has not been started since install."), verify.Row("last-run"));
        Assert.Equal("nothing-to-do", (await pc.Run("install", "--yes", "--json")).Result.GetProperty("outcome").GetString());
    }

    /// <summary>The start of rc.8's loader after one that died with the interface scaler in: its first line says ui=off, and the scaler is skipped.</summary>
    private static string ScalerSwitchedOff() =>
        LoaderLog.Start(LoaderLog.Rc8, Size("1920x1080"), interfaceStepOff: true).Scaler(2).Healthy().NulGuardCounts(1, 67, 67).Exit(95000);
}
