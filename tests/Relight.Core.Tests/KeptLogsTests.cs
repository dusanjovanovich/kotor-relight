using System.IO.Abstractions.TestingHelpers;
using Relight.Core.Changes;
using Relight.TestKit;

namespace Relight.Core.Tests;

/// <summary>
/// M13 LOG-KEEP (design review finding 4): a removal, and the crash guard's reset, keep the game's logs in Relight's data
/// folder (games\&lt;id&gt;\kept-logs\&lt;UTC time&gt;) instead of deleting them, so the log of a start that went wrong
/// outlives the uninstall that follows it (2026-12-17, the black first start: its graphics fix log was lost only to the
/// uninstall). Only what removal deleted before is kept; a link is deleted as a link and never read; a copy that fails
/// falls back to the delete and never leaves the removal unfinished; a purge keeps nothing.
/// </summary>
public class KeptLogsTests
{
    private const string Log = "relight-loader 12\r\napplying t=40\r\ngate reached\r\nk1dc loaded\r\n";
    private const string Previous = "the log kept at the last reset of the crash guard\r\n";
    private const string Previous2 = "the log kept at the reset before that\r\n";
    private const string Died = "the log of a start that died, kept by loader 13\r\n";
    private const string FixLog = "K1DriverCompat: hooks installed=28/28\n";

    private static readonly DateTimeOffset Now = new(2026, 12, 17, 14, 26, 20, TimeSpan.Zero);

    private static (FakeGame Game, Rig Rig) Installed()
    {
        var game = FakeGame.Create();
        game.Clock = new FixedClock(Now);
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        return (game, rig);
    }

    private static void Played(FakeGame game)
    {
        game.Add("relight/relight.log", Log);
        game.Add("relight/relight.previous.log", Previous);
        game.Add("relight/relight.previous2.log", Previous2);
        game.Add("relight/relight.died.log", Died);
        game.Add("logs/K1DriverCompat.log", FixLog);
    }

    private static string KeptLogs(FakeGame game) => game.Rig().Journals.KeptLogsFolder(game.GameFolder);

    private static List<string> Sets(FakeGame game) =>
        game.Files.Directory.Exists(KeptLogs(game)) ? [.. game.Files.Directory.EnumerateDirectories(KeptLogs(game)).Select(d => game.Files.Path.GetFileName(d)).Order(StringComparer.Ordinal)] : [];

    private static string Kept(FakeGame game, string set, string name) => game.Files.File.ReadAllText(game.Files.Path.Combine(KeptLogs(game), set, name));

    [Fact]
    public void A_plain_uninstall_keeps_the_games_logs_in_the_data_folder_and_leaves_the_game_folder_as_it_was()
    {
        var game = FakeGame.Create();
        game.Clock = new FixedClock(Now);
        var before = game.Snapshot();
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        Played(game);

        var result = rig.Uninstall();

        Assert.Equal(ChangeOutcome.Done, result.Outcome);
        Assert.Empty(result.Problems);
        Assert.Equal(before, game.Snapshot()); // the logs are gone from the game folder, and with them relight\ and logs\
        Assert.Equal(["20261217-142620"], Sets(game));
        Assert.Equal(Log, Kept(game, "20261217-142620", "relight.log"));
        Assert.Equal(Previous, Kept(game, "20261217-142620", "relight.previous.log"));
        Assert.Equal(Previous2, Kept(game, "20261217-142620", "relight.previous2.log"));
        Assert.Equal(Died, Kept(game, "20261217-142620", "relight.died.log"));
        Assert.Equal(FixLog, Kept(game, "20261217-142620", "K1DriverCompat.log"));
        Assert.Contains(result.Done, d => d.StartsWith(@"Kept relight\relight.log in Relight's data folder (", StringComparison.Ordinal) && d.Contains("kept-logs", StringComparison.Ordinal));
        Assert.Contains(result.Done, d => d.StartsWith(@"Kept logs\K1DriverCompat.log in Relight's data folder (", StringComparison.Ordinal));
        Assert.Null(rig.Journals.Read(game.GameFolder));
    }

