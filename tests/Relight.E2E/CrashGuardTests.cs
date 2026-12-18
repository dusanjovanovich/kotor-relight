using System.Text.Json;
using Relight.TestKit;

namespace Relight.E2E;

/// <summary>
/// The crash guard's way back, as processes: the loader's log shows a start that died, or its count of them
/// (strikes); verify and doctor say what happened and what the next start will do; `relight install` resets the
/// guard by moving the log aside (kept for a report, two generations); uninstall removes the kept logs too.
/// The loader itself does not run here: its log is written as it writes it.
/// </summary>
public sealed class CrashGuardTests : IDisposable
{
    private const string Reset = "+ Reset the crash guard (the game did not survive a recent start with Relight in it)";
    private const string Cfg = "enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=1920\r\nheight=1200\r\nhud=1\r\n";

    private readonly SimulatedPc pc = new("relight-guard");

    public void Dispose() => pc.Dispose();

    private async Task<SortedDictionary<string, string>> ArrangeInstalled()
    {
        pc.Arrange();
        var before = pc.Tree();
        Assert.Equal(0, (await pc.Run("install", "--yes", "--resolution", "1920x1200")).Exit);
        return before;
    }

    private async Task<JsonElement> LastRun() => (await pc.Run("status", "--json")).Result.GetProperty("relight").GetProperty("lastRun");

    private Task<string> Read(string relative) => File.ReadAllTextAsync(pc.InGame(relative), TestContext.Current.CancellationToken);

