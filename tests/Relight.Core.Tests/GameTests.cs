using Relight.Core.Games;
using Relight.TestKit;

namespace Relight.Core.Tests;

public class GameTests
{
    private static GameInspector Inspector(FakeGame game) => game.Rig().Inspector;

    [Fact]
    public void Finds_the_game_through_steam()
    {
        var game = FakeGame.Create();

        var state = Inspector(game).Inspect(null);

        Assert.True(state.Location.Found);
        Assert.Equal(game.GameFolder, state.Location.Path);
        Assert.Equal(LocationSource.Steam, state.Location.Source);
    }

    [Fact]
    public void Finds_the_game_in_a_second_steam_library()
    {
        var game = FakeGame.Create(new FakeGameOptions { SecondLibrary = true });

        var state = Inspector(game).Inspect(null);

        Assert.Equal(game.GameFolder, state.Location.Path);
    }

    [Fact]
    public void Finds_steam_through_the_environment_variable_when_there_is_no_registry()
    {
        var game = FakeGame.Create(new FakeGameOptions { NoSteam = true });
        Assert.False(Inspector(game).Inspect(null).Location.Found);

        game.Environment.Variables[GameLocator.SteamRootVariable] = game.SteamRoot;

        Assert.True(Inspector(game).Inspect(null).Location.Found);
    }

    [Fact]
    public void Game_dir_option_wins_and_must_contain_the_exe()
    {
        var game = FakeGame.Create(new FakeGameOptions { NoSteam = true });

        Assert.Equal(LocationSource.Option, Inspector(game).Inspect(game.GameFolder).Location.Source);
        var wrong = Inspector(game).Inspect(game.SteamRoot);
        Assert.False(wrong.Location.Found);
        Assert.Contains("swkotor.exe", wrong.Location.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_game_dir_of_only_quotes_is_not_found_and_does_not_crash()
    {
        var game = FakeGame.Create(new FakeGameOptions { NoSteam = true });

        var location = Inspector(game).Inspect("\"\"").Location;

        Assert.False(location.Found);
        Assert.Equal("--game-dir: '\"\"' is not a folder path.", location.Detail);
    }

    [Theory]
    [InlineData("{0}\"")]
    [InlineData("\"{0}\"")]
    [InlineData("  {0}\" ")]
    public void A_stray_quote_around_game_dir_is_trimmed(string typed)
    {
        // Windows PowerShell 5.1 passes  --game-dir "C:\Games\swkotor\"  as  C:\Games\swkotor"  (H-C16).
        var game = FakeGame.Create(new FakeGameOptions { NoSteam = true });

        var location = Inspector(game).Inspect(string.Format(System.Globalization.CultureInfo.InvariantCulture, typed, game.GameFolder)).Location;

        Assert.True(location.Found, location.Detail);
        Assert.Equal(game.GameFolder, location.Path);
    }

    [Theory]
    [InlineData("..")]
    [InlineData("../../elsewhere")]
    [InlineData("a\\\\b")]
    [InlineData("C:")]
    public void A_manifest_that_points_outside_the_library_is_ignored(string installDir)
    {
        var game = FakeGame.Create();
        var manifest = game.Files.Path.Combine(game.SteamRoot, "steamapps", "appmanifest_32370.acf");
        game.Files.File.WriteAllText(manifest, $"\"AppState\" {{ \"installdir\" \"{installDir}\" }}");

        Assert.False(Inspector(game).Inspect(null).Location.Found);
    }

    [Fact]
    public void Recognises_the_steam_exe_by_fingerprint()
    {
        var state = Inspector(FakeGame.Create()).Inspect(null);

        Assert.Equal(ExeKind.Known, state.Exe.Kind);
        Assert.Equal("steam", state.Exe.BuildId);
        Assert.True(state.Exe.Supported);
        Assert.Equal(FakeExe.SteamSize, state.Exe.Size);
    }

    [Fact]
    public void A_known_exe_that_is_not_steams_is_known_but_not_supported()
    {
        var state = Inspector(FakeGame.Create(new FakeGameOptions { Exe = FakeExeChoice.Clean })).Inspect(null);

        Assert.Equal("gog", state.Exe.BuildId);
        Assert.False(state.Exe.Supported);
    }

    [Fact]
    public void One_changed_byte_makes_the_exe_unknown()
    {
        var game = FakeGame.Create();
        var path = game.Files.Path.Combine(game.GameFolder, "swkotor.exe");
        var bytes = game.Files.File.ReadAllBytes(path);
        bytes[0x2000] ^= 1;
        game.Files.File.WriteAllBytes(path, bytes);

        var state = Inspector(game).Inspect(null);

        Assert.Equal(ExeKind.Unknown, state.Exe.Kind);
        Assert.False(state.Exe.Supported);
        Assert.Null(state.Exe.BuildId);
    }

    [Fact]
    public void Detects_other_mods_and_reads_settings()
    {
        var game = FakeGame.Create(new FakeGameOptions { Kmrp = true, AsiLoader = true, Running = true, CompatibilityFlags = "~ WINXPSP3 HIGHDPIAWARE" });

        var state = Inspector(game).Inspect(null);

        Assert.Contains(state.Components, c => c.Id == "kmrp" && c.Kind == SignatureKind.Conflict);
        Assert.Contains(state.Components, c => c.Id == "asi-loader" && c.Kind == SignatureKind.Loader);
        Assert.False(state.RelightInstalled);
        Assert.True(state.GameRunning);
        Assert.Equal("~ WINXPSP3 HIGHDPIAWARE", state.CompatibilityFlags);
        Assert.Equal("1280", state.Settings.Single(s => s.Key == "Width").Value);
        Assert.Equal("0", state.Settings.Single(s => s.Key == "Soft Shadows").Value);
    }

    [Fact]
    public void A_clean_game_has_no_components_and_inspecting_changes_nothing()
    {
        var game = FakeGame.Create();
        var before = game.Files.AllFiles.ToDictionary(f => f, f => Convert.ToHexString(game.Files.File.ReadAllBytes(f)));

        var state = Inspector(game).Inspect(null);

        Assert.Empty(state.Components);
        Assert.Equal(before.Keys.Order(), game.Files.AllFiles.Order());
        Assert.All(before, pair => Assert.Equal(pair.Value, Convert.ToHexString(game.Files.File.ReadAllBytes(pair.Key))));
    }

    [Fact]
    public void Missing_ini_is_reported_not_thrown()
    {
        var state = Inspector(FakeGame.Create(new FakeGameOptions { Ini = false })).Inspect(null);

        Assert.False(state.IniExists);
        Assert.All(state.Settings, s => Assert.Null(s.Value));
    }
}
