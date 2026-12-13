using Relight.Core.Doctor;
using Relight.Core.Games;
using Relight.TestKit;

namespace Relight.Core.Tests;

public class DoctorTests
{
    private static IDoctorCheck[] AllChecks(FakeGame game) =>
    [
        new PlatformCheck(), new GameFoundCheck(), new ExeBuildCheck(), new GameNotRunningCheck(),
        new ConflictsCheck(), new CompatibilityModeCheck(game.Registry, game.Profiles), new FaultTolerantHeapCheck(game.Registry, game.Profiles), new SettingsFileCheck(), new GamePathCheck(),
    ];

    private static DoctorReport Run(FakeGameOptions? options = null, string? gameDir = null)
    {
        var game = FakeGame.Create(options);
        var inspector = game.Rig().Inspector;
        return new DoctorRunner(AllChecks(game)).Run(inspector.Inspect(gameDir));
    }

    private static CheckStatus Status(DoctorReport report, string id) => report.Checks.Single(c => c.Id == id).Status;

    [Fact]
    public void A_clean_steam_game_passes_every_check()
    {
        var report = Run();

        Assert.True(report.Healthy);
        Assert.All(report.Checks, c => Assert.Equal(CheckStatus.Pass, c.Status));
    }

    [Fact]
    public void No_game_fails_once_and_skips_the_rest()
    {
        var report = Run(new FakeGameOptions { NoSteam = true });

        Assert.False(report.Healthy);
        Assert.Equal(CheckStatus.Fail, Status(report, "game-found"));
        Assert.All(report.Checks.Where(c => c.Id is not ("platform" or "game-found")), c => Assert.Equal(CheckStatus.Skip, c.Status));
    }

    [Fact]
    public void An_unknown_exe_fails_and_a_known_other_build_warns()
    {
        Assert.Equal(CheckStatus.Fail, Status(Run(new FakeGameOptions { Exe = FakeExeChoice.Unknown }), "exe-build"));
        Assert.Equal(CheckStatus.Warn, Status(Run(new FakeGameOptions { Exe = FakeExeChoice.Clean }), "exe-build"));
    }

    [Fact]
    public void Conflicting_mods_fail()
    {
        Assert.Equal(CheckStatus.Fail, Status(Run(new FakeGameOptions { Kmrp = true }), "other-mods"));

        // Since M2 Relight carries the graphics fix itself, so a second copy of it is a conflict, not a note.
        Assert.Equal(CheckStatus.Fail, Status(Run(new FakeGameOptions { AsiLoader = true }), "other-mods"));
    }

    [Theory]
    [InlineData("~ WINXPSP3", CheckStatus.Warn)]
    [InlineData("~ HIGHDPIAWARE WIN8RTM", CheckStatus.Warn)]
    [InlineData("~ HIGHDPIAWARE DISABLEDXMAXIMIZEDWINDOWEDMODE", CheckStatus.Pass)]
    public void Old_windows_compatibility_modes_warn(string flags, CheckStatus expected) =>
        Assert.Equal(expected, Status(Run(new FakeGameOptions { CompatibilityFlags = flags }), "compat-mode"));

    [Theory]
    [InlineData("~ FaultTolerantHeap", null, CheckStatus.Warn, "for your user")]
    [InlineData("~ HIGHDPIAWARE faulttolerantheap", null, CheckStatus.Warn, "for your user")]
    [InlineData(null, "FaultTolerantHeap", CheckStatus.Warn, "for all users")]
    [InlineData("~ HIGHDPIAWARE", "~ WINXPSP3", CheckStatus.Pass, "not switched on")]
    [InlineData("~ FaultTolerantHeapX", null, CheckStatus.Pass, "not switched on")]
    public void Windows_fault_tolerant_heap_on_the_game_is_a_warning_that_says_what_it_means(string? user, string? machine, CheckStatus expected, string says)
    {
        // H-K1: Windows switches it on by itself after a few crashes; it can hide the double free the save
        // fix's observe run is meant to catch.
        var game = FakeGame.Create(new FakeGameOptions { CompatibilityFlags = user });
        if (machine is not null)
        {
            game.Registry.Machine[Relight.Core.Changes.GameFiles.LayersKey + "|" + game.InGame("swkotor.exe")] = machine;
        }

        var result = new DoctorRunner(AllChecks(game)).Run(game.Rig().Inspector.Inspect(null)).Checks.Single(c => c.Id == "fault-tolerant-heap");

        Assert.Equal(expected, result.Status);
        Assert.Contains(says, result.Detail, StringComparison.Ordinal);
        if (expected == CheckStatus.Warn)
        {
            Assert.Contains("save fix", result.Advice, StringComparison.Ordinal);
            Assert.Contains("FthSysprepSpecialize", result.Advice, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Running_game_missing_ini_and_simulation_warn()
    {
        var report = Run(new FakeGameOptions { Running = true, Ini = false });

        Assert.Equal(CheckStatus.Warn, Status(report, "game-closed"));
        Assert.Equal(CheckStatus.Warn, Status(report, "settings-file"));
        Assert.True(report.Healthy);
    }

    [Fact]
    public void Every_warning_and_failure_comes_with_advice()
    {
        var reports = new[]
        {
            Run(new FakeGameOptions { NoSteam = true }),
            Run(new FakeGameOptions { Exe = FakeExeChoice.Unknown, Kmrp = true, Running = true, Ini = false, CompatibilityFlags = "WINXPSP2" }),
            Run(new FakeGameOptions { Exe = FakeExeChoice.Clean, AsiLoader = true }),
        };

        Assert.All(reports.SelectMany(r => r.Checks).Where(c => c.Status is CheckStatus.Warn or CheckStatus.Fail), c => Assert.False(string.IsNullOrWhiteSpace(c.Advice)));
    }

    [Fact]
    public void Check_ids_are_unique()
    {
        var checks = AllChecks(FakeGame.Create());

        Assert.Equal(checks.Length, checks.Select(c => c.Id).Distinct().Count());
    }
}
