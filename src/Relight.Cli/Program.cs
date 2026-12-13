using System.IO.Abstractions;
using System.Reflection;
using System.Text;
using Relight.Cli;
using Relight.Core.Games;
using Relight.Core.Ports;
using Relight.Infrastructure;
using Relight.Infrastructure.Windows;

// Composition root: the one place where the real machine is wired in.
Console.OutputEncoding = Encoding.UTF8;

IRegistryStore registry;
IProcessInspector processes;
IDisplayModes display;
ICrashLog crashes;
var ownWindow = false;
if (OperatingSystem.IsWindows())
{
    ownWindow = args.Length == 0 && WindowsConsole.IsOurOwn();
    registry = new WindowsRegistryStore();
    processes = new WindowsProcessInspector();
    display = new WindowsDisplayModes();
    crashes = new WindowsCrashLog();
}
else
{
    registry = new SimulatedRegistryStore();
    processes = new SimulatedProcessInspector();
    display = new SimulatedDisplayModes();
    crashes = new SimulatedCrashLog();
}

var version = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
var plus = version.IndexOf('+', StringComparison.Ordinal);
if (plus > 0)
{
    version = version[..plus];
}

// Ctrl+C asks the running command to stop at the next safe place; it never cuts a change in half.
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
    Crashes: crashes);


return await RelightApp.RunAsync(args, host, cancel.Token);