    [Fact]
    public void The_plan_says_where_the_logs_are_kept_and_a_purge_says_it_removes_them()
    {
        var (game, rig) = Installed();

        var plain = rig.Removal.Plan(rig.Inspector.Inspect(null), new RemovalOptions(false), "t");
        var purge = rig.Removal.Plan(rig.Inspector.Inspect(null), new RemovalOptions(false, Purge: true), "t");

        Assert.Contains(plain.Steps, s => s.Text.StartsWith("Keep the game's logs of its last starts in Relight's data folder (" + KeptLogs(game) + "; the newest 3 sets stay, older ones are deleted)", StringComparison.Ordinal));
        Assert.Contains(purge.Steps, s => s.Text == "Remove the log and settings files that were written while the game ran");
        Assert.DoesNotContain(purge.Steps, s => s.Text.Contains("kept-logs", StringComparison.Ordinal));
    }

    [Fact]
    public void A_log_that_was_there_before_install_is_neither_kept_nor_deleted()
    {
        var game = FakeGame.Create();
        game.Clock = new FixedClock(Now);
        game.Add("logs/K1DriverCompat.log", "the player's own earlier log");
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        game.Add("relight/relight.log", Log);

        Assert.Equal(ChangeOutcome.Done, rig.Uninstall().Outcome);

        Assert.Equal("the player's own earlier log", game.Files.File.ReadAllText(game.InGame("logs/K1DriverCompat.log")));
        Assert.False(game.Files.File.Exists(game.Files.Path.Combine(KeptLogs(game), "20261217-142620", "K1DriverCompat.log")));
        Assert.Equal(Log, Kept(game, "20261217-142620", "relight.log"));
    }

