using Relight.TestKit;

namespace Relight.Cli.Tests;

/// <summary>
/// What each command prints, kept as text files in snapshots/. A change in output shows up as a
/// diff in one of those files; review it line by line before accepting it (docs/testing.md).
/// </summary>
public class SnapshotTests
{
    private static readonly FakeGameOptions Troubled = new()
    {
        Exe = FakeExeChoice.Unknown,
        Kmrp = true,
        AsiLoader = true,
        Running = true,
        CompatibilityFlags = "~ WINXPSP3 HIGHDPIAWARE",
    };

    private static async Task Check(string name, FakeGameOptions? options, string[] args, bool color = false)
    {
        var result = await CliRunner.Run(FakeGame.Create(options), args, forceColor: color);
        Snapshot.Match(name, result.Out + "\n--- exit " + result.ExitCode + (result.Error.Length > 0 ? "\n--- stderr\n" + result.Error : string.Empty));
    }

    [Fact]
    public Task Home() => Check("home", null, []);

    [Fact]
    public Task Home_in_colour() => Check("home.colour", null, [], color: true);

    [Fact]
    public Task Help() => Check("help", null, ["--help"]);

    [Fact]
    public Task Status_of_a_clean_steam_game() => Check("status.clean", null, ["status"]);

    [Fact]
    public Task Status_of_a_troubled_game() => Check("status.troubled", Troubled, ["status"]);

    [Fact]
    public Task Status_without_a_game() => Check("status.no-game", new FakeGameOptions { NoSteam = true }, ["status"]);

    [Fact]
    public Task Doctor_on_a_clean_steam_game() => Check("doctor.clean", null, ["doctor"]);

    [Fact]
    public Task Doctor_on_a_troubled_game() => Check("doctor.troubled", Troubled, ["doctor"]);

    [Fact]
    public Task Doctor_in_colour() => Check("doctor.colour", Troubled, ["doctor"], color: true);

    [Fact]
    public Task About() => Check("about", null, ["about"]);

    [Fact]
    public Task Unknown_command() => Check("usage-error", null, ["instal"]);
}
