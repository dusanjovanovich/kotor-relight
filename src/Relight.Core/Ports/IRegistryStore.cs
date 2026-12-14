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

    /// <summary>
    /// Reads a string value from the machine-wide registry (HKEY_LOCAL_MACHINE), or null; a list value
    /// (REG_MULTI_SZ) as its entries, one per line. Read only: there is deliberately no way to write there.
    /// </summary>
    string? ReadMachineString(string keyPath, string valueName) => null;

    /// <summary>Writes a string value, creating the key if needed.</summary>
    void WriteString(string keyPath, string valueName, string value);

    /// <summary>Removes a value. Does nothing if it is not there.</summary>
    void DeleteValue(string keyPath, string valueName);
}