    [Fact]
    public void A_purge_keeps_nothing()
    {
        var (game, rig) = Installed();
        Played(game);
        var plan = rig.Removal.Plan(rig.Inspector.Inspect(null), new RemovalOptions(false, Purge: true), "t");

        var result = rig.Engine.Purge(game.GameFolder, deleteSavesBackup: true, rig.Engine.Remove(plan.Journal!, false, keepLogs: false));

        Assert.Equal(ChangeOutcome.Done, result.Outcome);
        Assert.Empty(Sets(game));
        Assert.False(game.Files.Directory.Exists(rig.Journals.FolderFor(game.GameFolder)));
        Assert.Contains(result.Done, d => d == @"Removed relight\relight.log (written while the game ran)");
        Assert.False(game.Files.File.Exists(game.InGame("relight/relight.log")));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_purge_after_a_plain_uninstall_removes_the_kept_logs(bool deleteSavesBackup)
    {
        var (game, rig) = Installed();
        game.Add("saves/000001 - Game1/savenfo.res", "a save");
        Played(game);
        Assert.Equal(ChangeOutcome.Done, rig.Uninstall().Outcome);
        Assert.Single(Sets(game));

        Assert.Equal(ChangeOutcome.Done, rig.Engine.Purge(game.GameFolder, deleteSavesBackup).Outcome);

        Assert.False(game.Files.Directory.Exists(KeptLogs(game)));
    }

    [Fact]
    public void The_set_just_made_is_never_pruned_whatever_the_names_of_the_others()
    {
        // Safety review of M13, finding 1: three sets named later than the clock (it was a year ahead) sorted after the
        // new one, which was then deleted at once, after its logs had left the game folder.
        var (game, rig) = Installed();
        foreach (var later in new[] { "20271201-100000", "20271201-100000-2", "20271201-100000-10" })
        {
            game.Files.AddFile(game.Files.Path.Combine(KeptLogs(game), later, "relight.log"), new MockFileData(later));
        }

        game.Add("relight/relight.log", Log);

        var result = rig.Uninstall();

        Assert.Equal(ChangeOutcome.Done, result.Outcome);
        Assert.Equal(["20261217-142620", "20271201-100000-10", "20271201-100000-2"], Sets(game)); // "-10" is newer than "-2"
        var line = Assert.Single(result.Done, d => d.StartsWith(@"Kept relight\relight.log", StringComparison.Ordinal));
        var path = line[(line.IndexOf('(', StringComparison.Ordinal) + 1)..line.LastIndexOf(')')];
        Assert.Equal(Log, game.Files.File.ReadAllText(path));
    }

    [Fact]
    public void An_older_set_that_is_a_link_is_pruned_as_a_link_and_a_name_taken_by_a_link_is_never_used()
    {
        var (game, _) = Installed();
        var old = game.Files.Path.Combine(KeptLogs(game), "20261201-100000");
        var taken = game.Files.Path.Combine(KeptLogs(game), "20261217-142620");
        game.Files.AddFile(game.Files.Path.Combine(old, "holiday.jpg"), new MockFileData("the target's own file"));
        game.Files.AddFile(game.Files.Path.Combine(taken, "notes.txt"), new MockFileData("another target's own file"));
        foreach (var name in new[] { "20261210-100000", "20261211-100000" })
        {
            game.Files.AddDirectory(game.Files.Path.Combine(KeptLogs(game), name));
        }

        game.Add("relight/relight.log", Log);
        var faults = new Faults();
        faults.Links.Add(old);
        faults.Links.Add(taken);
        var rig = game.Rig(faults);

        Assert.Equal(ChangeOutcome.Done, rig.Engine.Remove(rig.Journals.Read(game.GameFolder)!, false, keepLogs: true).Outcome);

        Assert.Empty(faults.ThroughLinks);
        Assert.Contains(faults.Seen, s => s.Contains("delete link " + old, StringComparison.Ordinal));
        Assert.Equal(Log, Kept(game, "20261217-142620-2", "relight.log"));
        Assert.Equal(["20261211-100000", "20261217-142620", "20261217-142620-2"], Sets(game));
    }

    [Fact]
    public void A_source_that_cannot_be_deleted_leaves_the_removal_unfinished_and_its_checked_copy_in_place()
    {
        // Safety review of M13, finding 2: the delete of the source sat inside the copy's try, so a scanner holding the
        // log threw the good copy away and said the keep had failed.
        using var noPauses = AtomicFile.WithoutRetryPauses();
        var (game, _) = Installed();
        game.Add("relight/relight.log", Log);
        var source = game.InGame("relight/relight.log");
        var faults = new Faults { Mode = FaultMode.IOError };
        faults.Watcher = (number, text) =>
        {
            if (faults.At is null && text == $"{number} delete {source}")
            {
                faults.At = number;
            }
        };
        var rig = game.Rig(faults);

        var result = rig.Engine.Remove(rig.Journals.Read(game.GameFolder)!, false, keepLogs: true);

        Assert.NotNull(faults.Fired);
        Assert.Equal(ChangeOutcome.Incomplete, result.Outcome);
        Assert.Equal(Log, Kept(game, "20261217-142620", "relight.log"));
        Assert.True(game.Files.File.Exists(source));
        Assert.NotNull(rig.Journals.Read(game.GameFolder)); // kept, so the removal can be run again
    }

    [Fact]
    public void A_log_longer_than_the_limit_is_kept_by_its_end_and_that_is_said()
    {
        var (game, rig) = Installed();
        var head = new string('h', 300 * 1024);
        var tail = new string('t', GameFiles.MaxKeptLogBytes);
        game.Add("logs/K1DriverCompat.log", head + tail);

        var result = rig.Uninstall();

        Assert.Equal(ChangeOutcome.Done, result.Outcome);
        Assert.Equal(tail, Kept(game, "20261217-142620", "K1DriverCompat.log"));
        Assert.Contains(result.Done, d => d.StartsWith(@"Kept logs\K1DriverCompat.log", StringComparison.Ordinal) && d.EndsWith(": its last 1024 KB of 1324 KB", StringComparison.Ordinal));
    }

    [Fact]
    public void Only_the_newest_three_sets_stay_and_nothing_else_in_the_folder_is_touched()
    {
        var game = FakeGame.Create();
        game.Clock = new SteppingClock();
        var rig = game.Rig();
        var other = game.Files.Path.Combine(KeptLogs(game), "my-notes.txt");
        var odd = game.Files.Path.Combine(KeptLogs(game), "not-a-set");
        for (var round = 1; round <= 5; round++)
        {
            Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
            game.Add("relight/relight.log", $"start {round}\r\n");
            Assert.Equal(ChangeOutcome.Done, rig.Uninstall().Outcome);
            if (round == 1)
            {
                game.Files.AddFile(other, new MockFileData("the player's own note"));
                game.Files.AddDirectory(odd);
            }
        }

        var sets = Sets(game).Where(s => s != "not-a-set").ToList();
        Assert.Equal(3, sets.Count);
        Assert.Equal(["start 3\r\n", "start 4\r\n", "start 5\r\n"], sets.Select(s => Kept(game, s, "relight.log")));
        Assert.True(game.Files.File.Exists(other));
        Assert.True(game.Files.Directory.Exists(odd));
    }

    [Fact]
    public void Two_removals_in_one_second_make_two_sets()
    {
        var (game, rig) = Installed();
        game.Add("relight/relight.log", "first\r\n");
        Assert.Equal(ChangeOutcome.Done, rig.Uninstall().Outcome);
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        game.Add("relight/relight.log", "second\r\n");

        Assert.Equal(ChangeOutcome.Done, rig.Uninstall().Outcome);

        Assert.Equal(["20261217-142620", "20261217-142620-2"], Sets(game));
        Assert.Equal("first\r\n", Kept(game, "20261217-142620", "relight.log"));
        Assert.Equal("second\r\n", Kept(game, "20261217-142620-2", "relight.log"));
    }

    [Fact]
    public void A_log_that_is_a_link_is_deleted_as_a_link_and_never_read()
    {
        var (game, _) = Installed();
        var link = game.InGame("logs/K1DriverCompat.log");
        game.Files.AddFile(link, new MockFileData("a file elsewhere on the PC, seen through a symbolic link"));
        game.Add("relight/relight.log", Log);
        var faults = new Faults();
        faults.Links.Add(link);
        var rig = game.Rig(faults);

        var result = rig.Engine.Remove(rig.Journals.Read(game.GameFolder)!, false, keepLogs: true);

        Assert.Equal(ChangeOutcome.Done, result.Outcome);
        Assert.Contains(@"Removed logs\K1DriverCompat.log (a link to another file: deleted as a link, not kept)", result.Done);
        Assert.False(game.Files.File.Exists(link));
        Assert.False(game.Files.File.Exists(game.Files.Path.Combine(KeptLogs(game), "20261217-142620", "K1DriverCompat.log")));
        Assert.Equal(Log, Kept(game, "20261217-142620", "relight.log"));
        Assert.DoesNotContain(faults.Seen, s => s.Contains("K1DriverCompat.log", StringComparison.Ordinal) && !s.Contains(" delete ", StringComparison.Ordinal));
    }

    [Fact]
    public void A_copy_that_fails_part_way_falls_back_to_the_delete_and_the_removal_is_done()
    {
        using var noPauses = AtomicFile.WithoutRetryPauses();
        var (game, _) = Installed();
        Played(game);
        var faults = new Faults { Mode = FaultMode.IOError };
        // The first logs are copied; the write of the graphics fix's log's copy fails (a full disk, a scanner).
        faults.Watcher = (number, text) =>
        {
            if (faults.At is null && text.Contains(" write ", StringComparison.Ordinal) && text.Contains("kept-logs", StringComparison.Ordinal) && text.Contains("K1DriverCompat.log", StringComparison.Ordinal))
            {
                faults.At = number;
            }
        };
        var rig = game.Rig(faults);

        var result = rig.Engine.Remove(rig.Journals.Read(game.GameFolder)!, false, keepLogs: true);

        Assert.NotNull(faults.Fired);
        Assert.Equal(ChangeOutcome.Done, result.Outcome);
        Assert.Empty(result.Problems);
        Assert.Contains(result.Done, d => d.StartsWith(@"Removed logs\K1DriverCompat.log (written while the game ran); it could not be kept in Relight's data folder (Simulated: ", StringComparison.Ordinal)
            && d.EndsWith("so that log is lost. Check that the drive of Relight's data folder has room and that no antivirus program holds files there; the next uninstall keeps the logs again.", StringComparison.Ordinal));
        Assert.False(game.Files.File.Exists(game.InGame("logs/K1DriverCompat.log")));
        Assert.False(game.Files.File.Exists(game.Files.Path.Combine(KeptLogs(game), "20261217-142620", "K1DriverCompat.log")));
        Assert.Equal(Log, Kept(game, "20261217-142620", "relight.log"));
        Assert.Null(rig.Journals.Read(game.GameFolder));
    }

    [Fact]
    public void A_crash_while_a_log_is_copied_leaves_it_in_the_game_folder_and_the_next_uninstall_keeps_it()
    {
        var (game, _) = Installed();
        Played(game);
        var faults = new Faults { Mode = FaultMode.Crash };
        faults.Watcher = (number, text) =>
        {
            if (faults.At is null && text.Contains(" flush to disk ", StringComparison.Ordinal) && text.Contains("relight.died.log", StringComparison.Ordinal))
            {
                faults.At = number;
            }
        };

        Assert.Throws<SimulatedCrash>(() => game.Rig(faults).Uninstall());

        Assert.Equal(Died, game.Files.File.ReadAllText(game.InGame("relight/relight.died.log")));
        Assert.NotNull(game.Rig().Journals.Read(game.GameFolder)); // the record goes last
        var again = game.Rig().Uninstall();
        Assert.Equal(ChangeOutcome.Done, again.Outcome);
        Assert.Equal(Died, Kept(game, Sets(game)[^1], "relight.died.log"));
        Assert.False(game.Files.File.Exists(game.InGame("relight/relight.died.log")));
    }

    [Fact]
    public void Without_a_record_every_log_in_relights_folder_is_kept_and_the_folder_goes_while_logs_stays()
    {
        // Design review finding 3: the orphan path left every relight\ log but the three it named, so relight\ stayed.
        var (game, rig) = Installed();
        Played(game);
        game.Files.File.Delete(game.Files.Path.Combine(rig.Journals.FolderFor(game.GameFolder), "journal.json"));
        var state = rig.Inspector.Inspect(null);
        var plan = rig.Removal.Plan(state, new RemovalOptions(false), "t");
        Assert.True(plan.Orphan);

        var result = rig.Engine.Remove(plan.Journal!, false, keepLogs: true);

        Assert.Equal(ChangeOutcome.Done, result.Outcome);
        Assert.False(game.Files.Directory.Exists(game.InGame("relight")));
        Assert.Equal(Died, Kept(game, "20261217-142620", "relight.died.log"));
        Assert.Equal(Log, Kept(game, "20261217-142620", "relight.log"));
        Assert.Equal(FixLog, game.Files.File.ReadAllText(game.InGame("logs/K1DriverCompat.log"))); // not known to be Relight's
    }

    [Fact]
    public void A_third_reset_of_the_crash_guard_keeps_the_oldest_log_in_the_data_folder_and_the_rotation_stays()
    {
        var (game, rig) = Installed();
        game.Add("relight/relight.log", LoaderLog.Died(LoaderLog.Current));
        game.Add("relight/relight.previous.log", "died second\r\n");
        game.Add("relight/relight.previous2.log", "died first\r\n");
        var plan = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t");
        Assert.True(plan.ClearGuard);
        Assert.Contains(plan.Steps, s => s.Text == "Reset the crash guard (the game did not survive a recent start with Relight in it); the oldest log it kept, relight\\relight.previous2.log, goes to Relight's data folder (" + KeptLogs(game) + "; the newest 3 sets stay, older ones are deleted)");

        var result = rig.Engine.Install(plan);

        Assert.Equal(ChangeOutcome.Done, result.Outcome);
        Assert.Equal("died second\r\n", game.Files.File.ReadAllText(game.InGame("relight/relight.previous2.log")));
        Assert.Equal(LoaderLog.Died(LoaderLog.Current), game.Files.File.ReadAllText(game.InGame("relight/relight.previous.log")));
        Assert.False(game.Files.File.Exists(game.InGame("relight/relight.log")));
        Assert.Equal("died first\r\n", Kept(game, "20261217-142620", "relight.previous2.log"));
        Assert.Contains(result.Done, d => d.StartsWith(@"Kept relight\relight.previous2.log in Relight's data folder (", StringComparison.Ordinal));
    }
}
