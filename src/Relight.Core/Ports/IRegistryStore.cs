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
    /// <remarks>
    /// A key this user may not open (Windows' SecurityException) comes out of every per-user method as an
    /// <see cref="UnauthorizedAccessException"/>, as a file closed to the user does: exit code 1 "blocked" with advice,
    /// not a fault in Relight (M11-N1).
    /// </remarks>
    string? ReadString(string keyPath, string valueName);

    /// <summary>
    /// Reads a value as it is: absent, a plain string (REG_SZ), or present as another kind (a list, a number, binary
    /// data, which <see cref="ReadString"/> reads as null; or a string with variables to expand, REG_EXPAND_SZ, which it
    /// reads as its expanded text). A caller that would change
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

/// <summary>
/// Windows' "not allowed" for a per-user registry key (a SecurityException from OpenSubKey or CreateSubKey, as a key
/// with a deny entry for this user gives) turned into an <see cref="UnauthorizedAccessException"/>: the CLI then says
/// "blocked" with advice and exit code 1, as for a file closed to this user, where it used to be an unexpected fault,
/// exit 70 and a crash file (M11-N1). Used by the Windows adapter around each per-user call; no OS code, so it is tested
/// on every system. The machine-wide read keeps reading "not allowed" as nothing set.
/// </summary>
public static class RegistryRefusal
{
    /// <summary>Runs <paramref name="call"/>; a SecurityException comes out as an UnauthorizedAccessException naming the key, anything else as it was.</summary>
    public static T Translated<T>(string keyPath, string action, Func<T> call)
    {
        ArgumentNullException.ThrowIfNull(call);
        try
        {
            return call();
        }
        catch (System.Security.SecurityException e)
        {
            throw new UnauthorizedAccessException($"Windows did not let Relight {action} the registry key HKEY_CURRENT_USER\\{keyPath} ({e.Message}). Check that the key is not locked for your user (regedit, Permissions), then run the command again.", e);
        }
    }
}
