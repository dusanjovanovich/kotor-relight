using System.Text.Json;
using Relight.TestKit;

namespace Relight.Cli.Tests;

public class BehaviourTests
{
    private const char Escape = '\u001b';

    [Fact]
    public async Task Exit_codes_follow_the_one_table()
    {
        Assert.Equal(0, (await CliRunner.Run(FakeGame.Create(), [])).ExitCode);
        Assert.Equal(0, (await CliRunner.Run(FakeGame.Create(), ["status"])).ExitCode);
        Assert.Equal(0, (await CliRunner.Run(FakeGame.Create(), ["doctor"])).ExitCode);
        Assert.Equal(1, (await CliRunner.Run(FakeGame.Create(new FakeGameOptions { Kmrp = true }), ["doctor"])).ExitCode);
        Assert.Equal(2, (await CliRunner.Run(FakeGame.Create(), ["nonsense"])).ExitCode);
        Assert.Equal(2, (await CliRunner.Run(FakeGame.Create(), ["status", "--bogus"])).ExitCode);
    }

    [Fact]
    public async Task Status_json_is_valid_and_complete()
    {
        var game = FakeGame.Create(new FakeGameOptions { Kmrp = true });

        var result = await CliRunner.Run(game, ["status", "--json"]);

        using var json = JsonDocument.Parse(result.Out);
        var root = json.RootElement;
        Assert.Equal(1, root.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("status", root.GetProperty("command").GetString());
        var state = root.GetProperty("result");
        Assert.True(state.GetProperty("location").GetProperty("found").GetBoolean());
        Assert.Equal("Known", state.GetProperty("exe").GetProperty("kind").GetString());
        Assert.Equal("steam", state.GetProperty("exe").GetProperty("buildId").GetString());
        Assert.Contains(state.GetProperty("components").EnumerateArray(), c => c.GetProperty("id").GetString() == "kmrp");
        Assert.DoesNotContain(Escape, result.Out);
    }

    [Fact]
    public async Task Doctor_json_lists_every_check_with_a_status()
    {
        var result = await CliRunner.Run(FakeGame.Create(), ["doctor", "--json"]);

        using var json = JsonDocument.Parse(result.Out);
        var checks = json.RootElement.GetProperty("result").GetProperty("checks");
        Assert.Equal(8, checks.GetArrayLength());
        Assert.All(checks.EnumerateArray(), c => Assert.Equal("Pass", c.GetProperty("status").GetString()));
        Assert.True(json.RootElement.GetProperty("result").GetProperty("healthy").GetBoolean());
    }

    [Fact]
    public async Task Game_dir_option_works_before_or_after_the_command()
    {
        var game = FakeGame.Create(new FakeGameOptions { NoSteam = true });

        Assert.Contains("Given with --game-dir", (await CliRunner.Run(game, ["status", "--game-dir", game.GameFolder])).Out, StringComparison.Ordinal);
        Assert.Contains("Given with --game-dir", (await CliRunner.Run(game, ["--game-dir", game.GameFolder, "status"])).Out, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Colour_is_used_only_on_a_terminal_and_can_be_turned_off()
    {
        Assert.Contains(Escape, (await CliRunner.Run(FakeGame.Create(), ["doctor"], terminal: true)).Out);
        Assert.DoesNotContain(Escape, (await CliRunner.Run(FakeGame.Create(), ["doctor"], terminal: false)).Out);
        Assert.DoesNotContain(Escape, (await CliRunner.Run(FakeGame.Create(), ["doctor", "--no-color"], terminal: true)).Out);

        var noColor = FakeGame.Create();
        noColor.Environment.Variables["NO_COLOR"] = "1";
        Assert.DoesNotContain(Escape, (await CliRunner.Run(noColor, ["doctor"], terminal: true)).Out);

        var dumb = FakeGame.Create();
        dumb.Environment.Variables["TERM"] = "dumb";
        Assert.DoesNotContain(Escape, (await CliRunner.Run(dumb, ["doctor"], terminal: true)).Out);
    }

    [Fact]
    public async Task Plain_output_is_plain_ascii_apart_from_paths()
    {
        foreach (var args in new string[][] { [], ["status"], ["doctor"], ["about"] })
        {
            var result = await CliRunner.Run(FakeGame.Create(), args);
            Assert.DoesNotContain(result.Out, c => c > 127);
        }
    }

    [Fact]
    public async Task Every_command_shown_on_the_start_screen_really_exists()
    {
        var home = await CliRunner.Run(FakeGame.Create(), []);
        var commands = home.Out.Split('\n')
            .Select(line => line.Trim())
            .Where(line => line.StartsWith("relight ", StringComparison.Ordinal))
            .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries)[1])
            .Distinct()
            .ToList();

        Assert.NotEmpty(commands);
        foreach (var command in commands)
        {
            Assert.NotEqual(2, (await CliRunner.Run(FakeGame.Create(), [command])).ExitCode);
        }
    }

    [Fact]
    public async Task Commands_change_nothing_in_the_game_folder_and_write_only_their_log()
    {
        var game = FakeGame.Create(new FakeGameOptions { Kmrp = true });
        var before = game.Files.AllFiles.ToDictionary(f => f, f => Convert.ToHexString(game.Files.File.ReadAllBytes(f)));

        foreach (var args in new string[][] { [], ["status"], ["status", "--json"], ["doctor"], ["about"], ["--help"], ["--version"] })
        {
            await CliRunner.Run(game, args);
        }

        var added = game.Files.AllFiles.Except(before.Keys).ToList();
        Assert.All(added, path => Assert.StartsWith(game.Environment.DataFolder, path, StringComparison.Ordinal));
        Assert.Single(added);
        Assert.All(before, pair => Assert.Equal(pair.Value, Convert.ToHexString(game.Files.File.ReadAllBytes(pair.Key))));
    }

    [Fact]
    public async Task A_log_that_cannot_be_written_does_not_break_the_command()
    {
        var game = FakeGame.Create();
        game.Files.AddFile(game.Environment.DataFolder, new System.IO.Abstractions.TestingHelpers.MockFileData("a file where the folder should be"));

        Assert.Equal(0, (await CliRunner.Run(game, ["status"])).ExitCode);
    }
}
