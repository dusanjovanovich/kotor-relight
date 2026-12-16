namespace Relight.Core.Ports;

/// <summary>
/// The per-user Windows registry (HKEY_CURRENT_USER). Relight never touches machine-wide keys.
/// </summary>
public interface IRegistryStore
{
    /// <summary>True when this is a stand-in and not the real Windows registry.</summary>
    bool IsSimulated { get; }

    /// <summary>
    /// Reads a string value, or null when the key or value does not exist or holds no text (a list, a number, binary
    /// data); a REG_EXPAND_SZ value reads as its expanded text. Not for deciding whether a value may be changed: <see cref="ReadValue"/>.
    /// </summary>
    string? ReadString(string keyPath, string valueName);

    /// <summary>
    /// Reads a value as it is: absent, a plain string (REG_SZ), or present as another kind (a list, a number, binary
    /// data, a string with variables to expand) that <see cref="ReadString"/> reads as null. A caller that would change
    /// the value treats another kind as a state it does not understand, and leaves it alone (docs/safety.md rule 1).
    /// Deliberately without a default: a store built from <see cref="ReadString"/> alone would read another kind as absent.
    /// </summary>
    RegistryValue ReadValue(string keyPath, string valueName);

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

/// <summary>A per-user registry value as <see cref="IRegistryStore.ReadValue"/> found it.</summary>
/// <param name="Exists">True when the value is there, of any kind.</param>
/// <param name="Text">Its text when it is a plain string (REG_SZ); null when absent or of another kind.</param>
public readonly record struct RegistryValue(bool Exists, string? Text)
{
    /// <summary>No such key or value.</summary>
    public static RegistryValue Absent => new(false, null);

    /// <summary>There, but not a plain string.</summary>
    public static RegistryValue OtherKind => new(true, null);

    /// <summary>True when the value is there but is not a plain string: a state Relight does not understand.</summary>
    public bool IsOtherKind => Exists && Text is null;

    /// <summary>A plain string value.</summary>
    public static RegistryValue Of(string text) => new(true, text);
}
