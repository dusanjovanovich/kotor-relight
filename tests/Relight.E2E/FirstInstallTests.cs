using System.Text.Json;
using Relight.TestKit;

namespace Relight.E2E;

/// <summary>
/// The first install of 1.0.0 on PCs with different graphics cards (as processes, through the test host): what the
/// plan says about the graphics fix, what lands in relight\relight.cfg, and what status, verify and doctor say
/// afterwards. Since 1.0.0-rc.9 the graphics fix is on everywhere, Intel Arc included.
/// </summary>
public sealed class FirstInstallTests : IDisposable
{
    private const string Arc = "Intel(R) Arc(TM) 140V GPU (16GB)";
    private const string Radeon = "AMD Radeon RX 7800 XT";
    private const string EverythingOn = "enabled=1\r\nk1dc=1\r\nmemfix=1\r\n";
    private const string ArcNote = "Intel Arc graphics found (" + Arc + "): with the graphics fix on, Relight works around Intel's OpenGL driver bug (it worked on a real Arc PC). If the game still closes a few seconds after start: 'relight install --graphics-fix off'.";

    private readonly SimulatedPc pc = new("relight-first");

    public void Dispose() => pc.Dispose();

    /// <summary>A PC with these graphics cards (none: they cannot be read, as on a PC whose registry keeps them from the tool).</summary>
    private void Arrange(params FakeGraphicsCard[] cards)
    {
        pc.Arrange();
        if (cards.Length > 0)
        {
            pc.GraphicsCards(cards);
        }
    }

    /// <summary>Shows the plan (which changes nothing) and installs; returns the plan's result.</summary>
    private async Task<Ran> PlanThenInstall()
    {
        var before = pc.Tree();
        var plan = await pc.Run("install", "--dry-run", "--json");
        Assert.Equal(0, plan.Exit);
        Assert.Equal("dry-run", plan.Result.GetProperty("outcome").GetString());
        Assert.Contains("+ Add relight\\relight.cfg  (graphics fix on, crash fixes on, widescreen off)", plan.Plan());
        Assert.Equal(before, pc.Tree());
        Assert.False(Directory.Exists(pc.Home)); // a plan alone creates no data folder

        var install = await pc.Run("install", "--yes", "--json");
        Assert.Equal(0, install.Exit);
        Assert.Equal("done", install.Result.GetProperty("outcome").GetString());
        Assert.Equal(plan.Texts("notes"), install.Texts("notes"));
        Assert.Equal(EverythingOn, pc.Cfg());
        return plan;
    }

    private async Task AssertInstalledAndWhole()
    {
        var status = await pc.Run("status", "--json");
        Assert.Equal(0, status.Exit);
        var relight = status.Result.GetProperty("relight");
        Assert.Equal("Installed", relight.GetProperty("status").GetString());
        Assert.True(status.Result.GetProperty("relightInstalled").GetBoolean());
        Assert.True(relight.GetProperty("graphicsFix").GetBoolean());
        Assert.False(relight.GetProperty("hud").GetBoolean()); // no widescreen, so nothing to pin
        Assert.Equal(JsonValueKind.Null, relight.GetProperty("wide").ValueKind);
        Assert.Equal(0, relight.GetProperty("interfaceScale").GetInt32());
        Assert.Equal(0, relight.GetProperty("saveFix").GetInt32());
        Assert.Empty(relight.GetProperty("problems").EnumerateArray());
        Assert.False(relight.GetProperty("lastRun").GetProperty("found").GetBoolean());
        Assert.Equal("RelightProxy", status.Result.GetProperty("bink").GetProperty("kind").GetString());

        var verify = await pc.Run("verify", "--json");
        Assert.Equal(0, verify.Exit);
        Assert.True(verify.Result.GetProperty("healthy").GetBoolean());
        Assert.Equal(["install", "files", "payload", "backups", "exe", "settings", "last-run", "windows-record"], verify.Result.GetProperty("checks").EnumerateArray().Select(c => c.GetProperty("id").GetString()));
        Assert.Equal(("Skip", "The game has not been started since install."), verify.Row("last-run"));
        Assert.Equal("Pass", verify.Row("files").Status);
    }

