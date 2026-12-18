using System.IO.Abstractions;
using System.Text;
using System.Text.Json;
using Relight.Cli;
using Relight.Core.Ports;
using Relight.Infrastructure;
using Relight.TestKit;

// The whole tool as a separate process on a real disk, for the end-to-end tests.
//
// The shipped relight.exe only changes a game whose exe it can identify, and nothing can teach it
// another fingerprint: so the real program can never install into a made-up game, and that is
// tested as such (EndToEndTests). To run whole lifecycles as processes anyway, this host wires
// the SAME command line (RelightApp) to the real file system, the real lock and real console
// streams and signals, and replaces only what cannot exist here:
//   - the game profile and payload are the test kit's stand-ins (a made-up exe and loader);
//   - the registry is a JSON file in the pretend PC's folder, so it lasts from one process to the next;
//   - "the game is running" is a marker file;
//   - the machine-wide registry (the graphics adapters) and the screen are two more files in that folder;
//   - starting the game is played from a script (RELIGHT_E2E_GAME), without it the game cannot be started here.
// Environment: RELIGHT_HOME = Relight's data folder; RELIGHT_E2E_PC = the pretend PC's folder. In that folder:
//   registry.json          the per-user registry, written by the tool;
//   machine-registry.json  the machine-wide registry ("key|value name": text), which the tool can only read;
//   screen.txt             the screen's modes, one a line as 2560x1440@60, the first the one it runs at now
//                          (without the file: the test kit's 1920x1200 laptop panel);
//   game-running           the marker.
// Which Relight this process is (an earlier release installs, this one updates):
//   RELIGHT_E2E_VERSION = the tool's version (9.9.9-e2e without it);
//   RELIGHT_E2E_LOADER  = N: the loader it carries is the test kit's stand-in number N, another file than the usual one.
// RELIGHT_E2E_REAL_FOLDERS = 1: on Windows, folders are named by their final path through Windows (a real junction).
// RELIGHT_E2E_GAME = a folder that says what a start of the game does (ScriptedGame, below); no real time passes.
// For the tests of a process that dies or waits half-way (test-only, never in the shipped tool), every
// change to the disk and the registry is counted by the test kit's FaultyFileSystem when one of these is set:
//   RELIGHT_E2E_TRACE   = a file: each operation is appended to it, one line each ("number what path");
//   RELIGHT_E2E_FAIL_AT = N: Environment.FailFast just before operation N (a killed process, a power cut);
//   RELIGHT_E2E_HOLD_AT = text: at the first operation whose line contains the text, "relight-e2e: held at
//                         <line>" goes to stderr and the process waits until Ctrl+C arrives or the file
//                         <pc>/release exists (a deterministic point to signal or race at).
Console.OutputEncoding = Encoding.UTF8;
var pc = Environment.GetEnvironmentVariable("RELIGHT_E2E_PC") ?? throw new InvalidOperationException("RELIGHT_E2E_PC is not set.");
var template = FakeGame.Create();
var registry = new FileRegistry(Path.Combine(pc, "registry.json"), Path.Combine(pc, "machine-registry.json"));
if (int.TryParse(Environment.GetEnvironmentVariable("RELIGHT_E2E_LOADER"), out var loader))
{
    template.Payload.Replace("loader", FakeDll.RelightLoader(loader));
}

