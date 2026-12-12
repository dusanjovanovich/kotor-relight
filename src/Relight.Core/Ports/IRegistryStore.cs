namespace Relight.Core.Ports;

/// <summary>
/// The per-user Windows registry (HKEY_CURRENT_USER). Relight never touches machine-wide keys.
/// </summary>
public interface IRegistryStore
{
    /// <summary>True when this is a stand-in and not the real Windows registry.</summary>
    bool IsSimulated { get; }

    /// <summary>Reads a string value, or null when the key or value does not exist.</summary>
    string? ReadString(string keyPath, string valueName);

    /// <summary>Writes a string value, creating the key if needed.</summary>
    void WriteString(string keyPath, string valueName, string value);

    /// <summary>Removes a value. Does nothing if it is not there.</summary>
    void DeleteValue(string keyPath, string valueName);
}
