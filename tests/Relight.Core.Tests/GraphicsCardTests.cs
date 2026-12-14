using Relight.Core.Changes;
using Relight.Core.Doctor;
using Relight.Core.Games;
using Relight.TestKit;

namespace Relight.Core.Tests;

/// <summary>
/// M5f: on Intel Arc graphics, Intel's current OpenGL driver crashes inside the graphics fix's shader programs a few
/// seconds after start (the owner's crash dumps), so the fix was off by default there. M5g: loader 7 hands Intel's
/// driver NUL-terminated shader text (the nul guard). M5h: that worked on the owner's Arc PC (the rc.8 test), so
/// '--graphics-fix auto' is on everywhere, Arc included; a plain install keeps a k1dc=0 that is set up, and says that
/// auto now switches it on. Doctor passes, with a mild note until a start shows the guard at work, and warns only when
/// the guard was not in or a start died.
/// </summary>
public class GraphicsCardTests
{
    private const string Arc = "Intel(R) Arc(TM) A770 Graphics";

    private static string Config(FakeGame game) => game.Files.File.ReadAllText(game.InGame("relight/relight.cfg"));

    private static void Adapter(FakeGame game, int slot, string name, string? provider, string? openGl = null)
    {
        var key = GraphicsAdapters.ClassKey + @"\" + slot.ToString("D4", System.Globalization.CultureInfo.InvariantCulture);
        game.Registry.Machine[key + "|DriverDesc"] = name;
        if (provider is not null)
        {
            game.Registry.Machine[key + "|ProviderName"] = provider;
        }

        if (openGl is not null)
        {
            game.Registry.Machine[key + "|OpenGLDriverNameWoW"] = openGl;
        }
    }

    private static FakeGame ArcPc()
    {
        var game = FakeGame.Create();
        Adapter(game, 0, Arc, "Intel Corporation", @"C:\Windows\System32\DriverStore\FileRepository\x\igxe2lpgicd32.dll");
        return game;
    }

    [Theory]
    [InlineData(Arc, "Intel Corporation", null, true)]
    [InlineData("Intel(R) Arc(TM) B580 Graphics", "Intel Corporation", null, true)]
    [InlineData("Intel(R) Graphics", "Intel Corporation", "igxe2lpgicd32.dll", true)]   // Xe2 without the Arc name
    [InlineData("Intel(R) Graphics", "Intel Corporation", "igxe2lpgicd64.dll\nigxe2lpgicd32.dll", true)]   // a list value (REG_MULTI_SZ), as the registry adapter joins it: one entry per line
    [InlineData("Intel(R) UHD Graphics", "Intel Corporation", "ig9icd64.dll\nig9icd32.dll", false)]
    [InlineData("Intel(R) Iris(R) Xe Graphics", "Intel Corporation", "ig9icd32.dll", false)]
    [InlineData("AMD Radeon RX 7800 XT", "Advanced Micro Devices, Inc.", "atiglpxx.dll", false)]
    [InlineData("NVIDIA GeForce RTX 4070", "NVIDIA", "nvoglv32.dll", false)]
    [InlineData("Arc something", "Contoso", null, false)]
    public void An_adapter_is_intel_arc_by_its_name_or_its_xe2_opengl_driver(string name, string provider, string? openGl, bool arc)
    {
        Assert.Equal(arc, new GraphicsAdapter(name, provider, openGl).IsIntelArc);
    }

    [Fact]
    public void Adapters_are_found_past_a_gap_in_the_numbering()
    {
        var game = FakeGame.Create();
        Adapter(game, 0, "Microsoft Basic Display Adapter", "Microsoft");
        Adapter(game, 3, Arc, "Intel Corporation");

        Assert.Equal(["Microsoft Basic Display Adapter", Arc], GraphicsAdapters.Read(game.Registry).Select(a => a.Name));
        Assert.Equal(Arc, GraphicsAdapters.ArcAndOther(game.Registry).Arc?.Name);
    }

    private const string OnNote = "Intel Arc graphics found (" + Arc + "): with the graphics fix on, Relight works around Intel's OpenGL driver bug (it worked on a real Arc PC). If the game still closes a few seconds after start: 'relight install --graphics-fix off'.";

