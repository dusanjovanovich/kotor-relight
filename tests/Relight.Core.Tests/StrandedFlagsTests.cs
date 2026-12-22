using Relight.Core.Changes;
using Relight.TestKit;

namespace Relight.Core.Tests;

/// <summary>
/// 'uninstall --forget-record' and the compatibility flags an unreadable record still names (PR #13 note b): only the
/// high-DPI flag of this game's exe, in this game folder by another name or in a folder that is gone (a junction
/// deleted since), and only where the value holds exactly what that install left. The record is not believed, so a
/// crafted one changes nothing that is not Relight's and writes none of its own text (safety review of M13, part D).
/// </summary>
public class StrandedFlagsTests
{
    private const string Layers = GameFiles.LayersKey;

    /// <summary>
    /// An installed game whose record is then rewritten as text (as an edit would), with the given registry changes in
    /// it instead of its own and a file change naming something not Relight's: unreadable, but its text parses.
    /// </summary>
    private static (FakeGame Game, Rig Rig) WithUnreadableRecord(params JournalOp[] flags) => WithUnreadableRecord(null, flags);

    private static (FakeGame Game, Rig Rig) WithUnreadableRecord(Action<FakeGame>? before, params JournalOp[] flags)
    {
        var game = FakeGame.Create();
        before?.Invoke(game);
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        var journal = rig.Journals.Read(game.GameFolder)!;
        var edited = journal with { Ops = [.. journal.Ops.Where(o => o.Kind is not (OpKind.RegistryToken or OpKind.RegistryTokenRemoved)), .. flags, new JournalOp(OpKind.File, "notepad.exe", null, new string('A', 64))] };
        WriteRecord(game, rig, edited);
        Assert.Throws<InvalidDataException>(() => rig.Journals.Read(game.GameFolder));
        return (game, rig);
    }

    private static void WriteRecord(FakeGame game, Rig rig, Journal journal) =>
        game.Files.File.WriteAllText(game.Files.Path.Combine(rig.Journals.FolderFor(game.GameFolder), "journal.json"), System.Text.Json.JsonSerializer.Serialize(journal, JournalJsonContext.Default.Journal));

    private static (RemovalPlan Plan, ChangeResult Result) ForgetRecord(Rig rig)
    {
        var plan = rig.Removal.Plan(rig.Inspector.Inspect(null), new RemovalOptions(false, ForgetRecord: true), "t");
        Assert.Empty(plan.Refusals);
        rig.Journals.SetAside(plan.GamePath!, "stamp");
        return (plan, rig.Engine.Remove(plan.Journal!, false));
    }

    private static JournalOp Flag(string target, string? before = null, string after = "~ HIGHDPIAWARE") => new(OpKind.RegistryToken, target, before, after, Key: GameFiles.DpiToken);

    [Fact]
    public void A_flag_of_a_folder_that_is_gone_holding_exactly_what_was_left_is_taken_off_and_the_plan_names_it()
    {
        var game = FakeGame.Create();
        var gone = game.Files.Path.Combine(game.Root, "Games", "swkotor", "swkotor.exe");
        var (installed, rig) = WithUnreadableRecord(Flag(gone));
        installed.Registry.Set(Layers, gone, "~ HIGHDPIAWARE");

        var (plan, result) = ForgetRecord(rig);

        Assert.Equal(ChangeOutcome.Done, result.Outcome);
        Assert.Null(installed.Registry.ReadString(Layers, gone));
        Assert.Contains(plan.Notes, n => n == $"The per-user compatibility flag HIGHDPIAWARE that the record names for {gone} holds exactly what the install left there, so it is taken off.");
    }

    /// <summary>
    /// A network path in a record that is not believed is never looked at: asking whether \\host\share exists opens a
    /// connection (and may send the user's credentials), and its value is never taken off (safety review, 2026-12-19).
    /// </summary>
    [Theory]
    [InlineData("//host/share/swkotor.exe")]
    [InlineData(@"\\host\share\swkotor.exe")]
    [InlineData(@"\\?\UNC\host\share\swkotor.exe")]
    [InlineData(@"\??\UNC\host\share\swkotor.exe")]
    public void A_flag_of_a_network_path_is_never_touched_nor_named(string remote)
    {
        var (game, rig) = WithUnreadableRecord(Flag(remote));
        game.Registry.Set(Layers, remote, "~ HIGHDPIAWARE");

        var (plan, result) = ForgetRecord(rig);

        Assert.Equal(ChangeOutcome.Done, result.Outcome);
        Assert.Equal("~ HIGHDPIAWARE", game.Registry.ReadString(Layers, remote));
        Assert.DoesNotContain(plan.Notes, n => n.Contains("host", StringComparison.Ordinal));
    }

