using Relight.Core.Changes;
using Relight.TestKit;

namespace Relight.Core.Tests;

/// <summary>
/// One folder with two names (H-C36, junction): a junction left after Steam was moved, or a link, makes the same game
/// folder reachable by a second path. It must be one game, with one record in Relight's data, whichever name is used.
/// The in-memory disk holds no links, so the second name is a copy of what the junction shows, and
/// <see cref="FakeFolderIdentity"/> says which folder it is (on Windows, Windows does: RealLinkTests).
/// </summary>
public class JunctionTests
{
    /// <summary>A second Steam library at <c>D/SteamLibrary</c> holding what a junction to the first would show, listed by Steam.</summary>
    private static string SecondName(FakeGame game)
    {
        var second = game.Files.Path.Combine(game.Root, "D", "SteamLibrary");
        game.Files.AddFile(game.Files.Path.Combine(second, "steamapps", "appmanifest_32370.acf"), new("\"AppState\"\n{\n\t\"installdir\"\t\t\"swkotor\"\n}\n"));
        game.Files.AddFile(game.Files.Path.Combine(second, "steamapps", "common", "swkotor", "swkotor.exe"), new("the same exe, through the junction"));
        static string Escape(string path) => path.Replace("\\", "\\\\", StringComparison.Ordinal);
        game.Files.File.WriteAllText(
            game.Files.Path.Combine(game.SteamRoot, "steamapps", "libraryfolders.vdf"),
            "\"libraryfolders\"\n{\n\t\"0\"\n\t{\n\t\t\"path\"\t\t\"" + Escape(game.SteamRoot) + "\"\n\t}\n\t\"1\"\n\t{\n\t\t\"path\"\t\t\"" + Escape(second) + "\"\n\t}\n}\n");
        return second;
    }

    [Fact]
    public void A_library_that_is_a_junction_to_another_is_not_a_second_copy_of_the_game()
    {
        var game = FakeGame.Create();
        var junction = SecondName(game);
        game.Folders.Links[junction] = game.SteamRoot;

        var location = game.Rig().Inspector.Inspect(null).Location;

        Assert.True(location.Found);
        Assert.False(location.Ambiguous);
        Assert.Equal(game.GameFolder, location.Path);
    }

    [Fact]
    public void Two_real_copies_in_two_libraries_are_still_ambiguous_and_so_is_a_pc_that_cannot_tell()
    {
        var copies = FakeGame.Create();
        SecondName(copies);
        Assert.True(copies.Rig().Inspector.Inspect(null).Location.Ambiguous);

        var cannotTell = FakeGame.Create();
        cannotTell.Folders.Links[SecondName(cannotTell)] = cannotTell.SteamRoot;
        cannotTell.Folders.Off = true;
        Assert.True(cannotTell.Rig().Inspector.Inspect(null).Location.Ambiguous);
    }

    [Fact]
    public void One_game_folder_reached_by_two_names_has_one_record_and_it_reads_back_from_either()
    {
        var game = FakeGame.Create(new FakeGameOptions { CompatibilityFlags = "~ WINXPSP3" });
        var junction = game.Files.Path.Combine(game.Root, "Games", "swkotor");
        game.Folders.Links[junction] = game.GameFolder;
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);

