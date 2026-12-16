using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Relight.E2E;

/// <summary>
/// The console's code page around a run of the real program (M5e/confirm, H-C36 console): on Windows the code page is
/// the console's, shared with the shell that started Relight, and Relight switches it to UTF-8 for its run only.
/// ConsoleEncodingTests prove the put-back against a stub; only a real console shows the code page itself. Windows only.
/// NOT RUN YET: written on the Mac on 2026-12-16; the first run is CI's Windows lane (eng/verify.ps1) in January 2027.
/// </summary>
public sealed partial class WindowsConsoleTests : IDisposable
{
    private readonly string temp = Path.Combine(Path.GetTempPath(), "relight-console-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(temp))
        {
            Directory.Delete(temp, recursive: true);
        }
    }

    [Fact]
    public async Task The_console_code_page_is_the_same_after_a_run_as_before_it()
    {
        // Proves: `chcp` says the same code page before and after a run of relight in one console, as a user sees it in
        // cmd (fb5774d: Program.cs used to leave it at 65001, UTF-8). cmd gets a console of its own (no window), sets
        // code page 437, says it, runs relight, says its exit code and the code page again. relight's output goes to
        // nul: Console.OutputEncoding is the console's code page even then. Not run yet (January 2027, CI's Windows lane).
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The console code page (chcp) is Windows' own; ConsoleEncodingTests cover the put-back everywhere.");
        Directory.CreateDirectory(temp);
        var script = Path.Combine(temp, "around.cmd");
        File.WriteAllLines(script,
        [
            "@echo off",
            "setlocal EnableDelayedExpansion",
            "chcp 437 >nul",
            "chcp",
            $"dotnet \"{Programs.PathOf("relight")}\" about >nul 2>&1",
            "echo exit=!errorlevel!",
            "chcp",
        ]);
        var start = new ProcessStartInfo("cmd.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in new[] { "/d", "/c", script })
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment["RELIGHT_HOME"] = Path.Combine(temp, "home"); // the run's own data folder, never the machine's
        start.Environment["NO_COLOR"] = "1";

        using var cmd = Process.Start(start)!;
        var output = cmd.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var error = cmd.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        await cmd.WaitForExitAsync(TestContext.Current.CancellationToken);
        var said = await output + await error;

        Assert.Contains("exit=0", said, StringComparison.Ordinal);
        Assert.Equal([437, 437], CodePages(said));
    }

    /// <summary>The code pages chcp printed, in order. Its words are in the system's language; the number ends the line.</summary>
    internal static int[] CodePages(string said) =>
        [.. said.Split('\n').Select(line => ChcpLine().Match(line.Trim())).Where(m => m.Success).Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture))];

    [GeneratedRegex(@"^\D*:\s*(\d+)\.?$")]
    private static partial Regex ChcpLine();
}
