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
        if (!Directory.Exists(temp))
        {
            return; // a test skipped before it arranged anything
        }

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

    private Process Start(params string[] args) => Start(args, null);

    /// <summary>Starts the host with extra environment variables (RELIGHT_E2E_TRACE, _FAIL_AT, _HOLD_AT: see its Program.cs).</summary>
    private Process Start(string[] args, Dictionary<string, string>? environment)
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
        foreach (var (name, value) in environment ?? [])
        {
            start.Environment[name] = value;
        }

        return Process.Start(start)!;
    }

    private Task<(int Exit, string Out, string Error)> Run(params string[] args) => Run(args, null);

    private async Task<(int Exit, string Out, string Error)> Run(string[] args, Dictionary<string, string>? environment)
    {
        using var process = Start(args, environment);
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
        Assert.Equal("~ HIGHDPIAWARE", Tree().Single(e => e.Key.StartsWith("registry:", StringComparison.Ordinal) && e.Key.EndsWith("swkotor.exe", StringComparison.Ordinal)).Value);
        Assert.Equal(0, (await Run("install", "--yes")).Exit);              // again: nothing to do

        // Change options in two steps, as a user would.
        Assert.Equal(0, (await Run("install", "--yes", "--resolution", "1920x1200", "--crash-fixes", "off")).Exit);
        Assert.Equal(FakeGame.Ini.Replace("Width=1280", "Width=1920", StringComparison.Ordinal).Replace("Height=960", "Height=1200", StringComparison.Ordinal), await File.ReadAllTextAsync(Path.Combine(game, "swkotor.ini"), TestContext.Current.CancellationToken));
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=0\r\nwidth=1920\r\nheight=1200\r\n", await File.ReadAllTextAsync(Path.Combine(game, "relight", "relight.cfg"), TestContext.Current.CancellationToken));
        Assert.Equal(0, (await Run("install", "--yes", "--ui-scale", "auto")).Exit);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=0\r\nwidth=1920\r\nheight=1200\r\nui=2\r\nuifonts=1\r\nuirows=1\r\n", await File.ReadAllTextAsync(Path.Combine(game, "relight", "relight.cfg"), TestContext.Current.CancellationToken));

        // The game is started (the loader would write its log), then Steam's file check puts its own file back.
        await File.WriteAllTextAsync(Path.Combine(game, "relight", "relight.log"), "relight-loader 3 strikes=0 ui=on\r\nk1dc loaded\r\ngate reached\r\napplying\r\nmemfix off\r\nwide applied 1920x1200\r\ndone\r\nhealthy\r\n\r\nexit\r\n", TestContext.Current.CancellationToken);
        File.Copy(Path.Combine(game, "relight_bink.dll"), Path.Combine(game, "binkw32.dll"), overwrite: true);
        Assert.Equal("RevertedBySteam", await Status());
        Assert.Equal(1, (await Run("verify")).Exit);
        Assert.Equal(0, (await Run("install", "--yes")).Exit);              // repair
        Assert.Equal("Installed", await Status());
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=0\r\nwidth=1920\r\nheight=1200\r\nui=2\r\nuifonts=1\r\nuirows=1\r\n", await File.ReadAllTextAsync(Path.Combine(game, "relight", "relight.cfg"), TestContext.Current.CancellationToken)); // the repair kept the choices

        // A report on the way: it changes nothing in the game folder.
        var installed = Tree();
        var report = Path.Combine(temp, "report.zip");
        Assert.Equal(0, (await Run("report", "--output", report)).Exit);
        await using (var zip = await System.IO.Compression.ZipFile.OpenReadAsync(report, TestContext.Current.CancellationToken))
        {
            Assert.Equal(
                ["about.txt", "status.json", "doctor.json", "verify.json", "game/relight.log", "game/relight.cfg", "relight/journal.json"], // no windows-record.txt: the host has no crash record
                zip.Entries.Select(e => e.FullName).Where(n => !n.StartsWith("relight/relight-", StringComparison.Ordinal)));
            Assert.Single(zip.Entries, e => e.FullName.StartsWith("relight/relight-", StringComparison.Ordinal)); // today's log of the tool
        }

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
        Arrange(prepare: AddSaves);
        var before = Tree();

        // The host stops at the first file of the copy and waits there for the signal: no race with a fast disk.
        using var process = Start(["install", "--yes"], new() { ["RELIGHT_E2E_HOLD_AT"] = "copy " });
        process.StandardInput.Close();
        var output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var held = false;
        string? line;
        var errors = new List<string>();
        while ((line = await process.StandardError.ReadLineAsync(TestContext.Current.CancellationToken)) is not null)
        {
            errors.Add(line);
            if (!held && line.StartsWith("relight-e2e: held at", StringComparison.Ordinal))
            {
                held = true;
                using var kill = Process.Start("kill", ["-INT", process.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)]);
                await kill.WaitForExitAsync(TestContext.Current.CancellationToken);
            }
        }

        await process.WaitForExitAsync(TestContext.Current.CancellationToken);

        Assert.True(held, "The copy of the saves was never reached: " + string.Join(" | ", errors));
        Assert.Equal(130, process.ExitCode);
        Assert.Contains("Nothing in the game folder was changed", await output, StringComparison.Ordinal);
        Assert.Equal(before, Tree());
        Assert.False(Directory.Exists(Path.Combine(home, "games")) && Directory.EnumerateFiles(Path.Combine(home, "games"), "*", SearchOption.AllDirectories).Any());
        Assert.Equal("NotInstalled", await Status());
        Assert.Equal(0, (await Run("install", "--yes")).Exit); // and the next try goes through
        Assert.Equal(0, (await Run("restore", "--purge", "--delete-saves-backup", "--yes")).Exit);
        Assert.Equal(before, Tree());
    }

    [Theory]
    [InlineData("copy ", "the first file of the saves copy, before the record or the game folder")]
    [InlineData("binkw32.dll.relight-new -> ", "the swap of binkw32.dll, the last change in the game folder")]
    public async Task A_process_killed_at_a_write_is_finished_by_running_it_again(string at, string moment)
    {
        Arrange(prepare: AddSaves);
        var before = Tree();

        // Number the writes of a clean install, then put the PC back as it was.
        var trace = Path.Combine(temp, "trace.txt");
        Assert.Equal(0, (await Run(["install", "--yes"], new() { ["RELIGHT_E2E_TRACE"] = trace })).Exit);
        Assert.Equal(0, (await Run("restore", "--purge", "--delete-saves-backup", "--yes")).Exit);
        Assert.Equal(before, Tree());
        var operation = (await File.ReadAllLinesAsync(trace, TestContext.Current.CancellationToken)).First(l => l.Contains(at, StringComparison.Ordinal));
        var kill = operation[..operation.IndexOf(' ', StringComparison.Ordinal)];

        // The same install, killed just before that write: the process dies there and then.
        var killed = await Run(["install", "--yes"], new() { ["RELIGHT_E2E_FAIL_AT"] = kill });
        Assert.NotEqual(0, killed.Exit);
        Assert.Contains($"relight-e2e: killed at {kill} {operation.Split(' ')[1]} ", killed.Error, StringComparison.Ordinal); // the paths hold the time
        var bink = await File.ReadAllBytesAsync(Path.Combine(game, "binkw32.dll"), TestContext.Current.CancellationToken);
        var kept = Path.Combine(game, "relight_bink.dll");
        var keptBytes = File.Exists(kept) ? await File.ReadAllBytesAsync(kept, TestContext.Current.CancellationToken) : [];
        Assert.True(bink.AsSpan().SequenceEqual(FakeDll.Original()) || keptBytes.AsSpan().SequenceEqual(FakeDll.Original()), $"killed at {moment}: the game could not start");

        // A second run finishes it, and the way out still leads back to the start.
        Assert.Equal(0, (await Run("install", "--yes")).Exit);
        Assert.Equal("Installed", await Status());
        Assert.Equal(0, (await Run("restore", "--purge", "--delete-saves-backup", "--yes")).Exit);
        Assert.Equal(before, Tree());
    }

    private static void AddSaves(FakeGame fake)
    {
        for (var i = 2; i <= 5; i++)
        {
            fake.Add($"saves/00000{i} - Game{i}/SAVEGAME.sav", "save " + i);
        }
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
        Assert.Equal(0, (await Run("doctor")).Exit);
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
        Arrange(prepare: AddSaves);

        // The first install stops at the copy of the saves, holding the lock, until it is let go.
        using var first = Start(["install", "--yes"], new() { ["RELIGHT_E2E_HOLD_AT"] = "copy " });
        first.StandardInput.Close();
        var firstOut = first.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        string? line;
        (int Exit, string Out, string Error)? second = null;
        while ((line = await first.StandardError.ReadLineAsync(TestContext.Current.CancellationToken)) is not null)
        {
            if (second is null && line.StartsWith("relight-e2e: held at", StringComparison.Ordinal))
            {
                second = await Run("install", "--yes"); // a change, so it needs the lock ("nothing to do" never asks for it)
                await File.WriteAllTextAsync(Path.Combine(pc, "release"), string.Empty, TestContext.Current.CancellationToken);
            }
        }

        await first.WaitForExitAsync(TestContext.Current.CancellationToken);
        await firstOut;
        File.Delete(Path.Combine(pc, "release"));

        Assert.NotNull(second);
        Assert.Equal(3, second.Value.Exit);
        Assert.Contains("Another Relight is working", second.Value.Error, StringComparison.Ordinal);
        Assert.Equal(0, first.ExitCode);
        Assert.Equal("Installed", await Status());
    }
}