    [Fact]
    public async Task On_intel_graphics_that_are_not_arc_the_plan_says_nothing_about_the_card_and_everything_is_on()
    {
        Arrange(FakeGraphicsCard.IntelUhd);
        var plan = await PlanThenInstall();

        Assert.DoesNotContain(plan.Texts("notes"), n => n.Contains("Intel", StringComparison.Ordinal) || n.Contains("graphics fix", StringComparison.Ordinal));
        await AssertInstalledAndWhole();
        var doctor = await pc.Run("doctor", "--json");
        Assert.Equal(0, doctor.Exit);
        Assert.Equal(("Pass", "Intel(R) UHD Graphics 770: nothing known against the graphics fix."), doctor.Row("graphics-card"));
    }

    [Fact]
    public async Task On_intel_arc_the_plan_names_the_workaround_and_doctor_follows_the_first_starts()
    {
        Arrange(FakeGraphicsCard.IntelArc);
        Assert.Equal(("Pass", "Intel Arc graphics (" + Arc + "): the graphics fix goes on with Relight's workaround for Intel's OpenGL driver (worked on a real Arc PC)."), (await pc.Run("doctor", "--json")).Row("graphics-card"));

        var plan = await PlanThenInstall();
        Assert.Contains(ArcNote, plan.Texts("notes"));
        await AssertInstalledAndWhole();

        // Not started yet: a pass with a note, no warning (the default on Arc since rc.9).
        var doctor = await pc.Run("doctor", "--json");
        Assert.Equal(0, doctor.Exit);
        var card = doctor.Row("graphics-card");
        Assert.Equal("Pass", card.Status);
        Assert.EndsWith("The last start does not show it at work yet: play past the first half minute, then run 'relight doctor' again.", card.Detail, StringComparison.Ordinal);

        // A start that went well shows the workaround at work.
        pc.Played(LoaderLog.Played(LoaderLog.Current));
        doctor = await pc.Run("doctor", "--json");
        Assert.Equal(0, doctor.Exit);
        Assert.Equal(("Pass", "Intel Arc graphics (" + Arc + ") with the graphics fix on: Relight's workaround for Intel's OpenGL driver was in at the last start (67 program(s) handed over terminated) and the game ran on normally."), doctor.Row("graphics-card"));
        var verify = await pc.Run("verify", "--json");
        Assert.Equal(0, verify.Exit);
        Assert.Null(verify.Check("graphics-card")); // verify shows the card only as a warning
        Assert.Equal("Pass", verify.Row("last-run").Status);
        Assert.Contains("Intel driver workaround in: 67 program(s) handed over terminated", verify.Row("last-run").Detail, StringComparison.Ordinal);

        // A start that died: both name the card, as a warning, with the way to switch the fix off.
        pc.Played(LoaderLog.Died(LoaderLog.Current));
        verify = await pc.Run("verify", "--json");
        Assert.Equal(0, verify.Exit); // warnings only
        Assert.Equal(("Warn", "Intel Arc graphics (" + Arc + ") with the graphics fix on, with Relight's workaround for Intel's OpenGL driver. The last start did not finish."), verify.Row("graphics-card"));
        Assert.Contains("'relight install --graphics-fix off'", verify.Check("graphics-card")!.Value.GetProperty("advice").GetString(), StringComparison.Ordinal);
        Assert.Equal("Warn", (await pc.Run("doctor", "--json")).Row("graphics-card").Status);
    }

