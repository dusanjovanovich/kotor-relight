namespace Relight.Core.Ports;

/// <summary>Answers whether a program is running right now.</summary>
public interface IProcessInspector
{
    /// <summary>True when a process with this name (without ".exe") is running.</summary>
    bool IsRunning(string processName);
}