    [Fact]
    public async Task One_start_that_died_is_a_warning_and_the_start_after_it_runs_without_relight()
    {
        await ArrangeInstalled();

        // The start that died: "applying", and neither "healthy" nor "exit".
        pc.Played(LoaderLog.Died(LoaderLog.Current, new(1920, 1200)));
        Assert.Equal(0, (await LastRun()).GetProperty("strikes").GetInt32());
        var verify = await pc.Run("verify", "--json");
        Assert.Equal(0, verify.Exit);
        Assert.Equal(("Warn", "The last start did not finish: the game ended within half a minute of starting, without a normal exit."), verify.Row("last-run"));
        Assert.StartsWith("If you closed the game from Task Manager or Steam's Stop button, this is harmless.", verify.Check("last-run")!.Value.GetProperty("advice").GetString(), StringComparison.Ordinal);
        Assert.Contains(Reset, (await pc.Run("install", "--dry-run", "--json")).Plan());

        // The start after it: the loader counts one strike and applies nothing.
        pc.Played(LoaderLog.SkippedOnce(LoaderLog.Current));
        Assert.Equal(1, (await LastRun()).GetProperty("strikes").GetInt32());
        verify = await pc.Run("verify", "--json");
        Assert.Equal(0, verify.Exit);
        // Since 1.2.0 verify also says that the fix's log is still the start before's, and to run report now (M13, finding 7).
        Assert.Equal(("Warn", "The loader stopped: the last start did not finish; nothing is applied this time. The graphics fix's log in the game folder (logs\\K1DriverCompat.log) is still that of an earlier start, most likely the one that did not finish: the skipped start did not load the fix."), verify.Row("last-run"));
        Assert.Equal("Run 'relight report' now, before the next start of the game: it keeps these logs, which the next start writes over. The game ended abnormally right after its previous start, so that one start ran without Relight's changes. The next start tries again. If the game was simply closed from Task Manager, this is harmless.", verify.Check("last-run")!.Value.GetProperty("advice").GetString());
        Assert.Equal("Warn", (await pc.Run("doctor", "--json")).Row("last-run").Status);
        Assert.Equal("Installed", await pc.Status()); // the install itself is in order

        // The second in a row: said as a failure before the loader has even switched itself off.
        pc.Played(LoaderLog.Died(LoaderLog.Current, new(1920, 1200), strikes: 1));
        verify = await pc.Run("verify", "--json");
        Assert.Equal(1, verify.Exit);
        Assert.Equal("Fail", verify.Row("last-run").Status);
        Assert.StartsWith("That is the second time in a row. On the next start Relight's crash guard keeps every change out until you run 'relight install'.", verify.Check("last-run")!.Value.GetProperty("advice").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task After_two_in_a_row_verify_and_doctor_fail_until_install_resets_the_guard_and_keeps_the_logs()
    {
        var before = await ArrangeInstalled();
        var first = LoaderLog.SwitchedOff(LoaderLog.Current);
        pc.Played(first);
        var off = pc.Tree();

        Assert.Equal(2, (await LastRun()).GetProperty("strikes").GetInt32());
        var verify = await pc.Run("verify", "--json");
        Assert.Equal(1, verify.Exit);
        Assert.False(verify.Result.GetProperty("healthy").GetBoolean());
        Assert.Equal(("Fail", "The loader stopped: two starts in a row did not finish; switched off until 'relight install' is run. The graphics fix's log in the game folder (logs\\K1DriverCompat.log) is still that of an earlier start, most likely the one that did not finish: the skipped start did not load the fix."), verify.Row("last-run"));
        Assert.Equal("Run 'relight report' now, before the next start of the game: it keeps these logs, which the next start writes over. The game died early twice in a row with Relight's changes in, so they are off. Run 'relight install' to try again, or 'relight install --resolution off' / 'relight uninstall' if it keeps happening.", verify.Check("last-run")!.Value.GetProperty("advice").GetString());
        Assert.Equal("Pass", verify.Row("install").Status); // the files are fine: it is the guard that is off
        var doctor = await pc.Run("doctor", "--json");
        Assert.Equal(1, doctor.Exit);
        Assert.Equal("Fail", doctor.Row("last-run").Status);
        Assert.Contains("[FAIL] The loader stopped: two starts in a row did not finish", (await pc.Run("status")).Out, StringComparison.Ordinal);
        Assert.Equal(off, pc.Tree());

        // install: one step that is not "already so", the reset. Nothing else changes; the log is kept.
        var plan = await pc.Run("install", "--dry-run", "--json");
        Assert.Equal([Reset], plan.Plan().Where(s => s.StartsWith('+')));
        Assert.Equal(off, pc.Tree());
        var install = await pc.Run("install", "--yes", "--json");
        Assert.Equal(0, install.Exit);
        Assert.Equal("done", install.Result.GetProperty("outcome").GetString());
        Assert.Equal(["Reset the crash guard (the log of the start that went wrong is kept as relight\\relight.previous.log)"], install.Texts("done"));
        Assert.False(File.Exists(pc.InGame("relight/relight.log")));
        Assert.Equal(first, await Read("relight/relight.previous.log"));
        Assert.Equal(Cfg, pc.Cfg());

        verify = await pc.Run("verify", "--json");
        Assert.Equal(0, verify.Exit);
        Assert.Equal(("Skip", "The game has not been started since install."), verify.Row("last-run"));
        Assert.Equal("nothing-to-do", (await pc.Run("install", "--yes", "--json")).Result.GetProperty("outcome").GetString());

        // It happens again: the second reset keeps both logs, the older one a generation back.
        var second = LoaderLog.SwitchedOff(LoaderLog.Current) + "second time\r\n";
        pc.Played(second);
        install = await pc.Run("install", "--yes", "--json");
        Assert.Equal(0, install.Exit);
        Assert.Equal(["Reset the crash guard (the log of the start that went wrong is kept as relight\\relight.previous.log, the one kept before it as relight\\relight.previous2.log)"], install.Texts("done"));
        Assert.Equal(second, await Read("relight/relight.previous.log"));
        Assert.Equal(first, await Read("relight/relight.previous2.log"));

        // A good start afterwards, and the way back removes the kept logs with everything else.
        pc.Played(LoaderLog.Played(LoaderLog.Current, new(1920, 1200)));
        Assert.Equal(0, (await pc.Run("verify")).Exit);
        Assert.Equal("nothing-to-do", (await pc.Run("install", "--yes", "--json")).Result.GetProperty("outcome").GetString()); // a good start is not reset
        Assert.Equal(0, (await pc.Run("uninstall", "--yes")).Exit);
        Assert.Equal(before, pc.Tree());
    }

    [Fact]
    public async Task A_start_that_died_right_after_the_hud_was_pinned_switches_only_the_pinning_off_until_install()
    {
        await ArrangeInstalled();
        var died = LoaderLog.DiedWithTheHudPinned(LoaderLog.Current, new(1920, 1200));
        pc.Played(died);

        var verify = await pc.Run("verify", "--json");
        Assert.Equal(0, verify.Exit);
        Assert.Equal(("Warn", "The last start did not finish after the HUD was pinned. Relight's crash guard has switched the HUD pinning off; everything else stays on."), verify.Row("last-run"));
        Assert.Equal("It stays off until you run 'relight install', which tries it again. To keep the game's own HUD layout: 'relight install --hud original'. 'relight report' collects the log.", verify.Check("last-run")!.Value.GetProperty("advice").GetString());

        // The start after it: everything but the pinning is in, and the log's first line says the interface step is off.
        string skipped = LoaderLog.Start(LoaderLog.Current, new(1920, 1200), interfaceStepOff: true).Healthy().NulGuardCounts(1, 67, 67).Exit(95000);
        pc.Played(skipped);
        var run = await LastRun();
        Assert.Equal(0, run.GetProperty("strikes").GetInt32());
        Assert.True(run.GetProperty("interface").GetProperty("switchedOff").GetBoolean());
        Assert.False(run.GetProperty("hud").GetProperty("pinned").GetBoolean());
        Assert.Equal("a start or session with the HUD or the interface changed did not end normally; off until 'relight install' is run", run.GetProperty("hud").GetProperty("problem").GetString());
        verify = await pc.Run("verify", "--json");
        Assert.Equal(0, verify.Exit);
        Assert.Equal("Warn", verify.Row("last-run").Status);
        Assert.EndsWith("HUD not pinned: a start or session with the HUD or the interface changed did not end normally; off until 'relight install' is run (Relight's crash guard left the HUD pinning off; 'relight install' switches it back on, 'relight install --hud original' keeps the game's own layout).", verify.Row("last-run").Detail, StringComparison.Ordinal);

        // The way the advice names: keep the game's own layout. The same install resets the guard.
        var install = await pc.Run("install", "--yes", "--json", "--hud", "original");
        Assert.Equal(0, install.Exit);
        Assert.Equal(Reset, install.Plan()[0]);
        Assert.Equal(["Reset the crash guard (the log of the start that went wrong is kept as relight\\relight.previous.log)", "Wrote relight\\relight.cfg"], install.Texts("done"));
        Assert.Equal(Cfg.Replace("hud=1", "hud=0", StringComparison.Ordinal), pc.Cfg());
        Assert.Equal(skipped, await Read("relight/relight.previous.log"));
        Assert.False(File.Exists(pc.InGame("relight/relight.log")));
    }

    [Fact]
    public async Task A_game_closed_seconds_after_relight_began_counts_as_a_start_that_died_and_one_closed_later_does_not()
    {
        await ArrangeInstalled();
        var began = LoaderLog.Died(LoaderLog.Current, new(1920, 1200));

        // "exit" 3.4 s after "applying", past the start gate: the game's own runtime closes it that way after a crash.
        pc.Played(began + "\r\nexit t=3431\r\n");
        var verify = await pc.Run("verify", "--json");
        Assert.Equal(0, verify.Exit);
        Assert.Equal(("Warn", "The last start did not finish: the game closed 3.4 s after Relight began changing it, too soon for anyone to have quit it. The game's own runtime closes it that way after a crash, so the crash guard counts it as a crash."), verify.Row("last-run"));
        Assert.Contains(Reset, (await pc.Run("install", "--dry-run", "--json")).Plan());

        // Closed after twenty seconds, before "healthy": somebody quit. No strike, nothing to reset.
        pc.Played(began + "\r\nexit t=20031\r\n");
        verify = await pc.Run("verify", "--json");
        Assert.Equal(0, verify.Exit);
        Assert.Equal("Pass", verify.Row("last-run").Status);
        Assert.Equal("nothing-to-do", (await pc.Run("install", "--yes", "--json")).Result.GetProperty("outcome").GetString());
    }
}
