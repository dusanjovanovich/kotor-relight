using System.IO.Abstractions;
using System.Reflection;
using System.Text;
using Relight.Cli;
using Relight.Core.Games;
using Relight.Core.Ports;
using Relight.Infrastructure;
using Relight.Infrastructure.Windows;

// Composition root: the one place where the real machine is wired in.
// UTF-8 for this run only: the console's code page is the shell's too, and it is put back at the end (H-C36).
using var encoding = ConsoleEncoding.UseUtf8(() => Console.OutputEncoding, e => Console.OutputEncoding = e);

IRegistryStore registry;
IProcessInspector processes;
IDisplayModes display;
ICrashLog crashes;
IGameLauncher launcher;
IProcessToken token;
IFolderIdentity folders;
IConsoleEscapes escapes;
var ownWindow = false;
if (OperatingSystem.IsWindows())
{
    ownWindow = args.Length == 0 && WindowsConsole.IsOurOwn();
    registry = new WindowsRegistryStore();
    processes = new WindowsProcessInspector();
    display = new WindowsDisplayModes();
    crashes = new WindowsCrashLog();
    launcher = new WindowsGameLauncher();
    token = new WindowsProcessToken();
    folders = new WindowsFolderIdentity();
    escapes = new WindowsConsoleEscapes();
}
else
{
    registry = new SimulatedRegistryStore();
    processes = new SimulatedProcessInspector();
    display = new SimulatedDisplayModes();
    crashes = new SimulatedCrashLog();
    launcher = new SimulatedGameLauncher();
    token = new SimulatedProcessToken();
    folders = new SimulatedFolderIdentity();
    escapes = new SimulatedConsoleEscapes();
}

var version = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
// "1.0.0+<commit>": the version for people, and the commit this exe was built from for reports.
var commit = string.Empty;
var plus = version.IndexOf('+', StringComparison.Ordinal);
if (plus > 0)
{
    commit = version[(plus + 1)..];
    version = version[..plus];
}

// Ctrl+C asks the running command to stop at the next safe place; it never cuts a change in half.
using var cancel = Interrupt.OnCtrlC();

var host = new AppHost(
    Console.Out,
    Console.Error,
    new FileSystem(),
    registry,
    processes,
    new SystemEnvironment(),
    new EmbeddedGameProfileProvider(),
    TimeProvider.System,
    version,
    OutIsTerminal: !Console.IsOutputRedirected,
    new EmbeddedPayloadStore(),
    new FileInstanceLock(),
    Console.In,
    InIsTerminal: !Console.IsInputRedirected,
    display,
    OwnWindow: ownWindow,
    Cancel: cancel.Token,
    Crashes: crashes,
    Launcher: launcher,
    Token: token,
    Folders: folders,
    Escapes: escapes,
    Commit: commit.Length > 12 ? commit[..12] : commit);


return await RelightApp.RunAsync(args, host, cancel.Token);
