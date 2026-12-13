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
//   - "the game is running" is a marker file.
// Environment: RELIGHT_HOME = Relight's data folder; RELIGHT_E2E_PC = the pretend PC's folder.
Console.OutputEncoding = Encoding.UTF8;
var pc = Environment.GetEnvironmentVariable("RELIGHT_E2E_PC") ?? throw new InvalidOperationException("RELIGHT_E2E_PC is not set.");
var template = FakeGame.Create();
var registry = new FileRegistry(Path.Combine(pc, "registry.json"));

using var cancel = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cancel.Cancel();
};

var host = new AppHost(
    Console.Out,
    Console.Error,
    new FileSystem(),
    registry,
    new MarkerProcesses(Path.Combine(pc, "game-running")),
    new SystemEnvironment(),
    template.Profiles,
    TimeProvider.System,
    "9.9.9-e2e",
    OutIsTerminal: false,
    template.Payload,
    new FileInstanceLock(),
    Console.In,
    InIsTerminal: false,
    template.Display,
    Cancel: cancel.Token);

return await RelightApp.RunAsync(args, host, cancel.Token);

/// <summary>A registry kept in a JSON file, so that what one process writes the next one reads.</summary>
internal sealed class FileRegistry(string path) : IRegistryStore
{
    public bool IsSimulated => false;

    public string? ReadString(string keyPath, string valueName) => Load().GetValueOrDefault(keyPath + "|" + valueName);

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

/// <summary>The game counts as running while a marker file exists.</summary>
internal sealed class MarkerProcesses(string marker) : IProcessInspector
{
    public bool IsRunning(string processName) => File.Exists(marker);
}
