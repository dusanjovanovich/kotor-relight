using Relight.Core.Changes;
using Relight.Core.Doctor;
using Relight.Core.Games;
using Relight.TestKit;

namespace Relight.Core.Tests;

/// <summary>
/// M5f: on Intel Arc graphics, Intel's current OpenGL driver crashes inside the graphics fix's shader programs a few
/// seconds after start (the owner's crash dumps). So the graphics fix is off by default there ('auto'), on everywhere
/// else; '--graphics-fix on' still forces it, and doctor and verify warn when it is on there. M5g: loader 7 hands
/// Intel's driver NUL-terminated shader text (the nul guard), so '--graphics-fix on' is meant to work there; the
/// default stays off (the owner's decision) and doctor passes once a start shows the guard at work.
/// </summary>
public class GraphicsCardTests
{
    private const string Arc = "Intel(R) Arc(TM) 140V GPU (16GB)";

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
    [InlineData("Intel(R) Arc(TM) A770 Graphics", "Intel Corporation", null, true)]
    [InlineData("Intel(R) Graphics", "Intel Corporation", "igxe2lpgicd32.dll", true)]   // Xe2 without the Arc name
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
        Assert.Equal(Arc, GraphicsAdapters.IntelArc(game.Registry)?.Name);
    }

    [Fact]
    public void A_first_install_on_intel_arc_leaves_the_graphics_fix_off_and_says_why()
    {
        var game = ArcPc();
        var rig = game.Rig();

        var plan = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t");

        Assert.Contains(plan.Notes, n => n == "Intel Arc graphics found (" + Arc + "): the graphics fix is left off by default. Intel's OpenGL driver crashes with it unless Relight's new workaround is in; '--graphics-fix on' switches it on with the workaround (new, not yet tried on a real PC).");
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(plan).Outcome);
        Assert.Equal("enabled=1\r\nk1dc=0\r\nmemfix=1\r\n", Config(game));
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

    [Fact]
    public void Graphics_fix_on_forces_it_on_intel_arc_with_a_warning()
    {
        var game = ArcPc();
        var rig = game.Rig();

        var plan = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(GraphicsFix: true), "t");

        Assert.Contains(plan.Notes, n => n == "Intel Arc graphics found (" + Arc + "): with the graphics fix on, Relight works around Intel's OpenGL driver bug (new, not yet tried on a real PC). If the game still closes a few seconds after start: 'relight install --graphics-fix auto'.");
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(plan).Outcome);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\n", Config(game));
    }

    [Fact]
    public void A_plain_install_keeps_a_graphics_fix_that_is_on_and_warns_auto_switches_it_off()
    {
        var game = ArcPc();
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(GraphicsFix: true), "t")).Outcome);

        var plain = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t");
        Assert.Contains(plain.Notes, n => n.Contains("Relight works around Intel's OpenGL driver bug", StringComparison.Ordinal));
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(plain).Outcome);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\n", Config(game));

        var auto = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(GraphicsFixAuto: true), "t");
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(auto).Outcome);
        Assert.Equal("enabled=1\r\nk1dc=0\r\nmemfix=1\r\n", Config(game));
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

    [Fact]
    public void Doctor_and_verify_warn_only_when_the_graphics_fix_is_on_on_intel_arc()
    {
        var game = ArcPc();
        var rig = game.Rig();
        var verifier = new Verifier(game.Files, game.Payload, rig.Journals, rig.Reader, game.Profiles, game.Crashes, TimeProvider.System, game.Registry);

        rig.Engine.Install(rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t"));
        var off = new GraphicsCardCheck(game.Registry).Run(rig.Inspector.Inspect(null));
        Assert.Equal(CheckStatus.Pass, off.Status);
        Assert.Equal("Intel Arc graphics (" + Arc + "): the graphics fix is off here by default, as Intel's OpenGL driver crashes the game with it on its own. '--graphics-fix on' now switches it on with Relight's workaround for that driver (new, not yet tried on a real PC).", off.Detail);
        Assert.DoesNotContain(verifier.Verify(rig.Inspector.Inspect(null)).Checks, c => c.Id == GraphicsCardCheck.CheckId);

        rig.Engine.Install(rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(GraphicsFix: true), "t"));
        var on = new GraphicsCardCheck(game.Registry).Run(rig.Inspector.Inspect(null));
        Assert.Equal(CheckStatus.Warn, on.Status);
        Assert.Equal("Intel Arc graphics (" + Arc + ") with the graphics fix on: Relight works around Intel's OpenGL driver bug since 1.0.0-rc.8 (new, not yet tried on a real PC).", on.Detail);
        Assert.Contains("If the game still closes within seconds of starting, 'relight install --graphics-fix auto'", on.Advice, StringComparison.Ordinal);
        var row = Assert.Single(verifier.Verify(rig.Inspector.Inspect(null)).Checks, c => c.Id == GraphicsCardCheck.CheckId);
        Assert.Equal(CheckStatus.Warn, row.Status);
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

        Assert.Contains(plan.Notes, n => n.Contains("the graphics fix stays on for AMD Radeon RX 7800 XT", StringComparison.Ordinal) && n.Contains("Relight works around Intel's OpenGL driver bug", StringComparison.Ordinal) && n.Contains("'relight install --graphics-fix off'", StringComparison.Ordinal));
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
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(plan).Outcome);
        Assert.Equal("enabled=1\r\nk1dc=0\r\nmemfix=1\r\n", Config(game));
    }

    private const string FixLog = "hooks installed=28/28 waited=0.3\ncapability ati_fragment_shader=accepted\n";

    private const string Guarded = "relight-loader 7 strikes=0 ui=on\r\napplying t=31\r\nk1dc loaded\r\nk1dc nul guard in\r\ngate reached\r\nmemfix applied 4/4 waited=3 ms\r\nsavefix off\r\ndone\r\n";

    [Theory]
    [InlineData(Guarded + "healthy\r\nk1dc nul guard handed=1 calls=3 terminated=3 passed=0 nomem=0 missing=0\r\n\r\nexit t=95000\r\n", CheckStatus.Pass)]
    [InlineData(Guarded + "k1dc nul guard handed=1 calls=3 terminated=3 passed=0 nomem=0 missing=0\r\nhealthy\r\n", CheckStatus.Pass)]          // still running past half a minute
    [InlineData(Guarded + "k1dc nul guard handed=1 calls=3 terminated=3 passed=0 nomem=0 missing=0\r\n\r\nexit t=3412\r\n", CheckStatus.Warn)]  // died within seconds
    [InlineData(Guarded + "k1dc nul guard handed=1 calls=3 terminated=3 passed=0 nomem=0 missing=0\r\n", CheckStatus.Warn)]                         // no good end
    [InlineData(Guarded + "healthy\r\nk1dc nul guard handed=1 calls=0 terminated=0 passed=0 nomem=0 missing=0\r\n\r\nexit t=95000\r\n", CheckStatus.Warn)] // nothing terminated yet
    [InlineData(Guarded + "k1dc nul guard handed=1 calls=3 terminated=3 passed=0 nomem=0 missing=0\r\n\r\nexit t=15000\r\n", CheckStatus.Warn)]  // closed after 15 s, never healthy: may be a crash
    [InlineData(Guarded + "healthy\r\nk1dc nul guard handed=1 calls=5 terminated=3 passed=0 nomem=2 missing=0\r\n\r\nexit t=95000\r\n", CheckStatus.Warn)] // two went over unterminated
    [InlineData(Guarded + "healthy\r\nk1dc nul guard handed=1 calls=4 terminated=3 passed=0 nomem=0 missing=1\r\n\r\nexit t=95000\r\n", CheckStatus.Warn)] // one had no driver function
    [InlineData("relight-loader 6 strikes=0 ui=on\r\napplying t=31\r\nk1dc loaded\r\ngate reached\r\ndone\r\nhealthy\r\n\r\nexit t=95000\r\n", CheckStatus.Warn)]
    public void Doctor_passes_on_intel_arc_with_the_fix_on_once_a_start_shows_the_nul_guard_at_work(string log, CheckStatus status)
    {
        var game = ArcPc();
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(GraphicsFix: true), "t")).Outcome);
        game.Add("relight/relight.log", log);
        game.Add("logs/K1DriverCompat.log", FixLog);

        var check = new GraphicsCardCheck(game.Registry).Run(rig.Inspector.Inspect(null));

        Assert.Equal(status, check.Status);
        if (status == CheckStatus.Pass)
        {
            Assert.Equal("Intel Arc graphics (" + Arc + ") with the graphics fix on: Relight's workaround for Intel's OpenGL driver was in at the last start (3 program(s) handed over terminated) and the game ran on normally.", check.Detail);
        }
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
        Assert.Contains("'relight install --graphics-fix auto'", check.Advice, StringComparison.Ordinal);
    }
}
