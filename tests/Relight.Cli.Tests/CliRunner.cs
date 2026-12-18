using Relight.TestKit;

namespace Relight.Cli.Tests;

/// <summary>The result of running one command line in-process.</summary>
public sealed record CliResult(int ExitCode, string Out, string Error);

/// <summary>Runs the real command line against a fake PC, without starting a process.</summary>
public static partial class CliRunner
{
    public const string Version = "0.0.0-test";

    public static async Task<CliResult> Run(FakeGame game, string[] args, bool terminal = false, bool forceColor = false, string? typed = null, bool ownWindow = false, System.IO.Abstractions.IFileSystem? files = null, int? width = 100)
    {
        using var input = new StringReader(typed ?? string.Empty);
        using var output = new StringWriter();
        using var error = new StringWriter();
        var host = new AppHost(
            output,
            error,
            files ?? game.Files,
            game.Registry,
            game.Processes,
            game.Environment,
            game.Profiles,
            game.Clock,     // the pretend PC's clock: the real one unless the test set another (T7)
            Version,
            OutIsTerminal: terminal,
            game.Payload,
            game.Lock,
            input,
            InIsTerminal: typed is not null,
            game.Display,
            Width: width,   // null: as a run whose output goes to a file or a pipe, with no width given
            ForceColor: forceColor,
            OwnWindow: ownWindow,
            Cancel: game.Stop,
            Crashes: game.Crashes,
            Launcher: game.Launcher,
            Token: game.Token,
            Folders: game.Folders,
            Escapes: game.Escapes,
            Delay: (_, stop) =>
            {
                stop.ThrowIfCancellationRequested();
                game.OnWait?.Invoke();
                return Task.CompletedTask;
            });

        var exit = await RelightApp.RunAsync(args, host, TestContext.Current.CancellationToken);
        return new CliResult(exit, Clean(output.ToString(), game), Clean(error.ToString(), game));
    }

    // The data folder's name is derived from the game path, which differs per OS; the saves backup carries the time.
    [System.Text.RegularExpressions.GeneratedRegex("games[/\\\\][0-9A-F]{16}")]
    private static partial System.Text.RegularExpressions.Regex IdPattern();

    [System.Text.RegularExpressions.GeneratedRegex("saves-[0-9]{8}-[0-9]{6}")]
    private static partial System.Text.RegularExpressions.Regex StampPattern();

    // A set of logs kept by a removal is named by its UTC time (M13 LOG-KEEP).
    [System.Text.RegularExpressions.GeneratedRegex("kept-logs/[0-9]{8}-[0-9]{6}")]
    private static partial System.Text.RegularExpressions.Regex KeptStampPattern();

    /// <summary>Makes output the same on every OS: one name for the fake disk, forward slashes, no trailing spaces.</summary>
    private static string Clean(string text, FakeGame game)
    {
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace(game.Root, "{PC}", StringComparison.Ordinal)
            .Split('\n')
            .Select(line => line.Contains("{PC}", StringComparison.Ordinal) ? line.Replace('\\', '/') : line)
            .Select(line => IdPattern().Replace(line, "games/{id}"))
            .Select(line => StampPattern().Replace(line, "saves-{time}"))
            .Select(line => KeptStampPattern().Replace(line, "kept-logs/{time}"))
            .Select(line => line.TrimEnd());
        return string.Join('\n', lines);
    }
}
