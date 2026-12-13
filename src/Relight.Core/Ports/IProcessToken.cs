namespace Relight.Core.Ports;

/// <summary>
/// What Windows says about Relight's own process. An elevated run ("Run as administrator") may belong to
/// another account's profile (Windows 11's Administrator protection gives it one of its own), so the record
/// and backups it writes under %LOCALAPPDATA% would be where a later, normal run cannot find them.
/// </summary>
public interface IProcessToken
{
    /// <summary>True when Relight runs elevated (as administrator). False where that cannot be (not Windows).</summary>
    bool IsElevated { get; }
}
