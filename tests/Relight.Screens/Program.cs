using System.Text;
using Relight.Cli;
using Relight.TestKit;

// Runs the real command line, in colour, against a fake PC, for documentation screenshots.
// Usage: relight-screens <scene> [relight arguments...]   scenes: clean, troubled, none
// The drawing code is the shipped code; only the PC is pretend. Paths are shown Windows-style.
Console.OutputEncoding = Encoding.UTF8;
var scene = args.Length > 0 ? args[0] : "clean";
var game = FakeGame.Create(scene switch
{
    "troubled" => new FakeGameOptions { Exe = FakeExeChoice.Unknown, Kmrp = true, Running = true, CompatibilityFlags = "~ WINXPSP3 HIGHDPIAWARE" },
    "none" => new FakeGameOptions { NoSteam = true },
    _ => new FakeGameOptions(),
});

using var output = new StringWriter();
using var error = new StringWriter();
var plain = args.Contains("--no-color");
var host = new AppHost(output, error, game.Files, game.Registry, game.Processes, game.Environment, game.Profiles, TimeProvider.System, "0.1.0", OutIsTerminal: !plain, Width: 100, ForceColor: !plain);
var exit = await RelightApp.RunAsync(args[Math.Min(1, args.Length)..], host);

foreach (var line in (output.ToString() + error).Split('\n'))
{
    await Console.Out.WriteLineAsync(line.Contains(game.Root, StringComparison.Ordinal)
        ? line.Replace(game.Root + "/Steam", @"C:\Program Files (x86)\Steam", StringComparison.Ordinal).Replace('/', '\\')
        : line);
}

return exit;
