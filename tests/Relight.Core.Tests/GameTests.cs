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

    /// <summary>A second Steam folder at the default place, %ProgramFiles(x86)%\Steam, holding a copy of the game with its manifest.</summary>
    private static string OldDefaultSteam(FakeGame game)
    {
        var programFiles = game.Files.Path.Combine(game.Root, "Program Files (x86)");
        var old = game.Files.Path.Combine(programFiles, "Steam");
        game.Environment.Variables["ProgramFiles(x86)"] = programFiles;
        game.Files.AddFile(game.Files.Path.Combine(old, "steamapps", "appmanifest_32370.acf"), new("\"AppState\"\n{\n\t\"installdir\"\t\t\"swkotor\"\n}\n"));
        game.Files.AddFile(game.Files.Path.Combine(old, "steamapps", "common", "swkotor", "swkotor.exe"), new("an old copy"));
        return old;
    }

    [Fact]
    public void A_stale_copy_in_the_default_steam_folder_does_not_make_the_game_ambiguous()
    {
        // H-C36 (Steam root): Steam was moved; the registry names the new folder, the default one still holds an old
        // copy with its manifest. The default folder was always looked at too, so the game was "in 1 more" library
        // and install refused.
        var game = FakeGame.Create();
        OldDefaultSteam(game);

        var location = Inspector(game).Inspect(null).Location;

        Assert.True(location.Found);
        Assert.False(location.Ambiguous);
        Assert.Equal(game.GameFolder, location.Path);
        Assert.Equal($"Found in the Steam library {game.SteamRoot}.", location.Detail);
    }

    [Fact]
    public void The_default_steam_folder_is_still_used_when_the_registry_names_none_or_one_that_is_gone()
    {
        var none = FakeGame.Create(new FakeGameOptions { NoSteam = true });
        var old = OldDefaultSteam(none);
        Assert.Equal(none.Files.Path.Combine(old, "steamapps", "common", "swkotor"), Inspector(none).Inspect(null).Location.Path);

        var gone = FakeGame.Create(new FakeGameOptions { NoSteam = true });
        old = OldDefaultSteam(gone);
        gone.Registry.Set(@"Software\Valve\Steam", "SteamPath", gone.Files.Path.Combine(gone.Root, "Moved", "Steam"));   // no such folder
        Assert.Equal(gone.Files.Path.Combine(old, "steamapps", "common", "swkotor"), Inspector(gone).Inspect(null).Location.Path);
    }

    [Fact]
    public void The_default_steam_folder_named_by_the_registry_itself_is_one_root()
    {
        var game = FakeGame.Create(new FakeGameOptions { NoSteam = true });
        var old = OldDefaultSteam(game);
        game.Registry.Set(@"Software\Valve\Steam", "SteamPath", old);

        var location = Inspector(game).Inspect(null).Location;

        Assert.False(location.Ambiguous);
        Assert.Equal(game.Files.Path.Combine(old, "steamapps", "common", "swkotor"), location.Path);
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
