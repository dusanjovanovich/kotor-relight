using Relight.Core.Changes;
using Relight.Core.Doctor;
using Relight.Core.Games;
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

    private static readonly string Kind = GameFiles.FlagsOfOtherKind("swkotor.exe");

    private static readonly string Advice = GameFiles.FlagsOfOtherKindAdvice("swkotor.exe");

    private static readonly string Refusal = $"{Kind} Relight changes them at install, so it changes nothing. {Advice}";

    private const string LeftAlone = "Left the compatibility settings for swkotor.exe as they are: they are stored as another kind of registry value than plain text, so Relight cannot tell what they say";

    private static string Exe(FakeGame game) => game.InGame("swkotor.exe");

    /// <summary>What the advice adds under two names: the value meant is not the one of the name in use.</summary>
    private static string Elsewhere(string recorded) =>
        $" The value meant is the one named {recorded}: the game folder by the name it was set up through (a junction or a link), not the name used now, which 'relight doctor' looks at.";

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
        Assert.Equal(Refusal, Assert.Single(plan.Refusals));   // with the way out: the Registry Editor, then Properties > Compatibility
        Assert.Contains("Registry Editor", Advice, StringComparison.Ordinal);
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
        Assert.Single(result.Problems, p => p.Contains(Kind + " They were left as they are. " + Advice, StringComparison.Ordinal));
    }

    [Fact]
    public void Doctor_warns_about_a_value_of_another_kind_with_advice()
    {
        var game = FakeGame.Create();
        game.Registry.SetOtherKind(Layers, Exe(game));

        var result = new CompatibilityModeCheck(game.Registry, game.Profiles).Run(game.Rig().Inspector.Inspect(null));

        Assert.Equal(CheckStatus.Warn, result.Status);
        Assert.Equal(Kind + " 'relight install' refuses until they are.", result.Detail);
        Assert.Equal(Advice, result.Advice);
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
        Assert.Single(plan.Notes, n => n == $"{Kind} Uninstall leaves that value as it is, with what install changed in it. {Advice}");
        Assert.DoesNotContain(plan.Steps, s => s.Text.Contains("the compatibility", StringComparison.Ordinal)); // nothing promised
        Assert.Equal(ChangeOutcome.Done, result.Outcome);
        Assert.Single(result.Done, d => d == LeftAlone);   // said once, however many changes it leaves
    }

    [Fact]
    public void A_value_that_became_reg_expand_sz_reads_as_text_yet_is_left_alone_by_uninstall()
    {
        // M11-N2: Windows' ReadString gives a REG_EXPAND_SZ value as its expanded text, which the fake used to read as
        // null. With text there, every decision still goes by ReadValue: another kind, left alone.
        var game = FakeGame.Create();
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        game.Registry.SetExpandString(Layers, Exe(game), "~ HIGHDPIAWARE %NOTHING%", "~ HIGHDPIAWARE %NOTHING%");

        Assert.Equal("~ HIGHDPIAWARE %NOTHING%", game.Registry.ReadString(Layers, Exe(game)));
        Assert.True(game.Registry.ReadValue(Layers, Exe(game)).IsOtherKind);
        var result = rig.Uninstall();

        Assert.Equal(ChangeOutcome.Done, result.Outcome);
        Assert.Single(result.Done, d => d == LeftAlone);
        Assert.Equal("(other kind) REG_EXPAND_SZ: ~ HIGHDPIAWARE %NOTHING%", Flags(game));
        var again = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t");
        Assert.Equal(Refusal, Assert.Single(again.Refusals)); // and a new install refuses, as for any other kind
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
        Assert.Equal(Kind + " Relight leaves them alone; uninstall does not change them.", settings.Detail);
        Assert.Equal(Advice, settings.Advice);
        Assert.True(state.CompatibilityFlagsOfOtherKind);
        Assert.Null(state.CompatibilityFlags);
    }
    [Fact]
    public void Doctor_still_warns_about_a_mode_for_all_users_beside_a_per_user_value_of_another_kind()
    {
        var game = FakeGame.Create();
        game.Registry.SetOtherKind(Layers, Exe(game));
        game.Registry.Machine[Layers + "|" + Exe(game)] = "~ WINXPSP3";

        var result = new CompatibilityModeCheck(game.Registry, game.Profiles).Run(game.Rig().Inspector.Inspect(null));

        Assert.Equal(CheckStatus.Warn, result.Status);
        Assert.Equal(Kind + " 'relight install' refuses until they are. Set on the exe for all users of this PC: WINXPSP3.", result.Detail);
        Assert.Equal(Advice + " For the mode set for all users: Turn it off: right-click swkotor.exe > Properties > Compatibility > Change settings for all users (this needs an administrator; Relight never changes machine-wide settings). Old-Windows, 640x480 and reduced-colour modes cause black screens with modern fixes.", result.Advice);
    }

    [Fact]
    public void Verify_reports_settings_changed_by_hand_beside_a_value_of_another_kind()
    {
        var game = FakeGame.Create();
        game.Files.File.WriteAllText(game.InGame("swkotor.ini"), FakeGame.Ini.Replace("V-Sync=1", "V-Sync=0", StringComparison.Ordinal));
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        game.Registry.SetOtherKind(Layers, Exe(game));
        var key = rig.Journals.Read(game.GameFolder)!.Ops.First(o => o.Kind == OpKind.IniKey && o.Before != o.After);
        var ini = IniEditor.Parse(game.Files.File.ReadAllBytes(game.InGame(key.Target)));
        Assert.True(ini.Set(key.Section!, key.Key!, "12345"));
        game.Files.File.WriteAllBytes(game.InGame(key.Target), ini.ToBytes());

        var settings = Assert.Single(Verify(game, rig).Checks, c => c.Id == "settings");

        Assert.Equal(CheckStatus.Warn, settings.Status);
        Assert.Equal(Kind + " Relight leaves them alone; uninstall does not change them. Changed since install: " + key.Key + ".", settings.Detail);
        Assert.Equal(Advice + " A setting changed since install is allowed: uninstall leaves your values alone.", settings.Advice);
    }

    [Fact]
    public void A_value_with_no_flags_before_install_that_turns_into_another_kind_between_plan_and_apply_is_left_alone()
    {
        // No mode to take off: the only compatibility step is the high-DPI word (RegistryToken).
        var game = FakeGame.Create();
        var rig = game.Rig();
        var plan = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t");
        Assert.Empty(plan.Refusals);
        Assert.Equal(OpKind.RegistryToken, Assert.Single(plan.Journal!.Ops, o => o.Kind is OpKind.RegistryToken or OpKind.RegistryTokenRemoved).Kind);
        game.Registry.SetOtherKind(Layers, Exe(game));

        var result = rig.Engine.Install(plan);

        Assert.Equal(OtherKind, Flags(game));
        Assert.Equal(ChangeOutcome.RolledBack, result.Outcome);
        Assert.Single(result.Problems, p => p.Contains(Kind + " They were left as they are. " + Advice, StringComparison.Ordinal));
    }

    /// <summary>
    /// An install made through a second name of the game folder (H-C36, a junction): the record names the exe by that
    /// name, and Windows keeps the flags per name. The game is now used under its final name. Each name's value is set
    /// to <paramref name="recorded"/> and <paramref name="current"/> ("other" for a value of another kind).
    /// </summary>
    private static (FakeGame Game, Rig Rig, string Recorded) InstalledThroughSecondName(string? before, string recorded, string current)
    {
        var game = FakeGame.Create(new FakeGameOptions { CompatibilityFlags = before });
        var junction = game.Files.Path.Combine(game.Root, "Games", "swkotor");
        game.Folders.Links[junction] = game.GameFolder;
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        var name = game.Files.Path.Combine(junction, "swkotor.exe");
        var journal = rig.Journals.Read(game.GameFolder)!;
        rig.Journals.Write(journal with { Ops = [.. journal.Ops.Select(o => o.Kind is OpKind.RegistryToken or OpKind.RegistryTokenRemoved ? o with { Target = name } : o)] });
        var asInstalled = game.Registry.ReadString(Layers, Exe(game))!;
        foreach (var (value, which) in new[] { (name, recorded), (Exe(game), current) })
        {
            if (which == "other")
            {
                game.Registry.SetOtherKind(Layers, value);
            }
            else
            {
                game.Registry.Set(Layers, value, asInstalled);
            }
        }

        return (game, rig, name);
    }

    private static DoctorReport Verify(FakeGame game, Rig rig) =>
        new Verifier(game.Files, game.Payload, rig.Journals, rig.Reader, game.Profiles, game.Crashes, TimeProvider.System).Verify(rig.Inspector.Inspect(null));

    [Theory]
    [InlineData(null)]
    [InlineData("~ WINXPSP3")]
    public void Under_two_names_the_uninstall_plan_shows_the_compatibility_steps_that_are_done(string? before)
    {
        // The value under the current name is of another kind; the one the record names is plain text, so undo puts it right.
        var (game, rig, recorded) = InstalledThroughSecondName(before, "as installed", "other");
        var journal = rig.Journals.Read(game.GameFolder)!;
        var flagSteps = ChangeEngine.UndoOrder(journal).Select(u => u.Op).Where(o => o.Kind is OpKind.RegistryToken or OpKind.RegistryTokenRemoved && ChangeEngine.Undoable(o)).Select(ChangeEngine.DescribeUndo).ToList();
        Assert.NotEmpty(flagSteps);

        var plan = rig.Removal.Plan(rig.Inspector.Inspect(null), new RemovalOptions(RestoreSettingsFile: false), "t");
        var result = rig.Uninstall();

        Assert.Equal(flagSteps, plan.Steps.Select(s => s.Text).Where(flagSteps.Contains));
        Assert.DoesNotContain(plan.Notes, n => n.Contains("another kind", StringComparison.Ordinal));
        Assert.Equal(ChangeOutcome.Done, result.Outcome);
        Assert.Equal(before, game.Registry.ReadString(Layers, recorded));   // done as the plan said
        Assert.Equal(OtherKind, Flags(game));                                // the current name's value untouched
    }

    [Theory]
    [InlineData(null)]
    [InlineData("~ WINXPSP3")]
    public void Under_two_names_the_uninstall_plan_hides_the_compatibility_steps_that_are_left_alone(string? before)
    {
        // The value the record names is of another kind; the one under the current name is plain text.
        var (game, rig, recorded) = InstalledThroughSecondName(before, "other", "as installed");

        var plan = rig.Removal.Plan(rig.Inspector.Inspect(null), new RemovalOptions(RestoreSettingsFile: false), "t");
        var result = rig.Uninstall();

        Assert.DoesNotContain(plan.Steps, s => s.Text.Contains("the compatibility", StringComparison.Ordinal));
        Assert.Single(plan.Notes, n => n == $"{Kind} Uninstall leaves that value as it is, with what install changed in it. {Advice}{Elsewhere(recorded)}");
        Assert.Equal(ChangeOutcome.Done, result.Outcome);
        Assert.Equal(OtherKind, game.Registry.All[Layers + "|" + recorded]);
        Assert.Single(result.Done, d => d == LeftAlone);
    }

    [Fact]
    public void Under_two_names_verify_judges_the_value_the_record_names()
    {
        var (game, rig, _) = InstalledThroughSecondName(null, "as installed", "other");
        var settings = Assert.Single(Verify(game, rig).Checks, c => c.Id == "settings");
        Assert.Equal(CheckStatus.Pass, settings.Status);

        (game, rig, var recorded) = InstalledThroughSecondName(null, "other", "as installed");
        settings = Assert.Single(Verify(game, rig).Checks, c => c.Id == "settings");
        Assert.Equal(CheckStatus.Warn, settings.Status);
        Assert.Equal(Kind + " Relight leaves them alone; uninstall does not change them.", settings.Detail);
        Assert.Equal(Advice + Elsewhere(recorded), settings.Advice);
    }

    [Theory]
    [InlineData(null)]           // the high-DPI word alone, kept at the value it was added to (safety review M11)
    [InlineData("~ WINXPSP3")]   // and a mode taken off
    public void Under_two_names_install_refuses_when_a_step_it_carries_over_names_a_value_of_another_kind(string? before)
    {
        // The steps of the earlier install are carried over, under the name they were recorded by: that value is of
        // another kind now, and the engine would stop there. The plan says so first.
        var (game, rig, recorded) = InstalledThroughSecondName(before, "other", "as installed");
        var pristine = game.Snapshot();

        var plan = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t");

        Assert.Null(plan.Journal);
        var refusal = Assert.Single(plan.Refusals);
        Assert.Equal(Refusal + Elsewhere(recorded), refusal);
        Assert.Equal(pristine, game.Snapshot());
    }
}
