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

    /// <summary>
    /// Called by a command that changes something, after the yes and before it takes its lock: a folder named by
    /// RELIGHT_HOME is created if it is not there and marked as Relight's. Read-only commands never call it, so they
    /// create neither the folder nor the mark (docs/safety.md, rule 2).
    /// </summary>
    void ClaimDataFolder();
}
