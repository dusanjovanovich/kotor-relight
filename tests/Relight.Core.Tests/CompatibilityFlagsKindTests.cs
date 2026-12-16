using Relight.Core.Changes;
using Relight.Core.Doctor;
using Relight.TestKit;

namespace Relight.Core.Tests;

/// <summary>
/// The per-user compatibility flags (AppCompatFlags\Layers) as a value of another kind than plain text: a list
/// (REG_MULTI_SZ), a number (REG_DWORD). Windows writes plain text; Relight reads another kind as absent no longer, as
/// it once did, when install could write over it and uninstall delete it. It is a state Relight does not understand
/// (docs/safety.md rule 1): install refuses, doctor and verify warn, each with advice, and uninstall leaves it alone.
/// </summary>
public class CompatibilityFlagsKindTests
{
    private const string Layers = GameFiles.LayersKey;
    private const string OtherKind = "(other kind) REG_MULTI_SZ: ~|WINXPSP3";

    private static string Exe(FakeGame game) => game.InGame("swkotor.exe");

    private static string? Flags(FakeGame game) => game.Registry.All.GetValueOrDefault(Layers + "|" + Exe(game));

    [Fact]
    public void Install_refuses_a_value_of_another_kind_with_advice_and_changes_nothing()
    {
        var game = FakeGame.Create();
        game.Registry.SetOtherKind(Layers, Exe(game));
        var pristine = game.Snapshot();
        var rig = game.Rig();

        var plan = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t");

        Assert.Null(plan.Journal);
        var refusal = Assert.Single(plan.Refusals);
        Assert.Contains("another kind", refusal, StringComparison.Ordinal);
        Assert.Contains("Registry Editor", refusal, StringComparison.Ordinal); // the way out
        Assert.Contains("Properties > Compatibility", refusal, StringComparison.Ordinal);
        Assert.Equal(pristine, game.Snapshot());
    }

    [Fact]
    public void A_value_that_turns_into_another_kind_between_plan_and_apply_stops_the_install_and_is_left_alone()
    {
        var game = FakeGame.Create(new FakeGameOptions { CompatibilityFlags = "~ WINXPSP3" });
        var rig = game.Rig();
        var plan = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t");
        Assert.Empty(plan.Refusals);
        game.Registry.SetOtherKind(Layers, Exe(game));

        var result = rig.Engine.Install(plan);

        Assert.Equal(OtherKind, Flags(game));
        Assert.Equal(ChangeOutcome.RolledBack, result.Outcome);
        Assert.Contains(result.Problems, p => p.Contains("another kind", StringComparison.Ordinal));
    }

    [Fact]
    public void Doctor_warns_about_a_value_of_another_kind_with_advice()
    {
        var game = FakeGame.Create();
        game.Registry.SetOtherKind(Layers, Exe(game));

        var result = new CompatibilityModeCheck(game.Registry, game.Profiles).Run(game.Rig().Inspector.Inspect(null));

        Assert.Equal(CheckStatus.Warn, result.Status);
        Assert.Contains("another kind", result.Detail, StringComparison.Ordinal);
        Assert.Contains("Registry Editor", result.Advice, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, false)]          // only the high-DPI word was added
    [InlineData("~ WINXPSP3", false)]  // a mode was taken off too: undo would put it back
    [InlineData("~ WINXPSP3", true)]   // restore: the same undo, and the settings file back whole
    public void Uninstall_leaves_a_value_that_became_another_kind_alone_and_says_so(string? before, bool restore)
    {
        var game = FakeGame.Create(new FakeGameOptions { CompatibilityFlags = before });
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        game.Registry.SetOtherKind(Layers, Exe(game));

        var plan = rig.Removal.Plan(rig.Inspector.Inspect(null), new RemovalOptions(RestoreSettingsFile: restore), "t");
        var result = rig.Uninstall(restoreSettingsFile: restore);

        Assert.Equal(OtherKind, Flags(game));
        Assert.Contains(plan.Notes, n => n.Contains("another kind", StringComparison.Ordinal) && n.Contains("as it is", StringComparison.Ordinal));
        Assert.DoesNotContain(plan.Steps, s => s.Text.Contains("the compatibility", StringComparison.Ordinal)); // nothing promised
        Assert.Equal(ChangeOutcome.Done, result.Outcome);
        Assert.Contains(result.Done, d => d.Contains("another kind", StringComparison.Ordinal));
    }

    [Fact]
    public void Verify_and_status_say_the_value_is_of_another_kind()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        game.Registry.SetOtherKind(Layers, Exe(game));
        var state = rig.Inspector.Inspect(null);

        var report = new Verifier(game.Files, game.Payload, rig.Journals, rig.Reader, game.Profiles, game.Crashes, TimeProvider.System).Verify(state);

        var settings = Assert.Single(report.Checks, c => c.Id == "settings");
        Assert.Equal(CheckStatus.Warn, settings.Status);
        Assert.Contains("another kind", settings.Detail, StringComparison.Ordinal);
        Assert.Contains("Registry Editor", settings.Advice, StringComparison.Ordinal);
        Assert.True(state.CompatibilityFlagsOfOtherKind);
        Assert.Null(state.CompatibilityFlags);
    }
}
