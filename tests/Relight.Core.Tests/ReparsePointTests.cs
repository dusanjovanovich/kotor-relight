using System.IO.Abstractions.TestingHelpers;
using Microsoft.Extensions.Logging;
using Relight.Core.Changes;
using Relight.TestKit;

namespace Relight.Core.Tests;

/// <summary>
/// A junction or symbolic link where Relight deletes or writes must never let a change reach what it points to
/// (M5e A3): a recursive delete removes the link itself, and a link where Relight's own folders should be is refused.
/// The in-memory disk cannot hold links, so <see cref="Faults.Links"/> marks a folder as one and records any change
/// made through it.
/// </summary>
public class ReparsePointTests
{
    /// <summary>The machine's root, as <see cref="FakeGame"/> roots it: a path the disk takes as full on Windows too.</summary>
    private static readonly string Root = OperatingSystem.IsWindows() ? @"C:\pc" : "/pc";

    private readonly MockFileSystem disk = new();

    private string Data => In("data");

    private string Folder => In("data", "games", "0123456789ABCDEF", "backups", "incomplete-saves-20261213-120000");

    /// <summary>A path under the root, joined as the product joins it: with the disk's own Path.Combine.</summary>
    private string In(params string[] parts) => disk.Path.Combine([Root, .. parts]);

    [Fact]
    public void Deleting_a_folder_removes_a_link_inside_it_and_touches_nothing_it_points_to()
    {
        disk.AddFile(disk.Path.Combine(Folder, "000001 - Game1", "SAVEGAME.sav"), new MockFileData("copied save") { Attributes = FileAttributes.ReadOnly });
        var link = disk.Path.Combine(Folder, "000002 - Game2");
        disk.AddFile(disk.Path.Combine(link, "SAVEGAME.sav"), new MockFileData("the player's real save, through a junction") { Attributes = FileAttributes.ReadOnly });
        disk.AddDirectory(disk.Path.Combine(link, "empty"));
        var faults = new Faults();
        faults.Links.Add(link);

        AtomicFile.DeleteFolder(new FaultyFileSystem(disk, faults), Folder);

        Assert.Empty(faults.ThroughLinks);
        Assert.False(disk.Directory.Exists(Folder));
        Assert.Contains(faults.Seen, s => s.Contains("delete link " + link, StringComparison.Ordinal));
    }

    [Fact]
    public void Deleting_a_folder_that_is_itself_a_link_removes_only_the_link()
    {
        disk.AddFile(disk.Path.Combine(Folder, "SAVEGAME.sav"), new MockFileData("through the link") { Attributes = FileAttributes.ReadOnly });
        var faults = new Faults();
        faults.Links.Add(Folder);

        AtomicFile.DeleteFolder(new FaultyFileSystem(disk, faults), Folder);

        Assert.Empty(faults.ThroughLinks);
        Assert.False(disk.Directory.Exists(Folder));
    }

    [Fact]
    public void Tidying_the_data_folder_never_removes_empty_folders_inside_a_link()
    {
        var link = In("data", "games", "0123456789ABCDEF");
        disk.AddDirectory(disk.Path.Combine(link, "someone-elses", "empty"));
        var faults = new Faults();
        faults.Links.Add(link);

        ChangeEngine.TidyDataFolder(new FaultyFileSystem(disk, faults), Data, removeDataFolder: false);

        Assert.Empty(faults.ThroughLinks);
        Assert.True(disk.Directory.Exists(disk.Path.Combine(link, "someone-elses", "empty")));
    }

