using System.Text.Json;
using Relight.TestKit;

namespace Relight.E2E;

/// <summary>
/// `relight run` as a process, as far as a simulated PC goes: the host's scripted game stands in for Windows starting
/// the game (it notes each start, writes the loader's log, and lets the game be there for a number of looks; no real
/// time passes). What is covered: the refusals, a start through Steam and a direct one, waiting until the game is
/// closed and showing verify, a start that ended within seconds, a size change first, and the two ways a start can
/// fail to happen. Without the script the host is like any PC that is not Windows: `run` refuses.
/// </summary>
public sealed class RunTests : IDisposable
{
    private readonly SimulatedPc pc = new("relight-run");

    public void Dispose() => pc.Dispose();

    private async Task ArrangeInstalled(string size = "1920x1080")
    {
        pc.Arrange();
        pc.Screen("1920x1080@60", "2560x1440@60");
        Assert.Equal(0, (await pc.Run("install", "--yes", "--resolution", size)).Exit);
    }

    [Fact]
    public async Task Where_the_game_cannot_be_started_run_refuses_with_exit_3_and_says_so_as_json_too()
    {
        await ArrangeInstalled();
        var installed = pc.Tree();

        var text = await pc.Run("run");
        Assert.Equal(3, text.Exit);
        Assert.Equal("The game can only be started on Windows.", text.Error.Trim());
        Assert.Empty(text.Out);

        var json = await pc.Run("run", "--json");
        Assert.Equal(3, json.Exit);
        Assert.Equal("run", json.Root.GetProperty("command").GetString());
        Assert.Equal(["outcome", "summary", "resolution", "verify", "seconds", "exitCode", "crash"], json.Result.EnumerateObject().Select(p => p.Name));
        Assert.Equal("refused", json.Result.GetProperty("outcome").GetString());
        Assert.Equal("The game can only be started on Windows.", json.Result.GetProperty("summary").GetString());
        Assert.All(new[] { "resolution", "verify", "seconds", "exitCode", "crash" }, p => Assert.Equal(JsonValueKind.Null, json.Result.GetProperty(p).ValueKind));
        Assert.Equal(installed, pc.Tree());

        // The real program, pointed at this folder: off Windows the same refusal; on Windows it will not start an exe it does not know.
        var real = await pc.Relight("run", "--no-wait", "--game-dir", pc.Game);
        Assert.Equal(3, real.Exit);
        Assert.StartsWith(OperatingSystem.IsWindows() ? "The game's exe is not Steam's own" : "The game can only be started on Windows.", real.Error.Trim(), StringComparison.Ordinal);
        Assert.Equal(installed, pc.Tree());
    }

