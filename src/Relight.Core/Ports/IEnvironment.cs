namespace Relight.Core.Ports;

/// <summary>What the tool needs to know about the machine it runs on.</summary>
public interface IEnvironment
{
    /// <summary>True on Windows. Elsewhere the tool runs against simulations, for development.</summary>
    bool IsWindows { get; }

    /// <summary>Reads an environment variable, or null.</summary>
    string? GetVariable(string name);

    /// <summary>The folder for Relight's own data (logs, later backups): %LOCALAPPDATA%\Relight.</summary>
    string DataFolder { get; }
}
