using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Relight.TestKit;

namespace Relight.E2E;

/// <summary>What one run of a program gave: its exit code and what it wrote to stdout and stderr.</summary>
internal sealed record Ran(int Exit, string Out, string Error)
{
    /// <summary>The whole JSON document on stdout (a result or an error object).</summary>
    public JsonElement Root
    {
        get
        {
            try
            {
                using var document = JsonDocument.Parse(Out);
                return document.RootElement.Clone();
            }
            catch (JsonException e)
            {
                throw new Xunit.Sdk.XunitException($"stdout is not one JSON document ({e.Message}); exit {Exit}; stdout: {Out}; stderr: {Error}");
            }
        }
    }

    /// <summary>The "result" of a command run with --json.</summary>
    public JsonElement Result => Root.GetProperty("result");

    /// <summary>The check with this id of doctor --json or verify --json; null when there is no such row.</summary>
    public JsonElement? Check(string id)
    {
        var found = Result.GetProperty("checks").EnumerateArray().Where(c => c.GetProperty("id").GetString() == id).ToList();
        Assert.True(found.Count <= 1, $"The check {id} is there {found.Count} times.");
        return found.Count == 0 ? null : found[0];
    }

    /// <summary>The status ("Pass", "Warn", "Fail", "Skip") and detail of a check that must be there.</summary>
    public (string Status, string Detail) Row(string id)
    {
        var check = Check(id) ?? throw new Xunit.Sdk.XunitException($"There is no check {id} in: {Out}");
        return (check.GetProperty("status").GetString()!, check.GetProperty("detail").GetString()!);
    }

    /// <summary>The texts of an array of strings in the result of a changing command ("notes", "refusals", "done", "problems").</summary>
    public List<string> Texts(string property) => [.. Result.GetProperty(property).EnumerateArray().Select(e => e.GetString()!)];

    /// <summary>The steps of the plan of a changing command, each as shown: "(already so)" steps marked with "=".</summary>
    public List<string> Plan() => [.. Result.GetProperty("plan").EnumerateArray().Select(s => (s.GetProperty("alreadyDone").GetBoolean() ? "= " : "+ ") + s.GetProperty("text").GetString())];
}

/// <summary>
/// A pretend PC in a real temporary folder, and the two programs the end-to-end tests run against it: the real,
/// built `relight` (which finds the game through Steam's files and, rightly, does not know the made-up exe), and the
/// test host (tests/Relight.E2E.Host), the same command line with a game it may change. Every command is a new
/// process that reads what the last one left on disk. Disposing removes the folder.
/// </summary>
internal sealed class SimulatedPc(string name) : IDisposable
{
    /// <summary>The temporary folder everything of this PC is in.</summary>
    public string Temp { get; } = Path.Combine(Path.GetTempPath(), name + "-" + Guid.NewGuid().ToString("N"));

    /// <summary>The pretend PC's disk: Steam with the game, and the host's registry, screen and marker files.</summary>
    public string Pc { get; private set; } = string.Empty;

    /// <summary>Relight's data folder (RELIGHT_HOME).</summary>
    public string Home { get; private set; } = string.Empty;

    /// <summary>The game folder.</summary>
    public string Game { get; private set; } = string.Empty;

    /// <summary>The Steam folder of the pretend PC.</summary>
    public string SteamRoot => Path.Combine(Pc, "Steam");

    /// <summary>Environment variables every program run on this PC gets, on top of the ones a run names itself.</summary>
    public Dictionary<string, string> Environment { get; } = [];