    [Fact]
    public async Task Run_starts_a_copy_given_with_game_dir_directly_waits_until_it_is_closed_and_shows_verify()
    {
        await ArrangeInstalled();
        var log = LoaderLog.Played(LoaderLog.Current, new(1920, 1080));
        pc.GameStarts(log, looks: 5, seconds: 95.4);

        var run = await pc.Run("run");

        Assert.Equal(0, run.Exit);
        Assert.Equal(["direct " + pc.Game], pc.Started());
        Assert.Contains("Started", run.Out, StringComparison.Ordinal);
        Assert.Contains("Waiting for the game to appear, then for you to close it. Ctrl+C stops the waiting, not the game.", run.Out, StringComparison.Ordinal);
        Assert.Contains("The game has been closed (it ran 1 min).", run.Out, StringComparison.Ordinal);
        Assert.Contains("VERIFY", run.Out, StringComparison.Ordinal);
        Assert.Contains("The install is whole.", run.Out, StringComparison.Ordinal);
        Assert.False(pc.GameRunning);
        Assert.Equal(log, await File.ReadAllTextAsync(pc.InGame("relight/relight.log"), TestContext.Current.CancellationToken));

        // As JSON: one document on stdout, what people read on stderr.
        var json = await pc.Run("run", "--json");
        Assert.Equal(0, json.Exit);
        Assert.Equal("closed", json.Result.GetProperty("outcome").GetString());
        Assert.Equal("The game has been closed (it ran 1 min).", json.Result.GetProperty("summary").GetString());
        Assert.Equal(95.4, json.Result.GetProperty("seconds").GetDouble());
        Assert.Equal("0", json.Result.GetProperty("exitCode").GetString());
        Assert.Equal(JsonValueKind.Null, json.Result.GetProperty("crash").ValueKind);
        Assert.Equal(JsonValueKind.Null, json.Result.GetProperty("resolution").ValueKind);
        Assert.True(json.Result.GetProperty("verify").GetProperty("healthy").GetBoolean());
        var lastRun = json.Result.GetProperty("verify").GetProperty("checks").EnumerateArray().Single(c => c.GetProperty("id").GetString() == "last-run");
        Assert.Contains("HUD pinned to 1920x1080 (67 element(s) moved, 3 stretched)", lastRun.GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Contains("Waiting for the game", json.Error, StringComparison.Ordinal);
        Assert.Equal(2, pc.Started().Length);
    }

    [Fact]
    public async Task Run_asks_steam_for_the_game_steam_knows_and_no_wait_returns_at_once()
    {
        await ArrangeInstalled();
        pc.GameStarts(LoaderLog.Played(LoaderLog.Current, new(1920, 1080))); // it never appears: --no-wait does not look

        var run = await pc.Run(["run", "--no-wait", "--json"], new() { ["RELIGHT_STEAM_ROOT"] = pc.SteamRoot }, gameDir: false);

        Assert.Equal(0, run.Exit);
        Assert.Equal(["steam 32370 " + pc.Game], pc.Started());
        Assert.Equal("started", run.Result.GetProperty("outcome").GetString());
        Assert.Equal("The game was started; not waiting for it.", run.Result.GetProperty("summary").GetString());
        Assert.Equal(JsonValueKind.Null, run.Result.GetProperty("verify").ValueKind);
        Assert.Contains("Asked Steam to start the game.", run.Error, StringComparison.Ordinal);
        Assert.Contains("Not waiting. Run 'relight verify' after you have closed the game.", run.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_game_that_ended_within_seconds_is_a_failed_start_with_exit_1_whatever_verify_says()
    {
        await ArrangeInstalled();
        pc.GameStarts(LoaderLog.Died(LoaderLog.Current, new(1920, 1080)), looks: 2, seconds: 3.4, exitCode: 0xC0000005);

        var run = await pc.Run("run");

        Assert.Equal(1, run.Exit);
        Assert.Contains("The game ended after 3.4 s (exit code 0xC0000005): a failed start.", run.Out, StringComparison.Ordinal);
        Assert.Contains("Windows has no crash record of it (yet, or none it lets Relight read).", run.Out, StringComparison.Ordinal);
        Assert.Contains("Run 'relight report' now and send the zip", run.Out, StringComparison.Ordinal);
        Assert.Contains("The last start did not finish", run.Out, StringComparison.Ordinal);

        var json = await pc.Run("run", "--json");
        Assert.Equal(1, json.Exit);
        Assert.Equal("ended-early", json.Result.GetProperty("outcome").GetString());
        Assert.Equal(3.4, json.Result.GetProperty("seconds").GetDouble());
        Assert.Equal("0xC0000005", json.Result.GetProperty("exitCode").GetString());
        Assert.Equal(JsonValueKind.Null, json.Result.GetProperty("crash").ValueKind); // this PC has no Windows crash record
        Assert.True(json.Result.GetProperty("verify").GetProperty("healthy").GetBoolean()); // one start that died is a warning there
        Assert.Equal("Warn", json.Result.GetProperty("verify").GetProperty("checks").EnumerateArray().Single(c => c.GetProperty("id").GetString() == "last-run").GetProperty("status").GetString());
    }

    [Fact]
    public async Task Run_refuses_a_game_without_relight_a_running_game_an_install_not_in_order_and_two_copies()
    {
        pc.Arrange();
        pc.Screen("1920x1080@60", "2560x1440@60");
        pc.GameStarts(LoaderLog.Played(LoaderLog.Current), looks: 3);

        async Task Refused(string because, bool gameDir = true)
        {
            var before = pc.Tree();
            var run = await pc.Run(["run", "--json"], new() { ["RELIGHT_STEAM_ROOT"] = pc.SteamRoot }, gameDir);
            Assert.Equal(3, run.Exit);
            Assert.Equal("refused", run.Result.GetProperty("outcome").GetString());
            Assert.Contains(because, run.Result.GetProperty("summary").GetString(), StringComparison.Ordinal);
            Assert.Contains(because, run.Error, StringComparison.Ordinal);
            Assert.Empty(pc.Started());
            Assert.Equal(before, pc.Tree());
        }

        await Refused("Relight is not installed in this game. Run 'relight install' first");

        Assert.Equal(0, (await pc.Run("install", "--yes")).Exit);
        pc.GameRunning = true;
        await Refused("The game is already running.");
        pc.GameRunning = false;

        pc.SteamVerify();
        await Refused("Relight's install is not in order: Installed, but the game's own video library is back (Steam's file check does this), so Relight does not load. Run 'relight verify' to see what to do.");
        Assert.Equal(0, (await pc.Run("install", "--yes")).Exit);

        pc.SecondCopyInAnotherLibrary();
        await Refused("The game is in more than one Steam library. Say which one with --game-dir <folder>.", gameDir: false);

        // Named with --game-dir, the one copy starts.
        Assert.Equal(0, (await pc.Run("run")).Exit);
        Assert.Equal(["direct " + pc.Game], pc.Started());
    }

    [Fact]
    public async Task Run_with_another_size_changes_the_size_first_and_with_the_same_size_only_says_so()
    {
        await ArrangeInstalled("2560x1440");
        pc.GameStarts(LoaderLog.Played(LoaderLog.Current, new(1920, 1080)), looks: 3, seconds: 600);

        // Another size without a yes: nobody to ask here, so nothing changes and nothing starts.
        var installed = pc.Tree();
        var unconfirmed = await pc.Run("run", "--resolution", "1920x1080");
        Assert.Equal(3, unconfirmed.Exit);
        Assert.Contains("The game was not started.", unconfirmed.Out, StringComparison.Ordinal);
        var asJson = await pc.Run("run", "--resolution", "1920x1080", "--json");
        Assert.Equal(3, asJson.Exit);
        Assert.Equal("not-started", asJson.Result.GetProperty("outcome").GetString());
        Assert.Equal("refused", asJson.Result.GetProperty("resolution").GetProperty("outcome").GetString());
        Assert.Equal(2, (await pc.Run("run", "--resolution", "widest", "--yes")).Exit);
        Assert.Equal(3, (await pc.Run("run", "--resolution", "3840x2160", "--yes")).Exit); // this screen does not offer it
        Assert.Empty(pc.Started());
        Assert.Equal(installed, pc.Tree());

        // With the yes: install's plan for that size, the change, then the start.
        var changed = await pc.Run("run", "--resolution", "1920x1080", "--yes", "--json");
        Assert.Equal(0, changed.Exit);
        Assert.Equal("closed", changed.Result.GetProperty("outcome").GetString());
        Assert.Equal("done", changed.Result.GetProperty("resolution").GetProperty("outcome").GetString());
        Assert.Equal(["Wrote relight\\relight.cfg", "Set Width=1920 in swkotor.ini", "Set Height=1080 in swkotor.ini"], changed.Result.GetProperty("resolution").GetProperty("done").EnumerateArray().Select(d => d.GetString()));
        Assert.Equal("The game has been closed (it ran 10 min).", changed.Result.GetProperty("summary").GetString());
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=1920\r\nheight=1080\r\nhud=1\r\n", pc.Cfg());
        Assert.Single(pc.Started());

        // The same size again: one line, no plan, and the game starts.
        var same = await pc.Run("run", "--resolution", "1920x1080");
        Assert.Equal(0, same.Exit);
        Assert.Contains("Widescreen is already set up for 1920x1080: nothing to change.", same.Out, StringComparison.Ordinal);
        Assert.DoesNotContain("PLAN", same.Out, StringComparison.Ordinal);
        Assert.Equal(2, pc.Started().Length);
    }

    [Fact]
    public async Task When_windows_cannot_start_the_game_or_it_never_appears_run_says_so_with_exit_1()
    {
        await ArrangeInstalled();

        pc.GameStarts(cannotStart: "No application is associated with the specified file for this operation.");
        var failed = await pc.Run("run", "--json");
        Assert.Equal(1, failed.Exit);
        Assert.Equal("start-failed", failed.Result.GetProperty("outcome").GetString());
        Assert.Equal("Windows could not start the game: No application is associated with the specified file for this operation. Start it yourself, then run 'relight verify'.", failed.Result.GetProperty("summary").GetString());

        pc.GameStarts(); // started, but no process ever shows: `run` looks for three minutes (here: 180 looks that take no time)
        var notSeen = await pc.Run("run", "--json");
        Assert.Equal(1, notSeen.Exit);
        Assert.Equal("not-seen", notSeen.Result.GetProperty("outcome").GetString());
        Assert.Equal("The game did not appear within three minutes. If Steam showed a question, answer it and start the game there; then run 'relight verify'.", notSeen.Result.GetProperty("summary").GetString());
        Assert.Equal(JsonValueKind.Null, notSeen.Result.GetProperty("verify").ValueKind);
        Assert.Single(pc.Started());
    }
}
