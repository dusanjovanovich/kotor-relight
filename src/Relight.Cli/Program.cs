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
var ownWindow = false;
if (OperatingSystem.IsWindows())
{
    ownWindow = args.Length == 0 && WindowsConsole.IsOurOwn();
    registry = new WindowsRegistryStore();
    processes = new WindowsProcessInspector();
    display = new WindowsDisplayModes();
}
else
{
    registry = new SimulatedRegistryStore();
    processes = new SimulatedProcessInspector();
    display = new SimulatedDisplayModes();
}

var version = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
var plus = version.IndexOf('+', StringComparison.Ordinal);
if (plus > 0)
{
    version = version[..plus];
}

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
    OwnWindow: ownWindow);

using var cancel = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cancel.Cancel();
};

return await RelightApp.RunAsync(args, host, cancel.Token);