var screen = Path.Combine(pc, "screen.txt");
if (File.Exists(screen))
{
    // "2560x1440@60": the size and the refresh rate, at 32-bit colour (the only depth the game uses).
    static DisplayMode Mode(string line)
    {
        var parts = line.Trim().Split('x', '@').Select(p => int.Parse(p, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        return new DisplayMode(parts[0], parts[1], 32, parts[2]);
    }

    var modes = (await File.ReadAllLinesAsync(screen)).Where(l => l.Trim().Length > 0).Select(Mode).ToList();
    template.Display.Connect(modes[0], [.. modes.Skip(1)]);
}

var running = Path.Combine(pc, "game-running");
var game = Environment.GetEnvironmentVariable("RELIGHT_E2E_GAME") is { Length: > 0 } script ? new ScriptedGame(script, running) : null;

using var cancel = Interrupt.OnCtrlC();

IFileSystem files = new FileSystem();
IRegistryStore settings = registry;
var trace = Environment.GetEnvironmentVariable("RELIGHT_E2E_TRACE");
var failAt = int.TryParse(Environment.GetEnvironmentVariable("RELIGHT_E2E_FAIL_AT"), out var number) ? number : (int?)null;
var holdAt = Environment.GetEnvironmentVariable("RELIGHT_E2E_HOLD_AT");
if (trace is not null || failAt is not null || holdAt is not null)
{
    var held = false;
    var faults = new Faults { WindowsRules = false }; // the real disk decides, as it does without this
    faults.Watcher = (operation, line) =>
    {
        if (trace is not null)
        {
            File.AppendAllText(trace, line + "\n");
        }

        if (operation == failAt)
        {
            // Killed, not crashed: FailFast leaves a crash record with the operating system for each of the kill
            // points and costs the crash reporter's time; a kill ends the process as abruptly.
            Console.Error.WriteLine("relight-e2e: killed at " + line);
            Console.Error.Flush();
            System.Diagnostics.Process.GetCurrentProcess().Kill();
            Thread.Sleep(Timeout.Infinite);
        }

        if (!held && holdAt is not null && line.Contains(holdAt, StringComparison.Ordinal))
        {
            held = true;
            Console.Error.WriteLine("relight-e2e: held at " + line);
            Console.Error.Flush();
            var release = Path.Combine(pc, "release");
            var until = DateTime.UtcNow.AddMinutes(1);
            while (!cancel.IsCancellationRequested && !File.Exists(release) && DateTime.UtcNow < until)
            {
                cancel.Token.WaitHandle.WaitOne(20);
            }
        }
    };
    files = new FaultyFileSystem(files, faults);
    settings = new FaultyRegistry(registry, faults);
}

var host = new AppHost(
    Console.Out,
    Console.Error,
    files,
    settings,
    new MarkerProcesses(running, game),
    new SystemEnvironment(),
    template.Profiles,
    TimeProvider.System,
    Environment.GetEnvironmentVariable("RELIGHT_E2E_VERSION") is { Length: > 0 } version ? version : "9.9.9-e2e",
    OutIsTerminal: false,
    template.Payload,
    new FileInstanceLock(),
    Console.In,
    InIsTerminal: false,
    template.Display,
    Token: new SimulatedProcessToken(),
    // RELIGHT_E2E_REAL_FOLDERS=1 on Windows: Windows' own answer for a folder's final path, for the tests with a real
    // junction (RealJunctionTests); elsewhere, and by default, no final path, as on a PC without links.
    Folders: OperatingSystem.IsWindows() && Environment.GetEnvironmentVariable("RELIGHT_E2E_REAL_FOLDERS") == "1" ? new Relight.Infrastructure.Windows.WindowsFolderIdentity() : new SimulatedFolderIdentity(),
    Escapes: new SimulatedConsoleEscapes(),
    Cancel: cancel.Token,
    Launcher: game,
    Delay: game is null ? null : (_, stop) =>
    {
        stop.ThrowIfCancellationRequested();
        game.Look();
        return Task.CompletedTask;
    });

return await RelightApp.RunAsync(args, host, cancel.Token);

/// <summary>A registry kept in a JSON file, so that what one process writes the next one reads.</summary>
internal sealed class FileRegistry(string path, string machinePath) : IRegistryStore
{
    public bool IsSimulated => false;

    public string? ReadString(string keyPath, string valueName) => Load().GetValueOrDefault(keyPath + "|" + valueName);

    /// <summary>The file holds strings only.</summary>
    public RegistryValue ReadValue(string keyPath, string valueName) => ReadString(keyPath, valueName) is { } text ? RegistryValue.Of(text) : RegistryValue.Absent;

    /// <summary>The machine-wide registry is a second file, which a test writes and the tool can only read.</summary>
    public string? ReadMachineString(string keyPath, string valueName) =>
        File.Exists(machinePath) ? new Dictionary<string, string>(JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(machinePath)) ?? [], StringComparer.OrdinalIgnoreCase).GetValueOrDefault(keyPath + "|" + valueName) : null;

    public void WriteString(string keyPath, string valueName, string value)
    {
        var all = Load();
        all[keyPath + "|" + valueName] = value;
        Save(all);
    }

    public void DeleteValue(string keyPath, string valueName)
    {
        var all = Load();
        if (all.Remove(keyPath + "|" + valueName))
        {
            Save(all);
        }
    }

    private Dictionary<string, string> Load() =>
        File.Exists(path) ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) ?? [] : [];

    private void Save(Dictionary<string, string> all) => File.WriteAllText(path, JsonSerializer.Serialize(all.OrderBy(p => p.Key, StringComparer.Ordinal).ToDictionary()));
}