        Assert.Equal(rig.Journals.FolderFor(game.GameFolder), rig.Journals.FolderFor(junction));
        var journal = rig.Journals.Read(junction);
        Assert.NotNull(journal);
        // Used from here on under the name it was read by: every later step uses the record folder just checked.
        Assert.Equal(junction, journal.GamePath);
        Assert.Equal(game.GameFolder, rig.Journals.Read(game.GameFolder)!.GamePath);
        // The compatibility-flags change names the exe by the path of the install; read through the junction it is
        // still the game's own exe, not damage.
        Assert.Contains(journal.Ops, o => o.Kind is OpKind.RegistryToken or OpKind.RegistryTokenRemoved);
    }

    [Fact]
    public void A_record_an_earlier_relight_made_under_the_junction_name_stays_the_one_used()
    {
        // Before 1.1.0 each name had its own record. One made through the junction is where that Relight put it; it is
        // found there again, never set aside for a new, empty one under the final path.
        var game = FakeGame.Create();
        var junction = game.Files.Path.Combine(game.Root, "Games", "swkotor");
        game.Folders.Off = true;   // as Relight 1.0 saw it: names only
        var rig = game.Rig();
        var earlier = rig.Journals.FolderFor(junction);
        game.Files.AddFile(game.Files.Path.Combine(earlier, "journal.json"), new("{}"));   // its record (only its presence counts here)

        game.Folders.Off = false;
        game.Folders.Links[junction] = game.GameFolder;

        Assert.Equal(earlier, rig.Journals.FolderFor(junction));
        Assert.NotEqual(earlier, rig.Journals.FolderFor(game.GameFolder));
    }

    [Fact]
    public void An_empty_folder_left_under_the_junction_name_does_not_hide_the_record()
    {
        var game = FakeGame.Create();
        var junction = game.Files.Path.Combine(game.Root, "Games", "swkotor");
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        game.Folders.Off = true;
        game.Files.AddDirectory(rig.Journals.FolderFor(junction));   // a leftover, holding nothing
        game.Folders.Off = false;
        game.Folders.Links[junction] = game.GameFolder;

        Assert.Equal(rig.Journals.FolderFor(game.GameFolder), rig.Journals.FolderFor(junction));
        Assert.NotNull(rig.Journals.Read(junction));
    }

    [Fact]
    public void Two_records_for_one_folder_are_refused_not_one_picked()
    {
        var game = FakeGame.Create();
        var junction = game.Files.Path.Combine(game.Root, "Games", "swkotor");
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        var record = game.Files.File.ReadAllText(game.Files.Path.Combine(rig.Journals.FolderFor(game.GameFolder), "journal.json"));
        game.Folders.Off = true;   // a second record, as an earlier Relight made one through the junction name
        game.Files.AddFile(game.Files.Path.Combine(rig.Journals.FolderFor(junction), "journal.json"), new(record));
        game.Folders.Off = false;
        game.Folders.Links[junction] = game.GameFolder;

        var refused = Assert.Throws<InvalidDataException>(() => rig.Journals.Read(junction));
        Assert.Contains("two records", refused.Message, StringComparison.Ordinal);

        // --forget-record sets both aside: neither becomes the live record afterwards.
        Assert.NotNull(rig.Journals.SetAside(junction, "20261216-120000"));
        Assert.Null(rig.Journals.Read(junction));
        Assert.Null(rig.Journals.Read(game.GameFolder));
        game.Folders.Off = true;
        Assert.Single(game.Files.Directory.GetFiles(rig.Journals.FolderFor(junction), "journal.set-aside-*.json"));
    }

    [Fact]
    public void A_new_record_goes_under_the_final_path_even_beside_saves_copies_left_under_the_junction_name()
    {
        // 1.0 installed and uninstalled through the junction: its copy of the saves stays in that name's folder. A new
        // install through the junction must not put its record there, where the other name would not find it.
        var game = FakeGame.Create();
        var junction = game.Files.Path.Combine(game.Root, "Games", "swkotor");
        var rig = game.Rig();
        game.Folders.Off = true;
        var earlier = rig.Journals.FolderFor(junction);
        game.Files.AddFile(game.Files.Path.Combine(earlier, "backups", "saves", "000001 - Game1", "SAVEGAME.sav"), new("a copy"));
        game.Folders.Off = false;
        game.Folders.Links[junction] = game.GameFolder;

        Assert.Equal(rig.Journals.FolderFor(game.GameFolder), rig.Journals.FolderFor(junction));
        Assert.True(game.Files.File.Exists(game.Files.Path.Combine(earlier, "backups", "saves", "000001 - Game1", "SAVEGAME.sav")));
    }

    [Theory]
    [InlineData("another real folder")]
    [InlineData("another exe through the junction")]
    public void A_compatibility_step_naming_anything_but_the_games_exe_is_still_refused(string which)
    {
        var game = FakeGame.Create(new FakeGameOptions { CompatibilityFlags = "~ WINXPSP3" });
        var junction = game.Files.Path.Combine(game.Root, "Games", "swkotor");
        game.Folders.Links[junction] = game.GameFolder;
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        var other = game.Files.Path.Combine(game.Root, "Other", "swkotor");
        game.Files.AddFile(game.Files.Path.Combine(other, "swkotor.exe"), new("another copy"));
        var target = which == "another real folder" ? game.Files.Path.Combine(other, "swkotor.exe") : game.Files.Path.Combine(junction, "other.exe");
        var journal = rig.Journals.Read(game.GameFolder)!;
        var edited = journal with { Ops = [.. journal.Ops.Select(o => o.Kind is OpKind.RegistryToken or OpKind.RegistryTokenRemoved ? o with { Target = target } : o)] };

        Assert.Throws<InvalidDataException>(() => rig.Journals.Write(edited));
    }

    [Fact]
    public void A_record_about_another_folder_is_still_refused()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        var other = game.Files.Path.Combine(game.Root, "Other", "swkotor");
        game.Files.AddDirectory(other);
        // The record is copied to where the other folder's record would be: it names the game folder, not this one.
        game.Folders.Off = true;
        var copy = game.Files.Path.Combine(rig.Journals.FolderFor(other), "journal.json");
        game.Files.AddFile(copy, new(game.Files.File.ReadAllText(game.Files.Path.Combine(rig.Journals.FolderFor(game.GameFolder), "journal.json"))));
        game.Folders.Off = false;

        Assert.Throws<InvalidDataException>(() => rig.Journals.Read(other));
    }

    [Fact]
    public void A_folder_whose_final_path_cannot_be_told_keeps_the_record_of_its_name()
    {
        var game = FakeGame.Create();
        var junction = game.Files.Path.Combine(game.Root, "Games", "swkotor");
        game.Folders.Links[junction] = game.GameFolder;
        var rig = game.Rig();
        var shared = rig.Journals.FolderFor(junction);

        game.Folders.CannotTell.Add(junction);

        Assert.NotEqual(shared, rig.Journals.FolderFor(junction));
        Assert.Equal(shared, rig.Journals.FolderFor(game.GameFolder));
    }
    [Theory]
    [InlineData(null)]            // only the high-DPI word was added
    [InlineData("~ WINXPSP3")]    // a mode was taken off too
    public void A_reinstall_under_the_final_name_keeps_the_compatibility_changes_made_through_the_junction_and_uninstall_puts_both_values_back(string? before)
    {
        // Safety review M11, finding 1: Windows keeps the compatibility flags per path, so the junction's name (A) and the
        // final name (B) are two values. Relight installed through A; a reinstall under B must not drop A's changes
        // from the record, or uninstall could never put A back.
        var (game, rig, a, b) = InstalledThroughJunction(before);

        var plan = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t");
        Assert.Empty(plan.Refusals);
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(plan).Outcome);
        Assert.Equal("~ HIGHDPIAWARE", game.Registry.ReadString(GameFiles.LayersKey, b));   // B gets its own, recorded change
        var result = rig.Uninstall();

        Assert.Equal(ChangeOutcome.Done, result.Outcome);
        Assert.Equal(before, game.Registry.ReadString(GameFiles.LayersKey, a));   // the mode back on the value it was taken from, the word gone
        Assert.Null(game.Registry.ReadString(GameFiles.LayersKey, b));            // B as it was: never set
        Assert.Equal(before is null ? [] : [GameFiles.LayersKey + "|" + a + "=" + before], Layers(game));   // nothing else written anywhere
    }

    [Fact]
    public void A_reinstall_under_the_final_name_drops_a_junction_change_the_player_undid_and_leaves_that_value_alone()
    {
        // Judged at the value it names: the player took Relight's word off A's value and chose another setting. Nothing of
        // Relight's is left there, so nothing is kept for it, and neither the reinstall nor uninstall writes to A again.
        var (game, rig, a, b) = InstalledThroughJunction(null);
        game.Registry.Set(GameFiles.LayersKey, a, "~ RUNASADMIN");

        var plan = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t");
        Assert.DoesNotContain(plan.Journal!.Ops, o => o.Target == a);
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(plan).Outcome);
        var result = rig.Uninstall();

        Assert.Equal(ChangeOutcome.Done, result.Outcome);
        Assert.Equal([GameFiles.LayersKey + "|" + a + "=~ RUNASADMIN"], Layers(game));
        Assert.Null(game.Registry.ReadString(GameFiles.LayersKey, b));
    }

    [Fact]
    public void Uninstall_judges_a_windows_version_chosen_since_at_the_value_it_was_chosen_in()
    {
        // Safety review M11 (finding 1 of the second read): a mode Relight took off B is Relight's at B only. WIN7RTM taken
        // off B, then chosen by the player for A: at A it is the player's choice, so WINXPSP3 is not put back beside it
        // (two Windows versions at once contradict each other; safety L1).
        var (game, rig, a, b) = InstalledThroughJunction("~ WINXPSP3");
        game.Registry.Set(GameFiles.LayersKey, b, "~ WIN7RTM");
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        Assert.Equal("~ HIGHDPIAWARE", game.Registry.ReadString(GameFiles.LayersKey, b));
        game.Registry.Set(GameFiles.LayersKey, a, "~ HIGHDPIAWARE WIN7RTM");

        var result = rig.Uninstall();

        Assert.Equal(ChangeOutcome.Done, result.Outcome);
        Assert.Equal("~ WIN7RTM", game.Registry.ReadString(GameFiles.LayersKey, a));
        Assert.Equal("~ WIN7RTM", game.Registry.ReadString(GameFiles.LayersKey, b));   // B's own mode back where it was taken from
        Assert.Single(result.Done, d => d == "Left the compatibility mode WINXPSP3 off: WIN7RTM was chosen for the game since install, and two Windows versions at once contradict each other");
    }

    [Fact]
    public void A_reinstall_under_the_final_name_keeps_a_junction_mode_still_off_when_the_player_took_the_word_off_there()
    {
        // The two steps at A are judged one by one: the high-DPI word the player took off A is dropped, the mode still off
        // A is kept, so uninstall puts the mode back on A and adds nothing.
        var (game, rig, a, _) = InstalledThroughJunction("~ WINXPSP3");
        game.Registry.Set(GameFiles.LayersKey, a, "~ RUNASADMIN");

        var plan = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t");
        Assert.Equal([OpKind.RegistryTokenRemoved], plan.Journal!.Ops.Where(o => o.Target == a).Select(o => o.Kind));
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(plan).Outcome);
        Assert.Equal(ChangeOutcome.Done, rig.Uninstall().Outcome);

        Assert.Equal(["RUNASADMIN", "WINXPSP3", "~"], game.Registry.ReadString(GameFiles.LayersKey, a)!.Split(' ').Order(StringComparer.Ordinal));
        Assert.Equal([GameFiles.LayersKey + "|" + a + "=" + game.Registry.ReadString(GameFiles.LayersKey, a)], Layers(game));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("~ WINXPSP3")]
    public void A_record_with_changes_at_both_names_reinstalls_with_nothing_more_to_do_there_and_uninstalls_both(string? before)
    {
        // After the reinstall under the final name the record holds steps at both values; one more install keeps them all,
        // each already done, and uninstall still puts both values back.
        var (game, rig, a, b) = InstalledThroughJunction(before);
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        var recorded = rig.Journals.Read(game.GameFolder)!.Ops.Where(o => o.Kind is OpKind.RegistryToken or OpKind.RegistryTokenRemoved).ToList();
        Assert.Contains(recorded, o => o.Target == a);
        Assert.Contains(recorded, o => o.Target == b);

        var plan = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t");
        Assert.True(plan.NothingToDo);
        Assert.Equal(recorded, plan.Journal!.Ops.Where(o => o.Kind is OpKind.RegistryToken or OpKind.RegistryTokenRemoved));
        Assert.Equal(ChangeOutcome.Done, rig.Uninstall().Outcome);

        Assert.Equal(before is null ? [] : [GameFiles.LayersKey + "|" + a + "=" + before], Layers(game));
    }

    /// <summary>
    /// An install made through the junction (name A) as Windows would see it: the record names A's exe, A's value holds
    /// what the install wrote, and the final name's value (B) was never set. Simulated by moving the record's steps and
    /// the value, as the in-memory disk holds no links.
    /// </summary>
    private static (FakeGame Game, Rig Rig, string A, string B) InstalledThroughJunction(string? before)
    {
        var game = FakeGame.Create(new FakeGameOptions { CompatibilityFlags = before });
        var junction = game.Files.Path.Combine(game.Root, "Games", "swkotor");
        game.Folders.Links[junction] = game.GameFolder;
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        var a = game.Files.Path.Combine(junction, "swkotor.exe");
        var b = game.InGame("swkotor.exe");
        var journal = rig.Journals.Read(game.GameFolder)!;
        rig.Journals.Write(journal with { Ops = [.. journal.Ops.Select(o => o.Kind is OpKind.RegistryToken or OpKind.RegistryTokenRemoved ? o with { Target = a } : o)] });
        game.Registry.Set(GameFiles.LayersKey, a, game.Registry.ReadString(GameFiles.LayersKey, b)!);
        game.Registry.DeleteValue(GameFiles.LayersKey, b);
        return (game, rig, a, b);
    }

    private static IEnumerable<string> Layers(FakeGame game) =>
        game.Registry.All.Where(v => v.Key.StartsWith(GameFiles.LayersKey + "|", StringComparison.OrdinalIgnoreCase)).Select(v => v.Key + "=" + v.Value);
}
