namespace Relight.Core.Ports;

/// <summary>Answers whether a program is running right now.</summary>
public interface IProcessInspector
{
    /// <summary>True when a process with this name (without ".exe") is running.</summary>
    bool IsRunning(string processName);

    /// <summary>
    /// True when a process with this name runs from this exe. Where the path of a running process
    /// cannot be read, it counts as a match: better to wait too long than to report on a game
    /// that is still running.
    /// </summary>
    bool IsRunningFrom(string processName, string exePath) => IsRunning(processName);
}