    [Theory]
    [InlineData("game")]
    [InlineData("data")]
    public void Install_and_removal_refuse_when_relights_own_folder_is_a_link(string where)
    {
        var game = FakeGame.Create();
        if (where == "data")
        {
            game.Rig().Install();
        }

        var folder = where == "game" ? game.InGame("relight") : game.Rig().Journals.FolderFor(game.GameFolder);
        game.Files.Directory.CreateDirectory(folder);
        var faults = new Faults();
        faults.Links.Add(folder);
        var rig = game.Rig(faults);
        var state = rig.Inspector.Inspect(null);

        var install = rig.Planner.Plan(state, new InstallOptions(), "t");
        var removal = rig.Removal.Plan(state, new RemovalOptions(false), "t");

        Assert.Contains(install.Refusals, r => r.Contains("junction or link", StringComparison.Ordinal) && r.Contains(folder, StringComparison.Ordinal));
        Assert.Contains(removal.Refusals, r => r.Contains("junction or link", StringComparison.Ordinal));
        Assert.Null(install.Journal);
        Assert.Null(removal.Journal);
    }
    [Theory]
    [InlineData("backups")]
    [InlineData("logs")]
    [InlineData("kept-logs")]
    public void Install_and_removal_refuse_when_relights_backups_or_logs_folder_is_a_link(string which)
    {
        // M5e audit M1: a junction where the backups or the logs should be would send purge's deletes to its target.
        // M13: the kept logs too, where a removal writes the game's logs and prunes older sets.
        var game = FakeGame.Create();
        game.Rig().Install();
        var folder = which switch
        {
            "backups" => game.Rig().Journals.BackupsFolder(game.GameFolder),
            "kept-logs" => game.Rig().Journals.KeptLogsFolder(game.GameFolder),
            _ => game.Files.Path.Combine(game.Environment.DataFolder, "logs"),
        };
        game.Files.Directory.CreateDirectory(folder);
        var faults = new Faults();
        faults.Links.Add(folder);
        var rig = game.Rig(faults);
        var state = rig.Inspector.Inspect(null);

        var install = rig.Planner.Plan(state, new InstallOptions(), "t");
        var removal = rig.Removal.Plan(state, new RemovalOptions(false), "t");

        Assert.Contains(install.Refusals, r => r.Contains("junction or link", StringComparison.Ordinal) && r.Contains(folder, StringComparison.Ordinal));
        Assert.Contains(removal.Refusals, r => r.Contains("junction or link", StringComparison.Ordinal) && r.Contains(folder, StringComparison.Ordinal));
        Assert.Null(install.Journal);
        Assert.Null(removal.Journal);
    }

    [Theory]
    [InlineData("data folder")]
    [InlineData("games")]
    public void Install_and_removal_refuse_when_the_data_folder_or_its_games_folder_is_a_link(string which)
    {
        // Every folder from the data folder down is checked, not only the last ones (final M5e F4, safety L2): a
        // junction at games\ or at the data folder itself sends every record, backup and purge there.
        var game = FakeGame.Create();
        game.Rig().Install();
        var folder = which == "games" ? game.Files.Path.Combine(game.Environment.DataFolder, "games") : game.Environment.DataFolder;
        var faults = new Faults();
        faults.Links.Add(folder);
        var rig = game.Rig(faults);
        var state = rig.Inspector.Inspect(null);

        var install = rig.Planner.Plan(state, new InstallOptions(), "t");
        var removal = rig.Removal.Plan(state, new RemovalOptions(false, Purge: true), "t");

        Assert.Contains(install.Refusals, r => r.Contains("junction or link", StringComparison.Ordinal) && r.Contains(folder, StringComparison.Ordinal));
        Assert.Contains(removal.Refusals, r => r.Contains("junction or link", StringComparison.Ordinal) && r.Contains(folder, StringComparison.Ordinal));
        Assert.Null(install.Journal);
        Assert.Null(removal.Journal);
    }

