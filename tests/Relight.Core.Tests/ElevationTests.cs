using Relight.Core.Changes;
using Relight.Core.Doctor;
using Relight.TestKit;

namespace Relight.Core.Tests;

/// <summary>
/// An elevated run (as administrator) may keep its record in another profile, where a later normal run cannot
/// find it (Windows 11's Administrator protection): the changing commands refuse, doctor says so (M5e A1).
/// </summary>
public class ElevationTests
{
    private const string Advice = "run Relight from a normal, not-as-administrator terminal";

    [Fact]
    public void Install_refuses_an_elevated_run_and_says_how_to_run_it()
    {
        var game = FakeGame.Create();
        game.Token.IsElevated = true;
        var rig = game.Rig();

        var plan = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "0.0.0-test");

        Assert.Null(plan.Journal);
        var refusal = Assert.Single(plan.Refusals);
        Assert.Contains(Advice, refusal, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("another profile", refusal, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Uninstall_and_restore_refuse_an_elevated_run(bool restore)
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        game.Token.IsElevated = true;

        var plan = rig.Removal.Plan(rig.Inspector.Inspect(null), new RemovalOptions(restore), "0.0.0-test");

        Assert.Null(plan.Journal);
        Assert.Contains(Advice, Assert.Single(plan.Refusals), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Doctor_fails_an_elevated_run_with_the_advice_and_passes_a_normal_one()
    {
        var game = FakeGame.Create();
        var check = new ElevationCheck();

        Assert.Equal(CheckStatus.Pass, check.Run(game.Rig().Inspector.Inspect(null)).Status);
        game.Token.IsElevated = true;
        var result = check.Run(game.Rig().Inspector.Inspect(null));

        Assert.Equal(CheckStatus.Fail, result.Status);
        Assert.Contains(Advice, result.Advice, StringComparison.OrdinalIgnoreCase);
        Assert.False(check.NeedsGame);
    }
}