    [Fact]
    public void A_flag_of_another_copy_of_the_game_that_exists_is_never_touched_nor_named()
    {
        var other = FakeGame.Create().Files.Path.Combine(FakeGame.Create().Root, "GOG Games", "KotOR", "swkotor.exe");
        var (game, rig) = WithUnreadableRecord(g => g.Files.AddFile(other, new System.IO.Abstractions.TestingHelpers.MockFileData("another copy's exe")), Flag(other));
        game.Registry.Set(Layers, other, "~ HIGHDPIAWARE");

        var (plan, result) = ForgetRecord(rig);

        Assert.Equal(ChangeOutcome.Done, result.Outcome);
        Assert.Equal("~ HIGHDPIAWARE", game.Registry.ReadString(Layers, other));
        Assert.DoesNotContain(plan.Notes, n => n.Contains(other, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(null, "swkotor.exe")]           // not a full path
    [InlineData("Gone", "notepad.exe")]         // not the game's exe
    [InlineData("Gone\u001b[2J", "swkotor.exe")] // a control character: never printed, never used
    public void A_target_that_is_not_the_games_exe_by_a_full_plain_path_is_ignored(string? folder, string file)
    {
        var paths = FakeGame.Create();
        var target = folder is null ? file : paths.Files.Path.Combine(paths.Root, folder, file);
        var (game, rig) = WithUnreadableRecord(Flag(target));
        game.Registry.Set(Layers, target, "~ HIGHDPIAWARE");

        var (plan, result) = ForgetRecord(rig);

        Assert.Equal(ChangeOutcome.Done, result.Outcome);
        Assert.Equal("~ HIGHDPIAWARE", game.Registry.ReadString(Layers, target));
        Assert.DoesNotContain(plan.Notes, n => n.Contains("that the record names for", StringComparison.Ordinal));
    }

    [Fact]
    public void The_records_before_is_never_written_back()
    {
        // Install never records a Before like this beside "~ HIGHDPIAWARE"; an edited record could, to make the game ask
        // for administrator rights at every start.
        var game = FakeGame.Create();
        var gone = game.Files.Path.Combine(game.Root, "Games", "swkotor", "swkotor.exe");
        var (installed, rig) = WithUnreadableRecord(Flag(gone, before: "RUNASADMIN"));
        installed.Registry.Set(Layers, gone, "~ HIGHDPIAWARE");

        var (_, result) = ForgetRecord(rig);

        Assert.Equal(ChangeOutcome.Done, result.Outcome);
        Assert.Null(installed.Registry.ReadString(Layers, gone));
        Assert.DoesNotContain(installed.Registry.All.Values, v => v.Contains("RUNASADMIN", StringComparison.Ordinal));
    }

    [Fact]
    public void A_record_about_another_game_folder_names_nothing()
    {
        var game = FakeGame.Create();
        var gone = game.Files.Path.Combine(game.Root, "Games", "swkotor", "swkotor.exe");
        var (installed, rig) = WithUnreadableRecord(Flag(gone));
        installed.Registry.Set(Layers, gone, "~ HIGHDPIAWARE");
        var path = installed.Files.Path.Combine(rig.Journals.FolderFor(installed.GameFolder), "journal.json");
        var journal = System.Text.Json.JsonSerializer.Deserialize(installed.Files.File.ReadAllText(path), JournalJsonContext.Default.Journal)!;
        WriteRecord(installed, rig, journal with { GamePath = installed.Files.Path.Combine(installed.Root, "Elsewhere") });

        var (_, result) = ForgetRecord(rig);

        Assert.Equal(ChangeOutcome.Done, result.Outcome);
        Assert.Equal("~ HIGHDPIAWARE", installed.Registry.ReadString(Layers, gone));
    }
}
