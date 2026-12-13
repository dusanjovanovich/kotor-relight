using System.IO.Abstractions.TestingHelpers;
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
    private const string Folder = "/pc/data/games/0123456789ABCDEF/backups/incomplete-saves-20261213-120000";

    [Fact]
    public void Deleting_a_folder_removes_a_link_inside_it_and_touches_nothing_it_points_to()
    {
        var disk = new MockFileSystem();
        disk.AddFile(Folder + "/000001 - Game1/SAVEGAME.sav", new MockFileData("copied save") { Attributes = FileAttributes.ReadOnly });
        var link = Folder + "/000002 - Game2";
        disk.AddFile(link + "/SAVEGAME.sav", new MockFileData("the player's real save, through a junction") { Attributes = FileAttributes.ReadOnly });
        disk.AddDirectory(link + "/empty");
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
        var disk = new MockFileSystem();
        disk.AddFile(Folder + "/SAVEGAME.sav", new MockFileData("through the link") { Attributes = FileAttributes.ReadOnly });
        var faults = new Faults();
        faults.Links.Add(Folder);

        AtomicFile.DeleteFolder(new FaultyFileSystem(disk, faults), Folder);

        Assert.Empty(faults.ThroughLinks);
        Assert.False(disk.Directory.Exists(Folder));
    }

    [Fact]
    public void Tidying_the_data_folder_never_removes_empty_folders_inside_a_link()
    {
        var disk = new MockFileSystem();
        var link = "/pc/data/games/0123456789ABCDEF";
        disk.AddDirectory(link + "/someone-elses/empty");
        var faults = new Faults();
        faults.Links.Add(link);

        ChangeEngine.TidyDataFolder(new FaultyFileSystem(disk, faults), "/pc/data", removeDataFolder: false);

        Assert.Empty(faults.ThroughLinks);
        Assert.True(disk.Directory.Exists(link + "/someone-elses/empty"));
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
}