    [Fact]
    public async Task On_an_amd_card_the_plan_says_nothing_about_the_card_and_everything_is_on()
    {
        Arrange(FakeGraphicsCard.AmdRadeon);
        var plan = await PlanThenInstall();

        Assert.DoesNotContain(plan.Texts("notes"), n => n.Contains("Radeon", StringComparison.Ordinal) || n.Contains("graphics fix", StringComparison.Ordinal));
        await AssertInstalledAndWhole();
        var doctor = await pc.Run("doctor", "--json");
        Assert.Equal(0, doctor.Exit);
        Assert.Equal(("Pass", Radeon + ": nothing known against the graphics fix."), doctor.Row("graphics-card"));
    }

    [Fact]
    public async Task With_intel_arc_and_an_amd_card_the_plan_names_both_and_the_fix_is_on_for_the_amd_card()
    {
        Arrange(FakeGraphicsCard.IntelArc, FakeGraphicsCard.AmdRadeon);
        var plan = await PlanThenInstall();

        Assert.Contains("Intel Arc graphics (" + Arc + ") and " + Radeon + " found: the graphics fix is on. Should the game run on the Intel Arc, Relight works around Intel's OpenGL driver bug (it worked on a real Arc PC); if it still closes a few seconds after start: 'relight install --graphics-fix off'.", plan.Texts("notes"));
        Assert.DoesNotContain(ArcNote, plan.Texts("notes"));
        await AssertInstalledAndWhole();

        var doctor = await pc.Run("doctor", "--json");
        Assert.Equal(0, doctor.Exit);
        var card = doctor.Row("graphics-card");
        Assert.Equal("Pass", card.Status);
        Assert.StartsWith(Radeon + ", with Intel Arc graphics (" + Arc + ") beside it: the graphics fix is meant for " + Radeon + ".", card.Detail, StringComparison.Ordinal);

        // With a separate card beside the Arc, a start that died is not held against the Arc: verify has no card row.
        pc.Played(LoaderLog.Died(LoaderLog.Current));
        var verify = await pc.Run("verify", "--json");
        Assert.Null(verify.Check("graphics-card"));
        Assert.Equal("Warn", verify.Row("last-run").Status);
    }

    [Fact]
    public async Task On_intel_arc_the_fix_switched_off_by_name_stays_off_until_auto_switches_it_on()
    {
        Arrange(FakeGraphicsCard.IntelArc);

        Assert.Equal(0, (await pc.Run("install", "--yes", "--graphics-fix", "off")).Exit);
        Assert.Equal("enabled=1\r\nk1dc=0\r\nmemfix=1\r\n", pc.Cfg());
        var status = await pc.Run("status", "--json");
        Assert.False(status.Result.GetProperty("relight").GetProperty("graphicsFix").GetBoolean());
        Assert.Equal(("Pass", "Intel Arc graphics (" + Arc + ") with the graphics fix off. '--graphics-fix auto' switches it on with Relight's workaround (worked on a real Arc PC)."), (await pc.Run("doctor", "--json")).Row("graphics-card"));

        // A plain install keeps what is set up, and says what would switch it on.
        var plain = await pc.Run("install", "--yes", "--json");
        Assert.Equal(0, plain.Exit);
        Assert.Equal("nothing-to-do", plain.Result.GetProperty("outcome").GetString());
        Assert.Contains("Intel Arc graphics found (" + Arc + "): the graphics fix stays off, as set up. '--graphics-fix auto' now switches it on, with Relight's workaround for Intel's OpenGL driver (it worked on a real Arc PC).", plain.Texts("notes"));
        Assert.Equal("enabled=1\r\nk1dc=0\r\nmemfix=1\r\n", pc.Cfg());

        var auto = await pc.Run("install", "--yes", "--json", "--graphics-fix", "auto");
        Assert.Equal(0, auto.Exit);
        Assert.Contains(ArcNote, auto.Texts("notes"));
        Assert.Equal(EverythingOn, pc.Cfg());
    }