    public void Dispose()
    {
        if (!Directory.Exists(Temp))
        {
            return; // a test skipped before it arranged anything
        }

        foreach (var file in Directory.EnumerateFiles(Temp, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(Temp, recursive: true);
    }

    /// <summary>Writes a made-up game to the disk, under a folder of this PC ("pc" unless a test wants an odd path).</summary>
    public FakeGame Arrange(string under = "pc", Action<FakeGame>? prepare = null, FakeGameOptions? options = null)
    {
        var fake = FakeGame.Create(options);
        prepare?.Invoke(fake);
        Pc = Path.Combine(Temp, under);
        Game = fake.WriteToDisk(Pc);
        Home = Path.Combine(Temp, "home");
        RewriteLibraryList(fake);
        return fake;
    }

    /// <summary>The library list holds the fake disk's paths; point it at the real temporary folder.</summary>
    private void RewriteLibraryList(FakeGame fake)
    {
        var list = Path.Combine(SteamRoot, "steamapps", "libraryfolders.vdf");
        var escapedFake = fake.Root.Replace("\\", "\\\\", StringComparison.Ordinal);
        var escapedReal = Pc.Replace("\\", "\\\\", StringComparison.Ordinal);
        File.WriteAllText(list, File.ReadAllText(list).Replace(escapedFake, escapedReal, StringComparison.Ordinal));
    }

    /// <summary>The path of a file in the game folder (forward slashes are fine).</summary>
    public string InGame(string relative) => Path.Combine(Game, relative.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>The loader's settings file as it is on disk.</summary>
    public string Cfg() => File.ReadAllText(InGame("relight/relight.cfg"));

    /// <summary>Writes a file in the game folder, as the game, a player or another program would.</summary>
    public void Write(string relative, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(InGame(relative))!);
        File.WriteAllText(InGame(relative), text);
    }

    /// <summary>The game was started and closed: the loader left this log, and the graphics fix its own.</summary>
    public void Played(string loaderLog)
    {
        Write("relight/relight.log", loaderLog);
        Write("logs/K1DriverCompat.log", LoaderLog.FixLog);
    }

    /// <summary>What Steam's "Verify integrity of game files" does: the game's own video library comes back, extra files stay.</summary>
    public void SteamVerify() => File.WriteAllBytes(InGame("binkw32.dll"), FakeDll.Original());

    /// <summary>Gives the PC these graphics adapters (the host reads them from its machine-wide registry file).</summary>
    public void GraphicsCards(params FakeGraphicsCard[] cards) =>
        File.WriteAllText(Path.Combine(Pc, "machine-registry.json"), JsonSerializer.Serialize(FakeGraphicsCard.MachineRegistry(cards)));

    /// <summary>Connects another screen: its modes as "2560x1440@60", the first the one it runs at now (the host adds the small 4:3 ones).</summary>
    public void Screen(params string[] modes) => File.WriteAllLines(Path.Combine(Pc, "screen.txt"), modes);

    /// <summary>Sets a value of the per-user registry before the tool runs (the host keeps that registry in a file).</summary>
    public void Registry(string keyPath, string valueName, string value)
    {
        var file = Path.Combine(Pc, "registry.json");
        var all = File.Exists(file) ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file)) ?? [] : [];
        all[keyPath + "|" + valueName] = value;
        File.WriteAllText(file, JsonSerializer.Serialize(all.OrderBy(v => v.Key, StringComparer.Ordinal).ToDictionary()));
    }

    /// <summary>The folder that tells the host what a start of the game does (its ScriptedGame); outside the pretend PC's disk.</summary>
    private string GameScript => Path.Combine(Temp, "game-script");

    /// <summary>
    /// From now on this PC can start the game, and a start does this: the loader leaves <paramref name="loaderLog"/>
    /// (and the graphics fix its own log), the game is there while `run` looks <paramref name="looks"/> times (0: it
    /// never appears), and, with <paramref name="seconds"/>, its process can be held, lived that long and ended with
    /// <paramref name="exitCode"/>. With <paramref name="cannotStart"/>, Windows fails to start it with that message.
    /// </summary>
    public void GameStarts(string? loaderLog = null, int looks = 0, double? seconds = null, uint exitCode = 0, string? cannotStart = null)
    {
        if (Directory.Exists(GameScript))
        {
            Directory.Delete(GameScript, recursive: true);
        }

        Directory.CreateDirectory(Path.Combine(GameScript, "writes", "relight"));
        Directory.CreateDirectory(Path.Combine(GameScript, "writes", "logs"));
        if (loaderLog is not null)
        {
            File.WriteAllText(Path.Combine(GameScript, "writes", "relight", "relight.log"), loaderLog);
            File.WriteAllText(Path.Combine(GameScript, "writes", "logs", "K1DriverCompat.log"), LoaderLog.FixLog);
        }

        if (looks > 0)
        {
            File.WriteAllText(Path.Combine(GameScript, "runs.txt"), FormattableString.Invariant($"{looks}") + (seconds is { } lived ? FormattableString.Invariant($" {lived} {exitCode}") : string.Empty));
        }

        if (cannotStart is not null)
        {
            File.WriteAllText(Path.Combine(GameScript, "cannot-start.txt"), cannotStart);
        }

        Environment["RELIGHT_E2E_GAME"] = GameScript;
    }

    /// <summary>Every start of the game asked for so far, as the host noted it: "steam 32370 FOLDER" or "direct FOLDER".</summary>
    public string[] Started()
    {
        var file = Path.Combine(GameScript, "started.txt");
        return File.Exists(file) ? File.ReadAllLines(file) : [];
    }

    /// <summary>True while the game counts as running on this PC (the host's marker file).</summary>
    public bool GameRunning
    {
        get => File.Exists(Path.Combine(Pc, "game-running"));
        set
        {
            if (value)
            {
                File.WriteAllText(Path.Combine(Pc, "game-running"), string.Empty);
            }
            else
            {
                File.Delete(Path.Combine(Pc, "game-running"));
            }
        }
    }

