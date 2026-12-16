using System.IO.Abstractions;
using Relight.Core.Ports;

namespace Relight.Cli;

/// <summary>
/// Everything from the outside world that a run of the tool needs. Program.cs builds the real one;
/// tests build one from fakes and run the whole command line in-process.
/// </summary>
public sealed record AppHost(
    TextWriter Out,
    TextWriter Error,
    IFileSystem Files,
    IRegistryStore Registry,
    IProcessInspector Processes,
    IEnvironment Environment,
    IGameProfileProvider Profiles,
    TimeProvider Clock,
    string Version,
    bool OutIsTerminal,
    IPayloadStore Payload,
    IInstanceLock Lock,
    TextReader In,
    bool InIsTerminal,
    IDisplayModes Display,
    int? Width = null,
    bool ForceColor = false,
    bool OwnWindow = false,
    ICrashLog? Crashes = null,
    IGameLauncher? Launcher = null,
    string Commit = "",
    Func<TimeSpan, CancellationToken, Task>? Delay = null,
    IProcessToken? Token = null,
    IFolderIdentity? Folders = null,
    IConsoleEscapes? Escapes = null,
    CancellationToken Cancel = default);
