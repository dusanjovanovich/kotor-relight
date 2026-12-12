using System.Text;
using Relight.Cli;
using Relight.TestKit;

// Runs the real command line, in colour, against a fake PC, for documentation screenshots.
// Usage: relight-screens <scene> [relight arguments...]
// Scenes: clean, troubled, none, installed (Relight installed and the game started once), reverted.
// The drawing code is the shipped code; only the PC is pretend. Paths are shown Windows-style.
Console.OutputEncoding = Encoding.UTF8;
var scene = args.Length > 0 ? args[0] : "clean";
var game = FakeGame.Create(scene switch
{
    "troubled" => new FakeGameOptions { Exe = FakeExeChoice.Unknown, Kmrp = true, Running = true, CompatibilityFlags = "~ WINXPSP3 HIGHDPIAWARE" },
    "none" => new FakeGameOptions { NoSteam = true },
    _ => new FakeGameOptions(),
});
if (scene is "installed" or "reverted")
{
    game.Rig().Install();
    game.Add("relight/relight.log", "relight-loader 1\r\nk1dc loaded\r\nmemfix applied 4/4 waited=345 ms\r\ndone\r\n");
    game.Add("logs/K1DriverCompat.log", "hooks installed=28/28 waited=0.345\ncapability ati_fragment_shader=accepted\n");
    if (scene == "reverted")
    {
        game.SteamVerify();
    }
}


using var output = new StringWriter();
using var error = new StringWriter();
var plain = args.Contains("--no-color");
using var input = new StringReader("y\n");
var host = new AppHost(output, error, game.Files, game.Registry, game.Processes, game.Environment, game.Profiles, TimeProvider.System, "0.1.0", OutIsTerminal: !plain, game.Payload, game.Lock, input, InIsTerminal: true, game.Display, Width: 100, ForceColor: !plain);
var exit = await RelightApp.RunAsync(args[Math.Min(1, args.Length)..], host);

// Standard error (the question a changing command asks) is shown only when the command failed.
const string DataFolder = @"C:\Users\you\AppData\Local\Relight";
foreach (var line in (output.ToString() + (exit == 0 ? string.Empty : error.ToString())).Replace(game.Environment.DataFolder, DataFolder, StringComparison.Ordinal).Split('\n'))
{
    await Console.Out.WriteLineAsync(line.Contains(DataFolder, StringComparison.Ordinal) ? line.Replace('/', '\\') : line.Contains(game.Root, StringComparison.Ordinal)
        ? line.Replace(game.Root + "/Steam", @"C:\Program Files (x86)\Steam", StringComparison.Ordinal).Replace('/', '\\')
        : line);
}

return exit;