/// <summary>The game counts as running while a marker file exists. A scripted game's process can be held, as Windows lets `run` hold the real one.</summary>
internal sealed class MarkerProcesses(string marker, ScriptedGame? game) : IProcessInspector
{
    public bool IsRunning(string processName) => File.Exists(marker);

    public IWatchedProcess? Watch(string processName, string exePath) => File.Exists(marker) ? game?.Process : null;
}

/// <summary>
/// What a start of the game does on the pretend PC, read from a folder a test fills (RELIGHT_E2E_GAME):
///   cannot-start.txt   Windows cannot start the game: its text is the error;
///   writes/            copied over the game folder at the start: what the loader and the graphics fix write (their logs);
///   runs.txt           "LOOKS" or "LOOKS SECONDS EXITCODE": the game appears and is gone after `run` has looked LOOKS
///                      times; with the other two its process can be held, lived that long and ended with that code.
///                      Without the file the game never appears.
/// Each start is noted in started.txt ("steam APPID FOLDER" or "direct FOLDER"). `run` waits by looking again and
/// again; here a look takes no time, so its three minutes and its ten seconds pass at once.
/// </summary>
internal sealed class ScriptedGame(string folder, string marker) : IGameLauncher
{
    private int looksLeft;

    public bool Available => true;

    /// <summary>The game's process when the script gives it a lifetime; null: it cannot be held.</summary>
    public ScriptedProcess? Process { get; private set; }

    public void Start(string gamePath, string exeName, string? steamAppId)
    {
        var refusal = Path.Combine(folder, "cannot-start.txt");
        if (File.Exists(refusal))
        {
            throw new InvalidOperationException(File.ReadAllText(refusal).Trim());
        }

        File.AppendAllText(Path.Combine(folder, "started.txt"), (steamAppId is null ? "direct " : "steam " + steamAppId + " ") + gamePath + "\n");
        var writes = Path.Combine(folder, "writes");
        foreach (var file in Directory.Exists(writes) ? Directory.GetFiles(writes, "*", SearchOption.AllDirectories) : [])
        {
            var target = Path.Combine(gamePath, Path.GetRelativePath(writes, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }

        var runs = Path.Combine(folder, "runs.txt");
        if (!File.Exists(runs))
        {
            return;
        }

        var script = File.ReadAllText(runs).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        looksLeft = int.Parse(script[0], System.Globalization.CultureInfo.InvariantCulture);
        Process = script.Length < 3 ? null : new ScriptedProcess(double.Parse(script[1], System.Globalization.CultureInfo.InvariantCulture), uint.Parse(script[2], System.Globalization.CultureInfo.InvariantCulture));
        File.WriteAllText(marker, string.Empty);
    }

    /// <summary>One look of `run` at the process list has passed.</summary>
    public void Look()
    {
        if (looksLeft > 0 && --looksLeft == 0)
        {
            File.Delete(marker);
            Process?.End();
        }
    }
}

/// <summary>A held process with made-up times: it started at a fixed moment and, once ended, lived as long as the script says.</summary>
internal sealed class ScriptedProcess(double seconds, uint exitCode) : IWatchedProcess
{
    private bool ended;

    public int Id => 4242;

    public DateTimeOffset Started { get; } = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);

    public ProcessEnd? Ending() => ended ? new ProcessEnd(Started.AddMilliseconds(Math.Round(seconds * 1000)), exitCode)   /* whole milliseconds: 3.4 s is not 3.3999999 */ : null;

    public void End() => ended = true;

    public void Dispose()
    {
        // Nothing is held: the process is made up.
    }
}