    [Fact]
    public async Task Where_the_graphics_adapters_cannot_be_read_install_goes_ahead_and_doctor_skips_the_card()
    {
        Arrange();
        var plan = await PlanThenInstall();

        Assert.DoesNotContain(plan.Texts("notes"), n => n.Contains("graphics", StringComparison.OrdinalIgnoreCase));
        await AssertInstalledAndWhole();
        var doctor = await pc.Run("doctor", "--json");
        Assert.Equal(0, doctor.Exit);
        Assert.Equal(("Skip", "The graphics adapters cannot be read here."), doctor.Row("graphics-card"));
    }

    [Fact]
    public async Task A_first_install_puts_exactly_the_documented_files_in_the_game_folder_and_records_them()
    {
        pc.Arrange();
        var before = pc.Tree();

        var install = await pc.Run("install", "--yes", "--json");

        Assert.Equal(0, install.Exit);
        var swkotor = Path.Combine("Steam", "steamapps", "common", "swkotor");
        var added = pc.Tree().Keys.Except(before.Keys).ToList();
        Assert.Equal(
            new[] { "dir:" + Path.Combine(swkotor, "relight"), Path.Combine(swkotor, "relight", "LICENSES.txt"), Path.Combine(swkotor, "relight", "k1-modern-driver-compatibility.asi"), Path.Combine(swkotor, "relight", "relight.cfg"), Path.Combine(swkotor, "relight_bink.dll"), "registry:Software\\Microsoft\\Windows NT\\CurrentVersion\\AppCompatFlags\\Layers|" + pc.InGame("swkotor.exe") }.Order(StringComparer.Ordinal),
            added.Order(StringComparer.Ordinal));
        Assert.Equal(FakeDll.RelightLoader(), await File.ReadAllBytesAsync(pc.InGame("binkw32.dll"), TestContext.Current.CancellationToken));
        Assert.Equal(FakeDll.Original(), await File.ReadAllBytesAsync(pc.InGame("relight_bink.dll"), TestContext.Current.CancellationToken));
        Assert.Equal(before[Path.Combine(swkotor, "swkotor.exe")], pc.Tree()[Path.Combine(swkotor, "swkotor.exe")]); // the exe is never written
        Assert.Equal(before[Path.Combine(swkotor, "swkotor.ini")], pc.Tree()[Path.Combine(swkotor, "swkotor.ini")]); // V-Sync and 60 Hz were set already

        // The data folder: the record, the two file backups, the copy of the saves, the mark, today's log.
        var data = pc.HomeFiles();
        var id = Path.GetFileName(pc.GameData());
        Assert.Contains($"games/{id}/journal.json", data);
        Assert.Contains($"games/{id}/backups/binkw32.dll", data);
        Assert.Contains($"games/{id}/backups/swkotor.ini", data);
        Assert.Contains("relight-data-folder.txt", data);
        Assert.Single(data, f => f.StartsWith($"games/{id}/backups/saves-", StringComparison.Ordinal) && f.EndsWith("/000001 - Game1/SAVEGAME.sav", StringComparison.Ordinal));
        Assert.Contains(data, f => f.StartsWith("logs/relight-", StringComparison.Ordinal));
        Assert.Equal(FakeDll.Original(), await File.ReadAllBytesAsync(Path.Combine(pc.GameData(), "backups", "binkw32.dll"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Without_a_yes_a_first_install_is_refused_with_exit_3_also_as_json_and_nothing_is_changed()
    {
        Arrange(FakeGraphicsCard.AmdRadeon);
        var before = pc.Tree();

        // No terminal here, so nobody can be asked: the plan is shown, and nothing is done.
        var text = await pc.Run("install");
        Assert.Equal(3, text.Exit);
        Assert.Contains("PLAN", text.Out, StringComparison.Ordinal);
        Assert.Contains("Not confirmed. Run this in a terminal and answer the question, or add --yes.", text.Error, StringComparison.Ordinal);
        Assert.Contains("Nothing was changed.", text.Out, StringComparison.Ordinal);

        // With --json it never asks: the plan is in the result, the reason on stderr.
        var json = await pc.Run("install", "--json");
        Assert.Equal(3, json.Exit);
        Assert.Equal(["outcome", "summary", "plan", "notes", "refusals", "done", "problems"], json.Result.EnumerateObject().Select(p => p.Name));
        Assert.Equal(("refused", "Nothing was changed."), (json.Result.GetProperty("outcome").GetString(), json.Result.GetProperty("summary").GetString()));
        Assert.Equal(9, json.Plan().Count);
        Assert.Empty(json.Texts("refusals"));
        Assert.Empty(json.Texts("done"));
        Assert.Contains("Not confirmed.", json.Error, StringComparison.Ordinal);
        Assert.Equal(3, (await pc.Run("install", "--no-input")).Exit);

        Assert.Equal(before, pc.Tree());
        Assert.False(Directory.Exists(pc.Home));
        Assert.Equal("NotInstalled", await pc.Status());
    }

    [Fact]
    public async Task Status_doctor_and_verify_as_json_have_the_fields_and_checks_the_json_page_lists()
    {
        Arrange(FakeGraphicsCard.IntelArc);
        await PlanThenInstall();
        pc.Played(LoaderLog.Played(LoaderLog.Current));

        var status = await pc.Run("status", "--json");
        Assert.Equal(["schemaVersion", "relightVersion", "command", "result"], status.Root.EnumerateObject().Select(p => p.Name));
        Assert.Equal(1, status.Root.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("status", status.Root.GetProperty("command").GetString());
        string[] top = ["gameName", "location", "exe", "relightInstalled", "components", "iniExists", "settings", "compatibilityFlags", "compatibilityFlagsOfOtherKind", "gameRunning", "simulated", "elevated", "bink", "relight", "display"];
        Assert.Equal(top.Order(StringComparer.Ordinal), status.Result.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        string[] relight = ["status", "summary", "problems", "lastRun", "dataFolder", "wide", "interfaceScale", "hud", "saveFix", "graphicsFix", "notes"];
        Assert.Equal(relight.Order(StringComparer.Ordinal), status.Result.GetProperty("relight").EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        string[] lastRun = ["found", "fixLoaded", "guardsApplied", "fixHooks", "fixAccepted", "lines", "strikes", "wide", "gateReached", "interface", "version", "saveFix", "nulGuard", "hud"];
        var run = status.Result.GetProperty("relight").GetProperty("lastRun");
        Assert.Equal(lastRun.Order(StringComparer.Ordinal), run.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(LoaderLog.Current, run.GetProperty("version").GetInt32());
        Assert.Equal("~ HIGHDPIAWARE", status.Result.GetProperty("compatibilityFlags").GetString());

        var doctor = await pc.Run("doctor", "--json");
        string[] checks = ["platform", "not-elevated", "this-copy", "game-found", "exe-build", "game-closed", "other-mods", "other-files", "flawless-widescreen", "video-library", "compat-mode", "fault-tolerant-heap", "settings-file", "game-path", "virtualstore", "screen", "graphics-card", "relight", "last-run"];
        Assert.Equal(checks, doctor.Result.GetProperty("checks").EnumerateArray().Select(c => c.GetProperty("id").GetString()));
        Assert.All(doctor.Result.GetProperty("checks").EnumerateArray(), c => Assert.Equal(["id", "title", "status", "detail", "advice"], c.EnumerateObject().Select(p => p.Name)));
        Assert.True(doctor.Result.GetProperty("healthy").GetBoolean());

        var verify = await pc.Run("verify", "--json");
        Assert.Equal("verify", verify.Root.GetProperty("command").GetString());
        Assert.Equal(["install", "files", "payload", "backups", "exe", "settings", "last-run", "windows-record"], verify.Result.GetProperty("checks").EnumerateArray().Select(c => c.GetProperty("id").GetString()));
    }
}
