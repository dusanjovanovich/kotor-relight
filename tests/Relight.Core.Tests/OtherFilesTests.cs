using Relight.Core.Doctor;
using Relight.TestKit;

namespace Relight.Core.Tests;

/// <summary>
/// Files of other mods that Relight never refuses but that are worth a warning (H-K5, the leftovers of an on-disk
/// widescreen patch, M5e A4), and Flawless Widescreen running beside the game (H-K3).
/// </summary>
public class OtherFilesTests
{
    private static CheckResult Check(FakeGame game) => new OtherFilesCheck(game.Files).Run(game.Rig().Inspector.Inspect(null));

    [Fact]
    public void A_clean_game_folder_passes()
    {
        var game = FakeGame.Create();
        game.Add("Override/some_texture.tga", "a texture");

        Assert.Equal(CheckStatus.Pass, Check(game).Status);
    }

    [Fact]
    public void A_folder_that_cannot_be_listed_is_named_with_advice_not_a_crash()
    {
        var game = FakeGame.Create();
        game.Add("Override/mainmenu16x12.gui", "a mod's layout");
        var faults = new Faults();
        faults.Unreadable.Add(game.InGame("Override"));
        var rig = game.Rig(faults);

        var result = new OtherFilesCheck(rig.Files).Run(rig.Inspector.Inspect(null));
        Assert.Equal(CheckStatus.Warn, result.Status);
        Assert.Equal("Found folders that could not be listed: Override. Relight installs anyway.", result.Detail);
        Assert.Equal("Relight could not see what is in them; check that your user account may open them.", result.Advice);
    }

    [Theory]
    [InlineData("scripts/k1-modern-driver-compatibility.asi", "k1-modern-driver-compatibility.asi")]
    [InlineData("plugins/widescreen.asi", "widescreen.asi")]
    [InlineData("update/fix.asi", "fix.asi")]
    [InlineData("mine.asi", "mine.asi")]
    [InlineData("opengl32.dll", "opengl32.dll")]
    [InlineData("atioglxx.dll", "atioglxx.dll")]
    [InlineData("Override/mainmenu16x12.gui", "interface file")]
    [InlineData("swkotor.bak", "swkotor.bak")]
    [InlineData("swkotor.bak2", "swkotor.bak2")]
    [InlineData("hires_patcher.exe", "hires_patcher.exe")]
    [InlineData("swkotorc.undom1", "swkotorc.undom1")]
    public void Another_mods_file_is_a_warning_with_advice_never_a_failure(string file, string named)
    {
        var game = FakeGame.Create();
        game.Add(file, "stub");

        var result = Check(game);

        Assert.Equal(CheckStatus.Warn, result.Status);
        Assert.Contains(named, result.Detail, StringComparison.Ordinal);
        Assert.False(string.IsNullOrWhiteSpace(result.Advice));
        var rig = game.Rig();
        Assert.Empty(rig.Planner.Plan(rig.Inspector.Inspect(null), new Changes.InstallOptions(), "t").Refusals);
    }

    [Fact]
    public void Many_menu_files_are_counted_not_listed()
    {
        var game = FakeGame.Create();
        for (var i = 0; i < 81; i++)
        {
            game.Add($"Override/menu{i}.gui", "stub");
        }

        Assert.Contains("81 interface files in Override", Check(game).Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Interface_files_in_override_are_named_for_what_they_are_not_blamed_on_an_on_disk_patch()
    {
        // Final M5e differential F7: menu mods and widescreen mods ship .gui files too; only the hi-res patcher's own
        // files are leftovers of a widescreen patch made on disk.
        var game = FakeGame.Create();
        game.Add("Override/mainmenu16x12.gui", "stub");

        var result = Check(game);

        Assert.Contains("1 interface file in Override (from a menu or widescreen mod)", result.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("patch made on disk", result.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("hi-res patcher", result.Advice, StringComparison.Ordinal);

        game.Add("hires_patcher.exe", "stub");
        result = Check(game);
        Assert.Contains("leftovers of a widescreen patch made on disk: hires_patcher.exe", result.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain(".gui", result.Detail.Split("leftovers of")[1], StringComparison.Ordinal);
    }

    [Fact]
    public void Flawless_widescreen_running_is_a_warning()
    {
        var game = FakeGame.Create();
        var check = new FlawlessWidescreenCheck(game.Processes);
        var state = game.Rig().Inspector.Inspect(null);
        Assert.Equal(CheckStatus.Pass, check.Run(state).Status);

        game.Processes.Running.Add("FlawlessWidescreen");
        var result = check.Run(state);

        Assert.Equal(CheckStatus.Warn, result.Status);
        Assert.Contains("Flawless Widescreen", result.Detail, StringComparison.Ordinal);
        Assert.Contains("Close", result.Advice, StringComparison.Ordinal);
    }
}
