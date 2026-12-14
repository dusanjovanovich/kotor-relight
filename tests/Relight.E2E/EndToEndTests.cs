using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using Relight.TestKit;

namespace Relight.E2E;

/// <summary>
/// Runs the real, built program as a separate process against a fake game written to a real
/// temporary folder. This is the closest thing to a user running the tool that works on any OS.
/// The synthetic exe is not a build the shipped profile knows, so here it shows as "Unknown":
/// that is deliberate, there is no switch that teaches the real program new fingerprints.
/// </summary>
public sealed class EndToEndTests : IDisposable
{
    private readonly string temp = Path.Combine(Path.GetTempPath(), "relight-e2e-" + Guid.NewGuid().ToString("N"));
    private readonly string gameFolder;
    private readonly string steamRoot;

    public EndToEndTests()
    {
        var game = FakeGame.Create(new FakeGameOptions { AsiLoader = true });
        gameFolder = game.WriteToDisk(Path.Combine(temp, "pc"));
        steamRoot = Path.Combine(temp, "pc", "Steam");
        RewriteLibraryList(game);
    }

    public void Dispose() => Directory.Delete(temp, recursive: true);

    [Fact]
    public async Task Start_screen_runs_and_exits_zero()
    {
        var (exit, output, error) = await Run();

        Assert.Equal(0, exit);
        Assert.Contains("GET STARTED", output, StringComparison.Ordinal);
        Assert.Empty(error);
    }

    [Fact]
    public async Task Status_finds_the_game_through_the_steam_files_and_reports_json()
    {
        var (exit, output, _) = await Run("status", "--json");

        Assert.Equal(0, exit);
        using var json = JsonDocument.Parse(output);
        var state = json.RootElement.GetProperty("result");
        Assert.Equal("Steam", state.GetProperty("location").GetProperty("source").GetString());
        Assert.Equal(Path.GetFullPath(gameFolder), Path.GetFullPath(state.GetProperty("location").GetProperty("path").GetString()!));
        Assert.Equal("Unknown", state.GetProperty("exe").GetProperty("kind").GetString());
        Assert.Equal(FakeExe.SteamSize, state.GetProperty("exe").GetProperty("size").GetInt64());
        Assert.Contains(state.GetProperty("components").EnumerateArray(), c => c.GetProperty("id").GetString() == "asi-loader");
        Assert.Equal("1280", state.GetProperty("settings").EnumerateArray().First(s => s.GetProperty("key").GetString() == "Width").GetProperty("value").GetString());
    }

    [Fact]
    public async Task Doctor_fails_on_an_exe_it_cannot_identify()
    {
        var (exit, output, _) = await Run("doctor", "--game-dir", gameFolder);

        Assert.Equal(1, exit);
        Assert.Contains("[FAIL] Game exe", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Usage_errors_exit_two_and_write_to_stderr_only()
    {
        var (exit, output, error) = await Run("remove-everything");

        Assert.Equal(2, exit);
        Assert.Empty(output);
        Assert.Contains("remove-everything", error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Piped_output_has_no_colour_codes()
    {
        var (exit, output, _) = await Run("doctor");

        Assert.Equal(1, exit); // the exe is unknown (see Doctor_fails_on_an_exe_it_cannot_identify)
        Assert.DoesNotContain('\u001b', output);
    }

    [Fact]
    public async Task No_command_changes_a_single_byte_of_the_game_or_steam_folders()
    {
        var before = TreeHash();
        var home = Path.Combine(temp, "home");

        // A data folder named by RELIGHT_HOME that is not there yet is not created by a read-only command, not even
        // for its log (final M5e safety L4); one that is there gets the log line and nothing else, no mark.
        foreach (var exists in new[] { false, true })
        {
            if (exists)
            {
                Directory.CreateDirectory(home);
            }

            // Each with its exit code: a crash (70) must not pass as "changed nothing". Doctor fails on the unknown exe.
            foreach (var (args, expected) in new (string[] Args, int Exit)[] { ([], 0), (["status"], 0), (["status", "--json"], 0), (["doctor"], 1), (["doctor", "--json"], 1), (["about"], 0), (["--help"], 0), (["--version"], 0), (["status", "--game-dir", gameFolder], 0) })
            {
                var (exit, _, error) = await Run(args);
                Assert.True(exit == expected, $"relight {string.Join(' ', args)}: exit {exit}, expected {expected}: {error}");
            }

            Assert.Equal(exists, Directory.Exists(home));
        }

        Assert.Equal(before, TreeHash());
        Assert.NotEmpty(Directory.GetFiles(Path.Combine(home, "logs")));
        Assert.Equal(["logs"], Directory.GetFileSystemEntries(home).Select(Path.GetFileName));
    }

    [Fact]
    public async Task The_real_program_refuses_to_change_a_game_it_cannot_identify()
    {
        // The synthetic exe is not in the built-in profile, and nothing can add it: every changing
        // command must refuse, with or without --yes, and leave every byte alone.
        var before = TreeHash();

        foreach (var args in new string[][] { ["install", "--yes"], ["install"], ["install", "--dry-run"], ["install", "--yes", "--json"] })
        {
            var (exit, output, _) = await Run(args);
            Assert.Equal(3, exit);
            Assert.Contains("Relight only changes a game", output, StringComparison.Ordinal); // the line wraps after this
        }

        Assert.Equal(0, (await Run("uninstall", "--yes")).Exit);   // nothing installed: nothing to do
        Assert.Equal(0, (await Run("restore", "--yes")).Exit);
        Assert.Equal(1, (await Run("verify")).Exit);
        Assert.Equal(before, TreeHash());
        Assert.False(Directory.Exists(Path.Combine(temp, "home", "games")));
    }

    private static string ToolPath() => Programs.PathOf("relight");

    private async Task<(int Exit, string Out, string Error)> Run(params string[] args)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        start.ArgumentList.Add(ToolPath());
        foreach (var arg in args)
        {
            start.ArgumentList.Add(arg);
        }

        start.Environment["RELIGHT_HOME"] = Path.Combine(temp, "home");
        start.Environment["RELIGHT_STEAM_ROOT"] = steamRoot;
        start.Environment.Remove("NO_COLOR");

        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var error = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        return (process.ExitCode, await output, await error);
    }

    /// <summary>The library list holds the fake disk's paths; point it at the real temporary folder.</summary>
    private void RewriteLibraryList(FakeGame game)
    {
        var list = Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf");
        var escapedFake = game.Root.Replace("\\", "\\\\", StringComparison.Ordinal);
        var escapedReal = Path.Combine(temp, "pc").Replace("\\", "\\\\", StringComparison.Ordinal);
        File.WriteAllText(list, File.ReadAllText(list).Replace(escapedFake, escapedReal, StringComparison.Ordinal));
    }

    private string TreeHash()
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var file in Directory.GetFiles(Path.Combine(temp, "pc"), "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            sha.AppendData(System.Text.Encoding.UTF8.GetBytes(Path.GetRelativePath(temp, file)));
            sha.AppendData(File.ReadAllBytes(file));
            sha.AppendData(BitConverter.GetBytes(File.GetLastWriteTimeUtc(file).Ticks));
        }

        return Convert.ToHexString(sha.GetHashAndReset());
    }
}
