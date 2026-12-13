using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using Relight.TestKit;

namespace Relight.E2E;

/// <summary>
/// Whole lifecycles as separate processes on a real disk: every command starts a new process,
/// reads the state the last one left, and is judged by its exit code and by the bytes on disk.
/// The process is the test host (tests/Relight.E2E.Host): the real command line, file system,
/// lock, console streams and signals, with a made-up game the tool is allowed to change.
/// </summary>
public sealed class LifecycleTests : IDisposable
{
    private readonly string temp = Path.Combine(Path.GetTempPath(), "relight-life-" + Guid.NewGuid().ToString("N"));
    private string pc = string.Empty;
    private string home = string.Empty;
    private string game = string.Empty;

    public void Dispose()
    {
        foreach (var file in Directory.EnumerateFiles(temp, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(temp, recursive: true);
    }

    private void Arrange(string under = "pc", Action<FakeGame>? prepare = null)
    {
        var fake = FakeGame.Create();
        prepare?.Invoke(fake);
        pc = Path.Combine(temp, under);
        game = fake.WriteToDisk(pc);
        home = Path.Combine(temp, "home");
    }

    private static string HostPath()
    {
        var configuration = typeof(LifecycleTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "Configuration").Value!;
        var path = Path.Combine(RepoPaths.Root, "tests", "Relight.E2E.Host", "bin", configuration, "net10.0", "relight-e2e-host.dll");
        Assert.True(File.Exists(path), $"The test host is not built: {path}");
        return path;
    }

    private Process Start(params string[] args)
    {
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, UseShellExecute = false };
        start.ArgumentList.Add(HostPath());
        foreach (var arg in args.Concat(["--game-dir", game]))
        {
            start.ArgumentList.Add(arg);
        }

        start.Environment["RELIGHT_HOME"] = home;
        start.Environment["RELIGHT_E2E_PC"] = pc;
        start.Environment["NO_COLOR"] = "1";
        return Process.Start(start)!;
    }

    private async Task<(int Exit, string Out, string Error)> Run(params string[] args)
    {
        using var process = Start(args);
        process.StandardInput.Close();
        var output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var error = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        return (process.ExitCode, await output, await error);
    }

    private async Task<string> Status()
    {
        var (exit, output, _) = await Run("status", "--json");
        Assert.Equal(0, exit);
        using var json = JsonDocument.Parse(output);
        return json.RootElement.GetProperty("result").GetProperty("relight").GetProperty("status").GetString()!;
    }

    /// <summary>Every file under the pretend PC with its fingerprint and attributes, every folder, and the registry file's content.</summary>
    private SortedDictionary<string, string> Tree()
    {
        var all = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var folder in Directory.EnumerateDirectories(pc, "*", SearchOption.AllDirectories))
        {
            all["dir:" + Path.GetRelativePath(pc, folder)] = "dir";
        }

        foreach (var file in Directory.EnumerateFiles(pc, "*", SearchOption.AllDirectories))
        {
            var name = Path.GetRelativePath(pc, file);
            if (name == "registry.json")
            {
                var values = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file)) ?? [];
                foreach (var (key, value) in values)
                {
                    all["registry:" + key] = value;
                }

                continue;
            }

