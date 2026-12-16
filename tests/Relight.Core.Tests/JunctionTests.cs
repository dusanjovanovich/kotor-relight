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
}
