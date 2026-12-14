using Relight.Core.Changes;
using Relight.Core.Doctor;
using Relight.Core.Ports;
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
        game.Token.Elevation = TokenElevation.Full;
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
        game.Token.Elevation = TokenElevation.Full;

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
        game.Token.Elevation = TokenElevation.Full;
        var result = check.Run(game.Rig().Inspector.Inspect(null));

        Assert.Equal(CheckStatus.Fail, result.Status);
        Assert.Contains(Advice, result.Advice, StringComparison.OrdinalIgnoreCase);
        Assert.False(check.NeedsGame);
    }

    [Theory]
    [InlineData(TokenElevation.Default)]
    [InlineData(TokenElevation.Limited)]
    [InlineData(TokenElevation.Unknown)]
    public void Only_a_full_elevated_token_is_refused_not_an_admin_with_uac_off(TokenElevation elevation)
    {
        // M5e audit M5: with UAC off (EnableLUA=0) every process an administrator starts has a full token without a
        // split one (TokenElevationTypeDefault). It has no other profile to write to, and nothing it could do about a
        // refusal: install, uninstall, restore and doctor take it as a normal run. Unknown (the token cannot be read)
        // fails open, as before.
        var game = FakeGame.Create();
        game.Token.Elevation = elevation;
        var rig = game.Rig();
        var state = rig.Inspector.Inspect(null);

        Assert.False(state.Elevated);
        Assert.Empty(rig.Planner.Plan(state, new InstallOptions(), "0.0.0-test").Refusals);
        Assert.Equal(CheckStatus.Pass, new ElevationCheck().Run(state).Status);
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        Assert.Empty(rig.Removal.Plan(rig.Inspector.Inspect(null), new RemovalOptions(false), "0.0.0-test").Refusals);
    }
}