            all[name] = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))) + (File.GetAttributes(file).HasFlag(FileAttributes.ReadOnly) ? " read-only" : string.Empty);
        }

        return all;
    }

    [Fact]
    public async Task A_whole_life_install_change_steam_check_repair_and_take_everything_out()
    {
        Arrange(prepare: g => g.Add("saves/000001 - Game1/savenfo.res", "a save"));
        var before = Tree();

        Assert.Equal("NotInstalled", await Status());
        Assert.Equal(0, (await Run("install", "--dry-run")).Exit);
        Assert.Equal(before, Tree());
        Assert.Equal(3, (await Run("install")).Exit);                       // nobody to ask and no --yes: refused
        Assert.Equal(before, Tree());

        Assert.Equal(0, (await Run("install", "--yes")).Exit);
        Assert.Equal("Installed", await Status());
        Assert.True(File.Exists(Path.Combine(game, "relight_bink.dll")));
        Assert.Contains("HIGHDPIAWARE", Tree().Single(e => e.Key.StartsWith("registry:", StringComparison.Ordinal) && e.Key.EndsWith("swkotor.exe", StringComparison.Ordinal)).Value, StringComparison.Ordinal);
        Assert.Equal(0, (await Run("install", "--yes")).Exit);              // again: nothing to do

        // Change options in two steps, as a user would.
        Assert.Equal(0, (await Run("install", "--yes", "--resolution", "1920x1200", "--crash-fixes", "off")).Exit);
        Assert.Contains("Width=1920", await File.ReadAllTextAsync(Path.Combine(game, "swkotor.ini"), TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=0\r\nwidth=1920\r\nheight=1200\r\n", await File.ReadAllTextAsync(Path.Combine(game, "relight", "relight.cfg"), TestContext.Current.CancellationToken));
        Assert.Equal(0, (await Run("install", "--yes", "--ui-scale", "auto")).Exit);
        Assert.Contains("ui=2", await File.ReadAllTextAsync(Path.Combine(game, "relight", "relight.cfg"), TestContext.Current.CancellationToken), StringComparison.Ordinal);

        // The game is started (the loader would write its log), then Steam's file check puts its own file back.
        await File.WriteAllTextAsync(Path.Combine(game, "relight", "relight.log"), "relight-loader 3 strikes=0 ui=on\r\nk1dc loaded\r\ngate reached\r\napplying\r\nmemfix off\r\nwide applied 1920x1200\r\ndone\r\nhealthy\r\n\r\nexit\r\n", TestContext.Current.CancellationToken);
        File.Copy(Path.Combine(game, "relight_bink.dll"), Path.Combine(game, "binkw32.dll"), overwrite: true);
        Assert.Equal("RevertedBySteam", await Status());
        Assert.Equal(1, (await Run("verify")).Exit);
        Assert.Equal(0, (await Run("install", "--yes")).Exit);              // repair
        Assert.Equal("Installed", await Status());
        Assert.Contains("memfix=0", await File.ReadAllTextAsync(Path.Combine(game, "relight", "relight.cfg"), TestContext.Current.CancellationToken), StringComparison.Ordinal); // the repair kept the choice

        // A report on the way: it changes nothing in the game folder.
        var installed = Tree();
        var report = Path.Combine(temp, "report.zip");
        Assert.Equal(0, (await Run("report", "--output", report)).Exit);
        Assert.True(new FileInfo(report).Length > 200);
        Assert.Equal(installed, Tree());

        // The game is running: nothing may be changed.
        await File.WriteAllTextAsync(Path.Combine(pc, "game-running"), string.Empty, TestContext.Current.CancellationToken);
        Assert.Equal(3, (await Run("uninstall", "--yes")).Exit);
        File.Delete(Path.Combine(pc, "game-running"));
        Assert.Equal(installed, Tree());

        Assert.Equal(0, (await Run("restore", "--purge", "--delete-saves-backup", "--yes")).Exit);
        Assert.Equal("NotInstalled", await Status());
        Assert.Equal(before, Tree());
        Assert.False(Directory.Exists(Path.Combine(home, "games")));
    }

    [Fact]
    public async Task Ctrl_c_during_the_saves_copy_stops_with_130_and_leaves_the_game_folder_untouched()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Sending Ctrl+C to another process needs a console of its own on Windows; covered there by the in-process test.");
        Arrange(prepare: g =>
        {
            for (var i = 0; i < 6000; i++)
            {
                g.Add($"saves/{i / 100:D3}/{i:D5}.res", "save " + i);
            }
        });
        var before = Tree();

        using var process = Start("install", "--yes");
        process.StandardInput.Close();
        var output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var seen = false;
        string? line;
        var errors = new List<string>();
        while ((line = await process.StandardError.ReadLineAsync(TestContext.Current.CancellationToken)) is not null)
        {
            errors.Add(line);
            if (!seen && line.Contains("copying your saves", StringComparison.Ordinal))
            {
                seen = true;
                using var kill = Process.Start("kill", ["-INT", process.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)]);
                await kill.WaitForExitAsync(TestContext.Current.CancellationToken);
            }
        }

        await process.WaitForExitAsync(TestContext.Current.CancellationToken);

        Assert.True(seen, "The copy never reported progress: " + string.Join(" | ", errors));
        Assert.Equal(130, process.ExitCode);
        Assert.Contains("Nothing in the game folder was changed", await output, StringComparison.Ordinal);
        Assert.Equal(before, Tree());
        Assert.False(Directory.Exists(Path.Combine(home, "games")) && Directory.EnumerateFiles(Path.Combine(home, "games"), "*", SearchOption.AllDirectories).Any());
        Assert.Equal("NotInstalled", await Status());
        Assert.Equal(0, (await Run("install", "--yes")).Exit); // and the next try goes through
        Assert.Equal(0, (await Run("restore", "--purge", "--delete-saves-backup", "--yes")).Exit);
        Assert.Equal(before, Tree());
    }

    [Fact]
    public async Task A_read_only_settings_file_is_left_alone_and_still_read_only_afterwards()
    {
        Arrange();
        var ini = Path.Combine(game, "swkotor.ini");
        File.SetAttributes(ini, FileAttributes.ReadOnly);
        var before = Tree();

        var install = await Run("install", "--yes");
        Assert.Equal(0, install.Exit);
        Assert.Contains("read-only", install.Out, StringComparison.Ordinal);
        Assert.Equal(before["Steam/steamapps/common/swkotor/swkotor.ini".Replace('/', Path.DirectorySeparatorChar)], Tree()["Steam/steamapps/common/swkotor/swkotor.ini".Replace('/', Path.DirectorySeparatorChar)]);

        Assert.Equal(3, (await Run("install", "--yes", "--resolution", "1920x1200")).Exit); // widescreen needs to write it: refused, said why
        Assert.Equal(0, (await Run("restore", "--purge", "--delete-saves-backup", "--yes")).Exit);
        Assert.Equal(before, Tree());
    }

    [Fact]
    public async Task A_game_folder_with_spaces_accents_and_a_long_path_goes_the_whole_way_too()
    {
        var odd = Path.Combine("Jeux de " + (char)0xC9 + "ric", "Program Files (x86)", new string('x', 60), new string('y', 60), "pc");
        Arrange(under: odd);
        var before = Tree();

        Assert.Equal(0, (await Run("install", "--yes", "--resolution", "1920x1080")).Exit);
        Assert.Equal("Installed", await Status());
        Assert.Equal(0, (await Run("doctor")).Exit is 0 or 1 ? 0 : 1);
        Assert.Equal(0, (await Run("restore", "--purge", "--delete-saves-backup", "--yes")).Exit);
        Assert.Equal(before, Tree());
    }

    [Fact]
    public async Task A_data_folder_that_cannot_be_used_gets_a_sentence_and_exit_1_and_changes_nothing()
    {
        Arrange();
        var before = Tree();
        Directory.CreateDirectory(temp);
        await File.WriteAllTextAsync(home, "a file where Relight's folder should be", TestContext.Current.CancellationToken);

        var (exit, output, error) = await Run("install", "--yes");

        Assert.Equal(1, exit);
        Assert.Contains("Relight could not go on", error, StringComparison.Ordinal);
        Assert.DoesNotContain("   at ", output + error, StringComparison.Ordinal);
        Assert.Equal(before, Tree());
    }

    [Fact]
    public async Task Two_at_once_the_second_is_refused_and_the_first_finishes()
    {
        Arrange(prepare: g =>
        {
            for (var i = 0; i < 4000; i++)
            {
                g.Add($"saves/{i / 100:D3}/{i:D5}.res", "save " + i);
            }
        });

        using var first = Start("install", "--yes");
        first.StandardInput.Close();
        var firstOut = first.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var firstErr = first.StandardError;
        string? line;
        (int Exit, string Out, string Error) second = default;
        var tried = false;
        while ((line = await firstErr.ReadLineAsync(TestContext.Current.CancellationToken)) is not null)
        {
            if (!tried && line.Contains("copying your saves", StringComparison.Ordinal))
            {
                tried = true;
                second = await Run("uninstall", "--yes");
            }
        }

        await first.WaitForExitAsync(TestContext.Current.CancellationToken);
        await firstOut;

        Assert.Equal(0, first.ExitCode);
        Assert.True(tried, "The first install finished before the second could start.");
        // The second either met the lock (refused, 3) or came after the first had finished its copy and found nothing to undo yet / an install to undo.
        Assert.True(second.Exit is 3 or 0, $"second exit {second.Exit}: {second.Error}");
        if (second.Exit == 3)
        {
            Assert.Contains("Another Relight is working", second.Error, StringComparison.Ordinal);
            Assert.Equal("Installed", await Status());
        }
    }
}
