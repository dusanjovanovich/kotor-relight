using System.Text.Json.Nodes;
using Relight.Core.Changes;
using Relight.Core.Doctor;
using Relight.TestKit;

namespace Relight.Core.Tests;

/// <summary>
/// Old compatibility modes on the exe (Windows XP, 640x480, 256 colours and their kin) break in-memory patching and
/// give black screens or a black square (KMRP issue 39). Install takes each one off the per-user value and records
/// it; uninstall and restore put back exactly what was there (M5e A2). The machine-wide value is only warned about.
/// </summary>
public class CompatibilityModeTests
{
    private const string Layers = GameFiles.LayersKey;

    private static string? Flags(FakeGame game) => game.Registry.ReadString(Layers, game.InGame("swkotor.exe"));

    [Theory]
    [InlineData("~ WINXPSP3", "~ HIGHDPIAWARE", "WINXPSP3")]
    [InlineData("WINXPSP3", "~ HIGHDPIAWARE", "WINXPSP3")]
    [InlineData("~ 256COLOR WINXPSP3 DISABLEDXMAXIMIZEDWINDOWEDMODE", "~ DISABLEDXMAXIMIZEDWINDOWEDMODE HIGHDPIAWARE", "256COLOR,WINXPSP3")]
    [InlineData("~ HIGHDPIAWARE WIN7RTM", "~ HIGHDPIAWARE", "WIN7RTM")]
    [InlineData("~ 640X480 16BITCOLOR VISTASP2 RUNASADMIN", "~ RUNASADMIN HIGHDPIAWARE", "640X480,16BITCOLOR,VISTASP2")]
    [InlineData("~ DPIUNAWARE NT4SP5", "~ DPIUNAWARE", "NT4SP5")]
    [InlineData("~ WINSRV03SP1", "~ HIGHDPIAWARE", "WINSRV03SP1")]
    public void Install_takes_old_modes_off_keeps_the_rest_and_uninstall_and_restore_put_back_exactly_what_was_there(string before, string installed, string removed)
    {
        foreach (var restore in new[] { false, true })
        {
            var game = FakeGame.Create(new FakeGameOptions { CompatibilityFlags = before });
            var pristine = game.Snapshot();
            var rig = game.Rig();

            var plan = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t");
            foreach (var word in removed.Split(','))
            {
                Assert.Contains(plan.Steps, s => s.Text.Contains(word, StringComparison.Ordinal) && !s.AlreadyDone);
            }

            Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(plan).Outcome);
            Assert.Equal(installed, Flags(game));
            var journal = rig.Journals.Read(game.GameFolder)!;
            Assert.Equal(removed.Split(','), journal.Ops.Where(o => o.Kind == OpKind.RegistryTokenRemoved).Select(o => o.Key));
            Assert.Equal(2, journal.Schema);

            Assert.Equal(ChangeOutcome.Done, rig.Uninstall(restoreSettingsFile: restore).Outcome);
            Assert.Equal(before, Flags(game));
            Assert.Equal(pristine, game.Snapshot());
        }
    }

    [Theory]
    [InlineData("~ WINXPSP3 WINXPSP3", "~ HIGHDPIAWARE")]
    [InlineData("~ WINXPSP3 winxpsp3", "~ HIGHDPIAWARE")]
    [InlineData("~ WINXPSP3 WINXPSP3 HIGHDPIAWARE", "~ HIGHDPIAWARE")]
    [InlineData("~ winxpsp3 RUNASADMIN WinXpSp3", "~ RUNASADMIN HIGHDPIAWARE")]
    public void A_mode_written_twice_or_in_another_case_is_taken_off_once_and_put_back_exactly(string before, string installed)
    {
        // A hand edit or another tool can leave the same word twice, or in other letters; Windows reads it either way
        // (final M5e reviews: differential F1, safety M1).
        var game = FakeGame.Create(new FakeGameOptions { CompatibilityFlags = before });
        var pristine = game.Snapshot();
        var rig = game.Rig();

        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        Assert.Equal(installed, Flags(game));
        var journal = rig.Journals.Read(game.GameFolder)!; // the record it wrote is one it believes
        Assert.Single(journal.Ops, o => o.Kind == OpKind.RegistryTokenRemoved);

        Assert.Equal(ChangeOutcome.Done, rig.Uninstall().Outcome);
        Assert.Equal(before, Flags(game));
        Assert.Equal(pristine, game.Snapshot());
    }

    [Fact]
    public void A_plan_whose_record_could_not_be_read_back_is_refused_and_nothing_is_written()
    {
        // A planner fault stands in here as a record store that knows the exe by another name: the registry change
        // the plan records is then not one the store believes. Install must refuse, not write a record nothing reads.
        var game = FakeGame.Create(new FakeGameOptions { CompatibilityFlags = "~ WINXPSP3" });
        var rig = game.Rig();
        var store = new JournalStore(game.Files, game.Environment, new FakeProfiles(game.Profiles.Profile with { ExeName = "other.exe" }), game.Folders);
        var planner = new InstallPlanner(game.Files, game.Registry, game.Payload, store, rig.Reader, game.Profiles);
        var pristine = game.Snapshot();

        var plan = planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t");

        Assert.Null(plan.Journal);
        Assert.Contains(plan.Refusals, r => r.Contains("could not read back", StringComparison.Ordinal));
        Assert.Equal(pristine, game.Snapshot());
        Assert.Throws<InvalidDataException>(() => store.Write(rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t").Journal!));
        Assert.DoesNotContain(game.Files.AllFiles, f => f.EndsWith("journal.json", StringComparison.Ordinal));
    }

    [Fact]
    public void Without_an_old_mode_the_record_stays_in_the_first_format_and_names_none()
    {
        var game = FakeGame.Create(new FakeGameOptions { CompatibilityFlags = "~ DISABLEDXMAXIMIZEDWINDOWEDMODE" });
        var rig = game.Rig();

        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);

        var journal = rig.Journals.Read(game.GameFolder)!;
        Assert.Equal(1, journal.Schema); // an older Relight still reads it
        Assert.DoesNotContain(journal.Ops, o => o.Kind == OpKind.RegistryTokenRemoved);
    }

    [Fact]
    public void Installing_again_changes_nothing_and_a_mode_set_again_later_is_taken_off_and_put_back_too()
    {
        var game = FakeGame.Create(new FakeGameOptions { CompatibilityFlags = "~ WINXPSP3" });
        var pristine = game.Snapshot();
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        Assert.True(rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t").NothingToDo);

        // The player sets Windows 7 mode in the exe's properties afterwards; the next install takes it off as well.
        game.Registry.Set(Layers, game.InGame("swkotor.exe"), "~ HIGHDPIAWARE WIN7RTM");
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        Assert.Equal("~ HIGHDPIAWARE", Flags(game));

        // Both modes were taken off by Relight, so both go back; Relight's own flag goes.
        Assert.Equal(ChangeOutcome.Done, rig.Uninstall().Outcome);
        Assert.Equal("~ WINXPSP3 WIN7RTM", Flags(game));
        Assert.Equal(pristine.Where(p => !p.Key.StartsWith("registry:" + Layers, StringComparison.Ordinal)), game.Snapshot().Where(p => !p.Key.StartsWith("registry:" + Layers, StringComparison.Ordinal)));
    }

    [Fact]
    public void A_word_the_player_added_since_install_stays_and_the_mode_is_put_back_beside_it()
    {
        var game = FakeGame.Create(new FakeGameOptions { CompatibilityFlags = "~ WINXPSP3 DISABLETHEMES" });
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        Assert.Equal("~ DISABLETHEMES HIGHDPIAWARE", Flags(game));
        game.Registry.Set(Layers, game.InGame("swkotor.exe"), "~ DISABLETHEMES HIGHDPIAWARE RUNASADMIN");

        Assert.Equal(ChangeOutcome.Done, rig.Uninstall().Outcome);

        Assert.Equal("~ WINXPSP3 DISABLETHEMES RUNASADMIN", Flags(game));
    }

    [Fact]
    public void A_mode_is_not_put_back_beside_another_windows_version_the_player_chose_since()
    {
        // Two Windows versions at once is not a setting anyone chose: the player's later choice wins, and the plan
        // and the report say so (final M5e safety review L1, rule 4).
        var game = FakeGame.Create(new FakeGameOptions { CompatibilityFlags = "~ WINXPSP3 RUNASADMIN" });
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        game.Registry.Set(Layers, game.InGame("swkotor.exe"), "~ WIN7RTM RUNASADMIN HIGHDPIAWARE");

        var plan = rig.Removal.Plan(rig.Inspector.Inspect(null), new RemovalOptions(RestoreSettingsFile: false), "t");
        Assert.Contains(plan.Steps, s => s.Text.Contains("WINXPSP3", StringComparison.Ordinal) && s.Text.Contains("unless", StringComparison.Ordinal));
        var result = rig.Engine.Remove(plan.Journal!, restoreSettingsFile: false);

        Assert.Equal(ChangeOutcome.Done, result.Outcome);
        Assert.Equal("~ WIN7RTM RUNASADMIN", Flags(game));
        Assert.Contains(result.Done, d => d.Contains("WINXPSP3", StringComparison.Ordinal) && d.Contains("WIN7RTM", StringComparison.Ordinal) && d.Contains("left", StringComparison.OrdinalIgnoreCase));
        Assert.Null(rig.Journals.Read(game.GameFolder));
    }

    [Fact]
    public void A_colour_mode_goes_back_beside_a_windows_version_chosen_since()
    {
        // 256COLOR is not a Windows version: next to WIN7RTM it is a setting that makes sense, so it goes back.
        var game = FakeGame.Create(new FakeGameOptions { CompatibilityFlags = "~ 256COLOR" });
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        game.Registry.Set(Layers, game.InGame("swkotor.exe"), "~ WIN7RTM HIGHDPIAWARE");

        Assert.Equal(ChangeOutcome.Done, rig.Uninstall().Outcome);

        Assert.Equal("~ 256COLOR WIN7RTM", Flags(game));
    }

    [Fact]
    public void A_record_of_a_game_at_the_top_of_a_drive_is_believed()
    {
        // --game-dir E:\ is allowed. Trimming the separator off "E:\" gives "E:", and "E:" + "swkotor.exe" is
        // "E:swkotor.exe" (relative to that drive's current folder), never E:\swkotor.exe: every record with a
        // registry change was called damaged (final M5e differential F2). The same holds for "/" on this disk.
        var game = FakeGame.Create(new FakeGameOptions { CompatibilityFlags = "~ WINXPSP3" });
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        var top = OperatingSystem.IsWindows() ? @"E:\" : "/";
        var exe = game.Files.Path.Combine(top, "swkotor.exe");
        var journal = rig.Journals.Read(game.GameFolder)!;
        var moved = journal with
        {
            GamePath = top,
            Ops = [.. journal.Ops.Select(o => o.Kind is OpKind.RegistryToken or OpKind.RegistryTokenRemoved ? o with { Target = exe } : o)],
        };

        rig.Journals.Write(moved);

        Assert.Equal(exe, rig.Journals.Read(top)!.Ops.First(o => o.Kind == OpKind.RegistryTokenRemoved).Target);
    }

    [Fact]
    public void A_mode_for_all_users_is_only_warned_about_and_never_written()
    {
        var game = FakeGame.Create();
        game.Registry.Machine[Layers + "|" + game.InGame("swkotor.exe")] = "~ WINXPSP3";
        var rig = game.Rig();

        var plan = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t");

        Assert.Contains(plan.Notes, n => n.Contains("WINXPSP3", StringComparison.Ordinal) && n.Contains("all users", StringComparison.Ordinal));
        Assert.DoesNotContain(plan.Journal!.Ops, o => o.Kind == OpKind.RegistryTokenRemoved);
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(plan).Outcome);
        Assert.Equal("~ WINXPSP3", game.Registry.Machine.Values.Single());
    }

    [Theory]
    [InlineData("~ 640X480", CheckStatus.Warn)]
    [InlineData("~ 256COLOR", CheckStatus.Warn)]
    [InlineData("~ 16BITCOLOR HIGHDPIAWARE", CheckStatus.Warn)]
    [InlineData("~ RUNASADMIN DISABLETHEMES", CheckStatus.Pass)]
    public void Doctor_sees_reduced_colour_and_640x480_modes_and_says_install_takes_them_off(string flags, CheckStatus expected)
    {
        var game = FakeGame.Create(new FakeGameOptions { CompatibilityFlags = flags });

        var result = new CompatibilityModeCheck(game.Registry, game.Profiles).Run(game.Rig().Inspector.Inspect(null));

        Assert.Equal(expected, result.Status);
        if (expected == CheckStatus.Warn)
        {
            Assert.Contains("relight install", result.Advice, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("RUNASADMIN", null, null)]          // not a compatibility mode
    [InlineData(null, "~ HIGHDPIAWARE", null)]      // the word is not in the value it was taken from
    [InlineData(null, null, "~ WINXPSP3")]          // the word is still in the value Relight left
    [InlineData(null, "~ WINXPSP3\nRUNASADMIN", null)] // a line break
    public void A_record_of_a_removed_mode_that_does_not_add_up_is_not_believed(string? key, string? before, string? after)
    {
        var game = FakeGame.Create(new FakeGameOptions { CompatibilityFlags = "~ WINXPSP3" });
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        var path = game.Files.AllFiles.Single(f => f.EndsWith("journal.json", StringComparison.Ordinal));
        var json = JsonNode.Parse(game.Files.File.ReadAllText(path))!;
        var op = json["ops"]!.AsArray().Select(o => o!.AsObject()).Single(o => (string?)o["kind"] == "RegistryTokenRemoved");
        if (key is not null)
        {
            op["key"] = key;
        }

        if (before is not null)
        {
            op["before"] = before;
        }

        if (after is not null)
        {
            op["after"] = after;
        }

        game.Files.File.WriteAllText(path, json.ToJsonString());

        Assert.Throws<InvalidDataException>(() => rig.Journals.Read(game.GameFolder));
    }
}