    [Fact]
    public void Tidying_the_data_folder_never_removes_empty_folders_inside_a_linked_games_folder()
    {
        var games = In("data", "games");
        disk.AddDirectory(disk.Path.Combine(games, "someone-elses", "empty"));
        var faults = new Faults();
        faults.Links.Add(games);

        ChangeEngine.TidyDataFolder(new FaultyFileSystem(disk, faults), Data, removeDataFolder: false);

        Assert.Empty(faults.ThroughLinks);
        Assert.True(disk.Directory.Exists(disk.Path.Combine(games, "someone-elses", "empty")));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Purge_removes_a_linked_backups_folder_as_a_link_and_deletes_nothing_through_it(bool deleteSavesBackup)
    {
        var game = FakeGame.Create();
        Assert.Equal(ChangeOutcome.Done, game.Rig().Install().Outcome);
        Assert.Equal(ChangeOutcome.Done, game.Rig().Uninstall().Outcome);
        var backups = game.Rig().Journals.BackupsFolder(game.GameFolder);
        game.Files.AddFile(game.Files.Path.Combine(backups, "holiday.jpg"), new MockFileData("the user's own file on D:"));
        var faults = new Faults();
        faults.Links.Add(backups);

        game.Rig(faults).Engine.Purge(game.GameFolder, deleteSavesBackup);

        Assert.Empty(faults.ThroughLinks);
        Assert.Contains(faults.Seen, s => s.Contains("delete link " + backups, StringComparison.Ordinal));
    }

    [Fact]
    public void Removal_and_an_interrupted_install_delete_nothing_through_a_linked_backups_folder()
    {
        var game = FakeGame.Create();
        Assert.Equal(ChangeOutcome.Done, game.Rig().Install().Outcome);
        var backups = game.Rig().Journals.BackupsFolder(game.GameFolder);
        game.Files.Directory.CreateDirectory(game.Files.Path.Combine(backups, SavesCopies.UnfinishedPrefix + "20261213-120000"));
        var faults = new Faults();
        faults.Links.Add(backups);
        var rig = game.Rig(faults);

        rig.Engine.Remove(rig.Journals.Read(game.GameFolder)!, false);
        rig.Engine.Install(game.Rig().Planner.Plan(game.Rig().Inspector.Inspect(null), new InstallOptions(), "t"));

        Assert.DoesNotContain(faults.ThroughLinks, s => s.Contains("delete", StringComparison.Ordinal));
        Assert.True(game.Files.Directory.Exists(backups));
    }

    [Fact]
    public void Tidying_the_data_folder_removes_a_linked_logs_folder_as_a_link_only()
    {
        var logs = In("data", "logs");
        disk.AddFile(disk.Path.Combine(logs, "relight-20261213.log"), new MockFileData("a log of the target folder's own"));
        var faults = new Faults();
        faults.Links.Add(logs);

        ChangeEngine.TidyDataFolder(new FaultyFileSystem(disk, faults), Data, removeDataFolder: false);

        Assert.Empty(faults.ThroughLinks);
        Assert.Contains(faults.Seen, s => s.Contains("delete link " + logs, StringComparison.Ordinal));
    }

    [Fact]
    public void The_log_creates_no_data_folder_named_by_variable_that_is_not_there_yet()
    {
        // Final M5e safety L4: a read-only command creates nothing, not even the folder RELIGHT_HOME names; the first
        // command that changes something creates and marks it. In the usual folder the log goes on as before.
        var named = new FakeEnvironment(In("named"));
        named.Variables["RELIGHT_HOME"] = In("named");
        new Relight.Infrastructure.FileLog(disk, named, TimeProvider.System).LogInformation("a line");
        Assert.False(disk.Directory.Exists(In("named")));

        new Relight.Infrastructure.FileLog(disk, new FakeEnvironment(In("usual")), TimeProvider.System).LogInformation("a line");
        Assert.Single(disk.Directory.GetFiles(In("usual", "logs")));
    }

    [Fact]
    public void The_log_writes_and_deletes_nothing_through_a_linked_logs_folder()
    {
        var logs = In("data", "logs");
        disk.AddFile(disk.Path.Combine(logs, "relight-20200101.log"), new MockFileData("an old log in the target folder") { LastWriteTime = new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero) });
        var faults = new Faults();
        faults.Links.Add(logs);
        var log = new Relight.Infrastructure.FileLog(new FaultyFileSystem(disk, faults), new FakeEnvironment(Data), TimeProvider.System);

        log.LogInformation("a line");

        Assert.Empty(faults.ThroughLinks);
        Assert.True(disk.File.Exists(disk.Path.Combine(logs, "relight-20200101.log")));
    }
}