    [Fact]
    public void A_first_install_on_intel_arc_switches_the_graphics_fix_on_with_the_workaround()
    {
        var game = ArcPc();
        var rig = game.Rig();

        var plan = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t");

        Assert.Contains(plan.Notes, n => n == OnNote);
        Assert.DoesNotContain(plan.Notes, n => n.Contains("off by default", StringComparison.Ordinal) || n.Contains("not yet tried", StringComparison.Ordinal));
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(plan).Outcome);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\n", Config(game));
    }

    [Fact]
    public void A_first_install_elsewhere_keeps_the_graphics_fix_on_without_a_note()
    {
        var game = FakeGame.Create();
        Adapter(game, 0, "AMD Radeon RX 7800 XT", "Advanced Micro Devices, Inc.");
        var rig = game.Rig();

        var plan = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t");

        Assert.DoesNotContain(plan.Notes, n => n.Contains("Intel Arc", StringComparison.Ordinal));
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(plan).Outcome);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\n", Config(game));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(null, true)]
    public void Graphics_fix_on_and_auto_on_intel_arc_both_switch_it_on_with_the_same_note(bool? on, bool auto)
    {
        var game = ArcPc();
        var rig = game.Rig();

        var plan = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(GraphicsFix: on, GraphicsFixAuto: auto), "t");

        Assert.Contains(plan.Notes, n => n == OnNote);
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(plan).Outcome);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\n", Config(game));
    }

    [Fact]
    public void A_plain_install_on_intel_arc_keeps_a_graphics_fix_that_is_off_and_says_auto_now_switches_it_on()
    {
        var game = ArcPc();
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(GraphicsFix: false), "t")).Outcome);

        var plain = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t");
        Assert.Contains(plain.Notes, n => n == "Intel Arc graphics found (" + Arc + "): the graphics fix stays off, as set up. '--graphics-fix auto' now switches it on, with Relight's workaround for Intel's OpenGL driver (it worked on a real Arc PC).");
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(plain).Outcome);
        Assert.Equal("enabled=1\r\nk1dc=0\r\nmemfix=1\r\n", Config(game));

        var auto = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(GraphicsFixAuto: true), "t");
        Assert.Contains(auto.Notes, n => n == OnNote);
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(auto).Outcome);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\n", Config(game));

        // A plain install keeps it on from then on.
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\n", Config(game));
    }

    [Fact]
    public void Auto_elsewhere_switches_a_graphics_fix_that_was_off_back_on()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(GraphicsFix: false), "t")).Outcome);

        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(GraphicsFixAuto: true), "t")).Outcome);

        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\n", Config(game));
    }

    private const string NotYetSeen = "Intel Arc graphics (" + Arc + ") with the graphics fix on, with Relight's workaround for Intel's OpenGL driver (it worked on a real Arc PC). The last start does not show it at work yet: play past the first half minute, then run 'relight doctor' again.";

    [Fact]
    public void Doctor_on_intel_arc_passes_with_the_fix_off_or_not_yet_seen_at_work_and_verify_stays_quiet()
    {
        var game = ArcPc();
        var rig = game.Rig();
        var verifier = new Verifier(game.Files, game.Payload, rig.Journals, rig.Reader, game.Profiles, game.Crashes, TimeProvider.System, game.Registry);
        Assert.Equal("Intel Arc graphics (" + Arc + "): the graphics fix goes on with Relight's workaround for Intel's OpenGL driver (worked on a real Arc PC).", new GraphicsCardCheck(game.Registry).Run(rig.Inspector.Inspect(null)).Detail);

        rig.Engine.Install(rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(GraphicsFix: false), "t"));
        var off = new GraphicsCardCheck(game.Registry).Run(rig.Inspector.Inspect(null));
        Assert.Equal(CheckStatus.Pass, off.Status);
        Assert.Equal("Intel Arc graphics (" + Arc + ") with the graphics fix off. '--graphics-fix auto' switches it on with Relight's workaround (worked on a real Arc PC).", off.Detail);
        Assert.DoesNotContain(verifier.Verify(rig.Inspector.Inspect(null)).Checks, c => c.Id == GraphicsCardCheck.CheckId);

        rig.Engine.Install(rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(GraphicsFixAuto: true), "t"));
        var on = new GraphicsCardCheck(game.Registry).Run(rig.Inspector.Inspect(null));
        Assert.Equal(CheckStatus.Pass, on.Status);
        Assert.Equal(NotYetSeen, on.Detail);
        Assert.DoesNotContain(verifier.Verify(rig.Inspector.Inspect(null)).Checks, c => c.Id == GraphicsCardCheck.CheckId);
    }

    [Fact]
    public void Doctor_passes_elsewhere_and_skips_when_nothing_can_be_read()
    {
        var none = FakeGame.Create();
        Assert.Equal(CheckStatus.Skip, new GraphicsCardCheck(none.Registry).Run(none.Rig().Inspector.Inspect(null)).Status);

        var amd = FakeGame.Create();
        Adapter(amd, 0, "AMD Radeon RX 7800 XT", "Advanced Micro Devices, Inc.");
        var result = new GraphicsCardCheck(amd.Registry).Run(amd.Rig().Inspector.Inspect(null));
        Assert.Equal(CheckStatus.Pass, result.Status);
        Assert.Equal("AMD Radeon RX 7800 XT: nothing known against the graphics fix.", result.Detail);
    }

    [Fact]
    public void Intel_arc_beside_a_radeon_keeps_the_graphics_fix_on_with_a_note()
    {
        var game = FakeGame.Create();
        Adapter(game, 0, "Intel(R) Arc(TM) Graphics", "Intel Corporation");
        Adapter(game, 1, "AMD Radeon RX 7800 XT", "Advanced Micro Devices, Inc.");
        var rig = game.Rig();

        var plan = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t");

        Assert.Contains(plan.Notes, n => n == "Intel Arc graphics (Intel(R) Arc(TM) Graphics) and AMD Radeon RX 7800 XT found: the graphics fix is on. Should the game run on the Intel Arc, Relight works around Intel's OpenGL driver bug (it worked on a real Arc PC); if it still closes a few seconds after start: 'relight install --graphics-fix off'.");
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(plan).Outcome);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\n", Config(game));
        var check = new GraphicsCardCheck(game.Registry).Run(rig.Inspector.Inspect(null));
        Assert.Equal(CheckStatus.Pass, check.Status);
        Assert.StartsWith("AMD Radeon RX 7800 XT, with Intel Arc graphics", check.Detail, StringComparison.Ordinal);
        Assert.Contains("Relight works around Intel's OpenGL driver bug", check.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Only_the_adapters_windows_started_count_when_that_list_can_be_read()
    {
        var game = FakeGame.Create();
        Adapter(game, 0, "NVIDIA GeForce GTX 1060", "NVIDIA");      // the card that was taken out; its entry stays
        Adapter(game, 1, Arc, "Intel Corporation");
        const string Video = @"SYSTEM\CurrentControlSet\Control\Video\{1234}\0000";
        game.Registry.Machine[GraphicsAdapters.DeviceMapKey + @"|\Device\Video0"] = @"\Registry\Machine\" + Video;
        game.Registry.Machine[GraphicsAdapters.DeviceMapKey + @"|\Device\Video1"] = @"\REGISTRY\MACHINE\" + Video; // the same adapter twice
        game.Registry.Machine[Video + "|DriverDesc"] = Arc;
        game.Registry.Machine[Video + "|ProviderName"] = "Intel Corporation";
        var rig = game.Rig();

        Assert.Equal([Arc], GraphicsAdapters.Read(game.Registry).Select(a => a.Name));
        var plan = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t");
        Assert.Contains(plan.Notes, n => n == OnNote);       // the Arc on its own: no word of the NVIDIA card taken out
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(plan).Outcome);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\n", Config(game));
    }

    private const string FixLog = "hooks installed=28/28 waited=0.3\ncapability ati_fragment_shader=accepted\n";

    /// <summary>A start of loader 9 with the graphics fix and its workaround in, as the loader writes it.</summary>
    private static LoaderLogBuilder Guarded => LoaderLogBuilder.V9();

    [Theory]
    [InlineData("good", CheckStatus.Pass, true)]
    [InlineData("running", CheckStatus.Pass, true)]              // still running past half a minute
    [InlineData("died in seconds", CheckStatus.Warn, false)]     // an exit three seconds in
    [InlineData("no end", CheckStatus.Warn, false)]              // no good end: died
    [InlineData("nothing compiled", CheckStatus.Pass, false)]    // nothing terminated yet: a mild note
    [InlineData("closed early", CheckStatus.Pass, false)]        // closed after 15 s, never healthy: not seen at work
    [InlineData("no memory", CheckStatus.Pass, false)]           // two went over unterminated (verify's row says so)
    [InlineData("no function", CheckStatus.Pass, false)]         // one had no driver function (verify's row says so)
    [InlineData("declined", CheckStatus.Pass, false)]            // loader 10: a lookup got the driver's own function (verify's row says so)
    [InlineData("older loader", CheckStatus.Pass, false)]        // loader 6: nothing to see
    public void Doctor_on_intel_arc_with_the_fix_on_passes_and_warns_only_when_a_start_died(string kind, CheckStatus status, bool atWork)
    {
        string log = kind switch
        {
            "good" => Guarded.NulGuardCounts(1, 3, 3).Healthy().Exit(95000),
            "running" => Guarded.NulGuardCounts(1, 3, 3).Healthy(),
            "died in seconds" => Guarded.NulGuardCounts(1, 3, 3).Exit(3412),
            "no end" => Guarded.NulGuardCounts(1, 3, 3),
            "nothing compiled" => Guarded.NulGuardCounts(1, 0, 0).Healthy().Exit(95000),
            "closed early" => Guarded.NulGuardCounts(1, 3, 3).Exit(15000),
            "no memory" => Guarded.NulGuardCounts(1, 5, 3, noMem: 2).Healthy().Exit(95000),
            "no function" => Guarded.NulGuardCounts(1, 4, 3, missing: 1).Healthy().Exit(95000),
            "declined" => LoaderLogBuilder.V10().NulGuardCounts(2, 3, 3, declined: 1).Healthy().Exit(95000),
            _ => "relight-loader 6 strikes=0 ui=on\r\napplying t=31\r\nk1dc loaded\r\ngate reached\r\ndone\r\nhealthy\r\n\r\nexit t=95000\r\n",
        };

        var game = ArcPc();
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t")).Outcome);
        game.Add("relight/relight.log", log);
        game.Add("logs/K1DriverCompat.log", FixLog);

        var check = new GraphicsCardCheck(game.Registry).Run(rig.Inspector.Inspect(null));

        Assert.Equal(status, check.Status);
        Assert.Equal(
            status == CheckStatus.Warn ? "Intel Arc graphics (" + Arc + ") with the graphics fix on, with Relight's workaround for Intel's OpenGL driver. The last start did not finish."
            : atWork ? "Intel Arc graphics (" + Arc + ") with the graphics fix on: Relight's workaround for Intel's OpenGL driver was in at the last start (3 program(s) handed over terminated) and the game ran on normally."
            : NotYetSeen,
            check.Detail);
    }

    [Fact]
    public void Doctor_warns_on_intel_arc_with_the_reason_when_the_nul_guard_did_not_go_in()
    {
        var game = ArcPc();
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(GraphicsFix: true), "t")).Outcome);
        game.Add("relight/relight.log", "relight-loader 7 strikes=0 ui=on\r\napplying t=31\r\nk1dc loaded\r\nk1dc nul guard not in: its GetProcAddress slot is empty\r\ngate reached\r\ndone\r\nhealthy\r\n\r\nexit t=95000\r\n");
        game.Add("logs/K1DriverCompat.log", FixLog);

        var check = new GraphicsCardCheck(game.Registry).Run(rig.Inspector.Inspect(null));

        Assert.Equal(CheckStatus.Warn, check.Status);
        Assert.EndsWith(" At the last start the workaround was not in: its GetProcAddress slot is empty.", check.Detail, StringComparison.Ordinal);
        Assert.Contains("'relight install --graphics-fix off'", check.Advice, StringComparison.Ordinal);
    }
}
