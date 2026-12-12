namespace Relight.Core.Ports;

/// <summary>Makes sure only one Relight changes a game at a time.</summary>
public interface IInstanceLock
{
    /// <summary>Takes the lock for a folder, or returns null if another Relight holds it. Dispose to release.</summary>
    IDisposable? TryAcquire(string folder);
}
