using Relight.Core.Ports;

namespace Relight.Infrastructure;

/// <summary>
/// Stand-in for the Windows registry on other systems, so the tool can be developed and tested on
/// macOS against a fake game. It holds nothing and says so through <see cref="IsSimulated"/>.
/// </summary>
public sealed class SimulatedRegistryStore : IRegistryStore
{
    /// <inheritdoc />
    public bool IsSimulated => true;

    /// <inheritdoc />
    public string? ReadString(string keyPath, string valueName) => null;

    /// <inheritdoc />
    public RegistryValue ReadValue(string keyPath, string valueName) => RegistryValue.Absent;

    /// <inheritdoc />
    public void WriteString(string keyPath, string valueName, string value)
    {
        // Nothing to write to. Relight plans no registry change when the registry is simulated.
    }

    /// <inheritdoc />
    public void DeleteValue(string keyPath, string valueName)
    {
    }
}

/// <summary>Stand-in for the process list on systems where the game cannot run.</summary>
public sealed class SimulatedProcessInspector : IProcessInspector
{
    /// <inheritdoc />
    public bool IsRunning(string processName) => false;
}

/// <summary>Stand-in for the screen on systems where its modes cannot be asked for: it knows nothing.</summary>
public sealed class SimulatedDisplayModes : IDisplayModes
{
    /// <inheritdoc />
    public DisplayMode? Current => null;

    /// <inheritdoc />
    public IReadOnlyList<DisplayMode> Modes => [];
}

/// <summary>Stand-in for Windows' crash record on other systems: there is none.</summary>
public sealed class SimulatedCrashLog : ICrashLog
{
    /// <inheritdoc />
    public bool Available => false;

    /// <inheritdoc />
    public IReadOnlyList<CrashRecord> Recent(string exeName, string loaderName, DateTimeOffset since) => [];
}

/// <summary>Stand-in for starting the game on systems where it cannot run.</summary>
public sealed class SimulatedGameLauncher : IGameLauncher
{
    /// <inheritdoc />
    public bool Available => false;

    /// <inheritdoc />
    public void Start(string gamePath, string exeName, string? steamAppId)
    {
    }
}

/// <summary>Stand-in for which folder a path is, on other systems: cannot tell, so paths are compared as given.</summary>
public sealed class SimulatedFolderIdentity : IFolderIdentity
{
    /// <inheritdoc />
    public string? FinalPath(string folder) => null;
}

/// <summary>Stand-in for Relight's own process rights on other systems: never elevated in the Windows sense.</summary>
public sealed class SimulatedProcessToken : IProcessToken
{
    /// <inheritdoc />
    public TokenElevation Elevation => TokenElevation.Unknown;
}

/// <summary>Stand-in for the console's escape codes on other systems: their terminals understand them; nothing to put back.</summary>
public sealed class SimulatedConsoleEscapes : IConsoleEscapes
{
    /// <inheritdoc />
    public bool Enable() => true;

    /// <inheritdoc />
    public void Restore()
    {
    }
}