    /// <summary>
    /// Puts a second copy of the game into another Steam library of this PC, with its manifest and its line in Steam's
    /// library list: Steam then has the game twice. Returns the second copy's folder.
    /// </summary>
    public string SecondCopyInAnotherLibrary()
    {
        var library = Path.Combine(Pc, "Games", "SteamLibrary");
        var copy = Path.Combine(library, "steamapps", "common", "swkotor");
        foreach (var file in Directory.GetFiles(Game, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(copy, Path.GetRelativePath(Game, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }

        File.Copy(Path.Combine(SteamRoot, "steamapps", "appmanifest_32370.acf"), Path.Combine(library, "steamapps", "appmanifest_32370.acf"));
        var list = Path.Combine(SteamRoot, "steamapps", "libraryfolders.vdf");
        var text = File.ReadAllText(list);
        var end = text.LastIndexOf('}');
        File.WriteAllText(list, text[..end] + "\t\"1\"\n\t{\n\t\t\"path\"\t\t\"" + library.Replace("\\", "\\\\", StringComparison.Ordinal) + "\"\n\t\t\"apps\"\n\t\t{\n\t\t\t\"32370\"\t\t\"1\"\n\t\t}\n\t}\n}\n");
        return copy;
    }

    /// <summary>Starts the host with --game-dir and extra environment variables (RELIGHT_E2E_TRACE, _FAIL_AT, _HOLD_AT: see its Program.cs).</summary>
    public Process Start(string[] args, Dictionary<string, string>? environment = null, bool gameDir = true)
    {
        var start = Program(Programs.PathOf("relight-e2e-host"), gameDir ? [.. args, "--game-dir", Game] : args, environment);
        start.RedirectStandardInput = true;
        start.Environment["RELIGHT_E2E_PC"] = Pc;
        start.Environment["NO_COLOR"] = "1";
        return Process.Start(start)!;
    }

    /// <summary>Runs the host on the game folder (--game-dir) and waits for it.</summary>
    public Task<Ran> Run(params string[] args) => Run(args, null);

    /// <summary>Runs the host and waits for it; without <paramref name="gameDir"/> it looks for the game itself (set RELIGHT_STEAM_ROOT).</summary>
    public async Task<Ran> Run(string[] args, Dictionary<string, string>? environment, bool gameDir = true)
    {
        using var process = Start(args, environment, gameDir);
        process.StandardInput.Close();
        return await Finished(process);
    }

    /// <summary>Runs the real, built relight, which finds the game through this PC's Steam files.</summary>
    public async Task<Ran> Relight(params string[] args)
    {
        // On Windows the real program also asks the real registry for Steam. A command that changes something may go
        // looking only while this PC's made-up game is there: the real program refuses that one (it does not know its
        // exe), and refuses to choose between it and another. Without it, it could find a real game and change it.
        string[] changing = ["install", "uninstall", "restore", "run"];
        if (OperatingSystem.IsWindows() && args.Any(changing.Contains) && !args.Contains("--game-dir") && !File.Exists(InGame("swkotor.exe")))
        {
            throw new InvalidOperationException("The real relight would look for a game through the real registry here. Name a folder with --game-dir.");
        }

        var start = Program(Programs.PathOf("relight"), args, null);
        start.Environment["RELIGHT_STEAM_ROOT"] = SteamRoot;
        start.Environment.Remove("NO_COLOR");
        using var process = Process.Start(start)!;
        return await Finished(process);
    }

    private ProcessStartInfo Program(string path, string[] args, Dictionary<string, string>? environment)
    {
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        start.ArgumentList.Add(path);
        foreach (var arg in args)
        {
            start.ArgumentList.Add(arg);
        }

        start.Environment["RELIGHT_HOME"] = Home;
        start.Environment["ProgramFiles(x86)"] = Path.Combine(Temp, "no-program-files"); // Steam's usual place is not looked into: only this PC's Steam counts
        foreach (var (variable, value) in Environment.Concat(environment ?? []))
        {
            start.Environment[variable] = value;
        }

        return start;
    }

    private static async Task<Ran> Finished(Process process)
    {
        var output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var error = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        return new Ran(process.ExitCode, await output, await error);
    }

    /// <summary>Relight's state for the game ("Installed", "NotInstalled", "RevertedBySteam", ...), from the host's status --json.</summary>
    public async Task<string> Status()
    {
        var status = await Run("status", "--json");
        Assert.Equal(0, status.Exit);
        return status.Result.GetProperty("relight").GetProperty("status").GetString()!;
    }

    /// <summary>Every file under the pretend PC with its fingerprint and attributes, every folder, and the registry file's content.</summary>
    public SortedDictionary<string, string> Tree()
    {
        var all = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var folder in Directory.EnumerateDirectories(Pc, "*", SearchOption.AllDirectories))
        {
            all["dir:" + Path.GetRelativePath(Pc, folder)] = "dir";
        }

        foreach (var file in Directory.EnumerateFiles(Pc, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(Pc, file);
            if (relative == "registry.json")
            {
                var values = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file)) ?? [];
                foreach (var (key, value) in values)
                {
                    all["registry:" + key] = value;
                }

                continue;
            }

            all[relative] = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))) + (File.GetAttributes(file).HasFlag(FileAttributes.ReadOnly) ? " read-only" : string.Empty);
        }

        return all;
    }

    /// <summary>Every file in Relight's data folder, by its path from there (forward slashes); empty when the folder is gone.</summary>
    public List<string> HomeFiles() => !Directory.Exists(Home) ? [] :
        [.. Directory.EnumerateFiles(Home, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(Home, f).Replace('\\', '/')).Order(StringComparer.Ordinal)];

    /// <summary>Relight's folder for this game in its data folder (games/&lt;id&gt;): there is one once something was installed.</summary>
    public string GameData() => Directory.GetDirectories(Path.Combine(Home, "games")).Single();
}
