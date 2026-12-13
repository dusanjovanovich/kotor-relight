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

    [Theory]
    [InlineData("scripts/k1-modern-driver-compatibility.asi", "k1-modern-driver-compatibility.asi")]
    [InlineData("plugins/widescreen.asi", "widescreen.asi")]
    [InlineData("update/fix.asi", "fix.asi")]
    [InlineData("mine.asi", "mine.asi")]
    [InlineData("opengl32.dll", "opengl32.dll")]
    [InlineData("atioglxx.dll", "atioglxx.dll")]
    [InlineData("Override/mainmenu16x12.gui", ".gui")]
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

        Assert.Contains("81 .gui files", Check(game).Detail, StringComparison.Ordinal);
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
