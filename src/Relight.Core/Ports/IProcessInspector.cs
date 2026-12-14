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

    /// <summary>
    /// Takes hold of the newest running process with this name from this exe, so that when it started, when it
    /// ended and its exit code can still be read after it has ended. Reading only: the process is never touched.
    /// Null when none runs, or it cannot be held (another user's, an elevated one): then nothing is judged from
    /// its lifetime.
    /// </summary>
    IWatchedProcess? Watch(string processName, string exePath) => null;
}

/// <summary>A process held by <see cref="IProcessInspector.Watch"/>. Disposing lets go of it.</summary>
public interface IWatchedProcess : IDisposable
{
    /// <summary>Windows' number for the process (Event 1000 names it too).</summary>
    int Id { get; }

    /// <summary>When Windows created it.</summary>
    DateTimeOffset Started { get; }

    /// <summary>When it ended and with which exit code; null while it runs.</summary>
    ProcessEnd? Ending();
}

/// <summary>How a watched process ended.</summary>
/// <param name="When">When Windows says it ended.</param>
/// <param name="ExitCode">Its exit code; null when Windows did not give one.</param>
public sealed record ProcessEnd(DateTimeOffset When, uint? ExitCode);
