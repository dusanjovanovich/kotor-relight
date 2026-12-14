using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;
using Relight.Core.Ports;

[assembly: SupportedOSPlatform("windows")]

namespace Relight.Infrastructure.Windows;

/// <summary>The real per-user registry (HKEY_CURRENT_USER only; no administrator rights are ever needed).</summary>
public sealed class WindowsRegistryStore : IRegistryStore
{
    /// <inheritdoc />
    public bool IsSimulated => false;

    /// <inheritdoc />
    public string? ReadString(string keyPath, string valueName)
    {
        using var key = Registry.CurrentUser.OpenSubKey(keyPath, writable: false);
        return key?.GetValue(valueName) as string;
    }

    /// <inheritdoc />
    public string? ReadMachineString(string keyPath, string valueName)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(keyPath, writable: false);
            return key?.GetValue(valueName) as string;
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return null; // not allowed to look: the same as nothing set
        }
    }

    /// <inheritdoc />
    public void WriteString(string keyPath, string valueName, string value)
    {
        using var key = Registry.CurrentUser.CreateSubKey(keyPath, writable: true);
        key.SetValue(valueName, value, RegistryValueKind.String);
    }

    /// <inheritdoc />
    public void DeleteValue(string keyPath, string valueName)
    {
        using var key = Registry.CurrentUser.OpenSubKey(keyPath, writable: true);
        key?.DeleteValue(valueName, throwOnMissingValue: false);
    }
}

/// <summary>
/// Relight's own process: its token's elevation type (TokenElevationType), read with GetTokenInformation. Only
/// "Full" (UAC on, elevated) is refused in Core; with UAC off an administrator's token is "Default" (M5e audit M5).
/// </summary>
public sealed partial class WindowsProcessToken : IProcessToken
{
    private const uint TokenQuery = 0x0008;
    private const int TokenElevationTypeClass = 18; // TOKEN_INFORMATION_CLASS.TokenElevationType

    /// <inheritdoc />
    public TokenElevation Elevation
    {
        get
        {
            try
            {
                if (!OpenProcessToken(GetCurrentProcess(), TokenQuery, out var token))
                {
                    return TokenElevation.Unknown; // the token cannot be read: nothing to refuse on
                }

                try
                {
                    return GetTokenInformation(token, TokenElevationTypeClass, out var type, sizeof(int), out _) && type is >= 1 and <= 3
                        ? (TokenElevation)type
                        : TokenElevation.Unknown;
                }
                finally
                {
                    CloseHandle(token);
                }
            }
            catch (Exception e) when (e is EntryPointNotFoundException or DllNotFoundException or MarshalDirectiveException)
            {
                return TokenElevation.Unknown;
            }
        }
    }

    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial IntPtr GetCurrentProcess();

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenProcessToken(IntPtr processHandle, uint desiredAccess, out IntPtr tokenHandle);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetTokenInformation(IntPtr tokenHandle, int tokenInformationClass, out int tokenInformation, int tokenInformationLength, out int returnLength);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(IntPtr handle);
}

/// <summary>The real process list.</summary>
public sealed class WindowsProcessInspector : IProcessInspector
{
    /// <inheritdoc />
    public bool IsRunningFrom(string processName, string exePath)
    {
        var processes = Process.GetProcessesByName(processName);
        try
        {
            foreach (var process in processes)
            {
                try
                {
                    var path = process.MainModule?.FileName;
                    if (path is null || string.Equals(Path.GetFullPath(path), Path.GetFullPath(exePath), StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException)
                {
                    return true; // cannot be asked: assume it is this one
                }
            }

            return false;
        }
        finally
        {
            foreach (var process in processes)
            {
                process.Dispose();
            }
        }
    }

    /// <inheritdoc />
    public bool IsRunning(string processName)
    {
        var processes = Process.GetProcessesByName(processName);
        try
        {
            return processes.Length > 0;
        }
        finally
        {
            foreach (var process in processes)
            {
                process.Dispose();
            }
        }
    }
}

/// <summary>
/// Starts the game through Windows' shell: through Steam's own link when the game is in Steam's
/// library (so Steam does what it always does), directly otherwise. Starting Steam is Steam's
/// business, including its use of the network; Relight itself still has no network code.
/// </summary>
public sealed class WindowsGameLauncher : IGameLauncher
{
    /// <inheritdoc />
    public bool Available => true;

    /// <inheritdoc />
    public void Start(string gamePath, string exeName, string? steamAppId)
    {
        var start = steamAppId is not null
            ? new System.Diagnostics.ProcessStartInfo("steam://rungameid/" + steamAppId) { UseShellExecute = true }
            : new System.Diagnostics.ProcessStartInfo(Path.Combine(gamePath, exeName)) { UseShellExecute = true, WorkingDirectory = gamePath };
        using var process = System.Diagnostics.Process.Start(start);
    }
}
