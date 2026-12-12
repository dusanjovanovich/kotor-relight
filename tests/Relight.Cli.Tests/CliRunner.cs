using Relight.TestKit;

namespace Relight.Cli.Tests;

/// <summary>The result of running one command line in-process.</summary>
public sealed record CliResult(int ExitCode, string Out, string Error);

/// <summary>Runs the real command line against a fake PC, without starting a process.</summary>
public static class CliRunner
{
    public const string Version = "0.0.0-test";

    public static async Task<CliResult> Run(FakeGame game, string[] args, bool terminal = false, bool forceColor = false)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var host = new AppHost(
            output,
            error,
            game.Files,
            game.Registry,
            game.Processes,
            game.Environment,
            game.Profiles,
            TimeProvider.System,
            Version,
            OutIsTerminal: terminal,
            Width: 100,
            ForceColor: forceColor);

        var exit = await RelightApp.RunAsync(args, host, TestContext.Current.CancellationToken);
        return new CliResult(exit, Clean(output.ToString(), game), Clean(error.ToString(), game));
    }

    /// <summary>Makes output the same on every OS: one name for the fake disk, forward slashes, no trailing spaces.</summary>
    private static string Clean(string text, FakeGame game)
    {
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace(game.Root, "{PC}", StringComparison.Ordinal)
            .Split('\n')
            .Select(line => line.Contains("{PC}", StringComparison.Ordinal) ? line.Replace('\\', '/') : line)
            .Select(line => line.TrimEnd());
        return string.Join('\n', lines);
    }
}
