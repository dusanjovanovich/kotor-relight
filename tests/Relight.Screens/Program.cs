using System.Text;
using Relight.Cli;
using Relight.TestKit;

// Runs the real command line, in colour, against a fake PC, for documentation screenshots.
// Usage: relight-screens <scene> [relight arguments...]
// Scenes: clean, troubled, none, installed (Relight installed and the game started once), observed (the same,
// played with the save fix observing over two saves, nothing wrong seen), reverted.
// The drawing code is the shipped code; only the PC is pretend. Paths are shown Windows-style.
Console.OutputEncoding = Encoding.UTF8;
var scene = args.Length > 0 ? args[0] : "clean";
var game = FakeGame.Create(scene switch
{
    "troubled" => new FakeGameOptions { Exe = FakeExeChoice.Unknown, Kmrp = true, Running = true, CompatibilityFlags = "~ WINXPSP3 HIGHDPIAWARE" },
    "none" => new FakeGameOptions { NoSteam = true },
    _ => new FakeGameOptions(),
});
// The pretend game's log is one of this version's loader (14), made by the test kit's builder, which holds every line
// against the loader's own words.
var Log = LoaderLogBuilder.For(14).Times().Healthy().Exit(1_800_000).Text();
var Observed = LoaderLogBuilder.For(14).Times().SaveFix("observe").Healthy().SaveFixObserved(saves: 2, hits: 42, distinct: 42).Exit(1_800_000).Text();
if (scene is "installed" or "reverted" or "observed")
{
    game.Add("saves/000001 - Game1/savenfo.res", "a save");
    game.Rig().Install(scene == "observed" ? new Relight.Core.Changes.InstallOptions(SaveFix: Relight.Core.Changes.SaveFixChoice.Observe) : null);
    game.Played(scene == "observed" ? Observed : Log);
    if (scene == "reverted")
    {
        game.SteamVerify();
    }
}

// "relight run": the pretend game appears after a moment, runs, writes the loader's log and is closed.
var waits = 0;
game.OnWait = () =>
{
    waits++;
    if (waits == 2)
    {
        game.Processes.Running.Add("swkotor");
    }
    else if (waits == 5)
    {
        game.Add("relight/relight.log", Log);
        game.Processes.Running.Clear();
    }
};

using var output = new StringWriter();
using var error = new StringWriter();
var plain = args.Contains("--no-color");
using var input = new StringReader("y\n");
game.Environment.Variables["USERPROFILE"] = game.Files.Path.Combine(game.Root, "Users", "you");
game.Files.Directory.CreateDirectory(game.Files.Path.Combine(game.Root, "Users", "you", "Desktop"));
var host = new AppHost(output, error, game.Files, game.Registry, game.Processes, game.Environment, game.Profiles, TimeProvider.System, "1.3.0", OutIsTerminal: !plain, game.Payload, game.Lock, input, InIsTerminal: true, game.Display, Width: 100, ForceColor: !plain,
    Crashes: game.Crashes, Launcher: game.Launcher, Token: game.Token, Folders: game.Folders, Escapes: game.Escapes, Delay: (_, _) =>
    {
        game.OnWait?.Invoke();
        return Task.CompletedTask;
    }, Commit: "0a1b2c3d4e5f");
var exit = await RelightApp.RunAsync(args[Math.Min(1, args.Length)..], host);

// Standard error (the question a changing command asks) is shown only when the command failed.
const string DataFolder = @"C:\Users\you\AppData\Local\Relight";
foreach (var line in (output.ToString() + (exit == 0 ? string.Empty : error.ToString())).Replace(game.Environment.DataFolder, DataFolder, StringComparison.Ordinal).Split('\n'))
{
    await Console.Out.WriteLineAsync(line.Contains(DataFolder, StringComparison.Ordinal) ? line.Replace('/', '\\') : line.Contains(game.Root, StringComparison.Ordinal)
        ? line.Replace(game.Root + "/Steam", @"C:\Program Files (x86)\Steam", StringComparison.Ordinal).Replace(game.Root + "/Users", @"C:\Users", StringComparison.Ordinal).Replace('/', '\\')
        : line);
}

return exit;
