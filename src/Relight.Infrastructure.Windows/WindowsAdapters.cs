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
    public string? ReadString(string keyPath, string valueName) => Guarded(keyPath, "read", () =>
    {
        using var key = Registry.CurrentUser.OpenSubKey(keyPath, writable: false);
        return key?.GetValue(valueName) as string;
    });

    /// <inheritdoc />
    public RegistryValue ReadValue(string keyPath, string valueName) => Guarded(keyPath, "read", () => ReadValueUnguarded(keyPath, valueName));

    /// <summary>One per-user call, with Windows' "not allowed" turned into what the CLI handles (<see cref="RegistryRefusal"/>; M11-N1).</summary>
    private static T Guarded<T>(string keyPath, string action, Func<T> call) => RegistryRefusal.Translated(keyPath, action, call);

    private static RegistryValue ReadValueUnguarded(string keyPath, string valueName)
    {
        using var key = Registry.CurrentUser.OpenSubKey(keyPath, writable: false);
        var value = key?.GetValue(valueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (value is null)
        {
            return RegistryValue.Absent;
        }

        // Only REG_SZ is the plain text Windows writes there; a list, a number, binary data or REG_EXPAND_SZ is another kind.
        try
        {
            return value is string text && key!.GetValueKind(valueName) == RegistryValueKind.String ? RegistryValue.Of(text) : RegistryValue.OtherKind;
        }
        catch (IOException)
        {
            return RegistryValue.OtherKind; // changed while it was read: not understood, so left alone
        }
    }

    /// <inheritdoc />
    public string? ReadMachineString(string keyPath, string valueName)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(keyPath, writable: false);
            // A list value (REG_MULTI_SZ, as some graphics drivers write their OpenGL driver's name) is read as its
            // entries, one per line.
            return key?.GetValue(valueName) switch
            {
                string text => text,
                string[] list => string.Join('\n', list),
                _ => null,
            };
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return null; // not allowed to look: the same as nothing set
        }
    }

    /// <inheritdoc />
    public void WriteString(string keyPath, string valueName, string value) => Guarded(keyPath, "write to", () =>
    {
        using var key = Registry.CurrentUser.CreateSubKey(keyPath, writable: true);
        key.SetValue(valueName, value, RegistryValueKind.String);
        return true;
    });

    /// <inheritdoc />
    public void DeleteValue(string keyPath, string valueName) => Guarded(keyPath, "change", () =>
    {
        using var key = Registry.CurrentUser.OpenSubKey(keyPath, writable: true);
        key?.DeleteValue(valueName, throwOnMissingValue: false);
        return true;
    });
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

/// <summary>
/// A folder's final path from Windows itself: the folder is opened for its attributes only (no read, no write, every
/// share mode, so nothing else is kept from it) and GetFinalPathNameByHandle names it with every junction, link and
/// short name followed. Only a drive-letter path is asked about, and only a drive-letter answer is taken: a network
/// share (whose final path can change between sessions) or a device path is "cannot tell" without being opened, so a
/// path read from an edited record never makes Windows connect anywhere. Anything that fails is "cannot tell".
/// </summary>
public sealed partial class WindowsFolderIdentity : IFolderIdentity
{
    private const uint FileReadAttributes = 0x0080;
    private const uint ShareAll = 0x1 | 0x2 | 0x4; // FILE_SHARE_READ | WRITE | DELETE
    private const uint OpenExisting = 3;
    private const uint FileFlagBackupSemantics = 0x0200_0000; // needed to open a folder
    private static readonly IntPtr Invalid = new(-1);

    /// <inheritdoc />
    public string? FinalPath(string folder)
    {
        if (!OnADrive(folder))
        {
            return null;
        }

        try
        {
            var handle = CreateFileW(folder, FileReadAttributes, ShareAll, IntPtr.Zero, OpenExisting, FileFlagBackupSemantics, IntPtr.Zero);
            if (handle == Invalid || handle == IntPtr.Zero)
            {
                return null;
            }

            try
            {
                var buffer = new char[1024];
                // 0 = FILE_NAME_NORMALIZED | VOLUME_NAME_DOS: a drive-letter path.
                var length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Length, 0);
                if (length == 0 || length >= buffer.Length)
                {
                    return null;
                }

                var final = Plain(new string(buffer, 0, (int)length));
                return OnADrive(final) ? final : null;
            }
            finally
            {
                CloseHandle(handle);
            }
        }
        catch (Exception e) when (e is EntryPointNotFoundException or DllNotFoundException or MarshalDirectiveException)
        {
            return null;
        }
    }

    /// <summary>The path without Windows' long-path prefix: \\?\C:\x is C:\x.</summary>
    internal static string Plain(string path) => path.StartsWith(@"\\?\", StringComparison.Ordinal) ? path[4..] : path;

    /// <summary>A full path on a drive letter (C:\ or C:/), nothing else: no share, no device, no relative path.</summary>
    internal static bool OnADrive(string path) =>
        path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] is '\\' or '/';

    [LibraryImport("kernel32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial IntPtr CreateFileW(string fileName, uint desiredAccess, uint shareMode, IntPtr securityAttributes, uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

    [LibraryImport("kernel32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint GetFinalPathNameByHandleW(IntPtr file, [Out] char[] path, uint pathLength, uint flags);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(IntPtr handle);
}

/// <summary>The real process list.</summary>
public sealed partial class WindowsProcessInspector : IProcessInspector
{
    private const uint Synchronize = 0x0010_0000;
    private const uint QueryLimitedInformation = 0x1000;

    /// <inheritdoc />
    public IWatchedProcess? Watch(string processName, string exePath)
    {
        var held = new List<WatchedProcess>();
        WatchedProcess? newest = null;
        var processes = Process.GetProcessesByName(processName);
        try
        {
            foreach (var process in processes)
            {
#pragma warning disable CA2000 // Each one goes into the list; every one but the newest is disposed in finally, the newest by the caller.
                if (WatchedProcess.Open(process.Id, exePath) is { } one)
#pragma warning restore CA2000
                {
                    held.Add(one);
                }
            }

            newest = held.OrderByDescending(p => p.Started).FirstOrDefault();
            return newest;
        }
        finally
        {
            foreach (var other in held.Where(p => !ReferenceEquals(p, newest)))
            {
                other.Dispose();
            }

            foreach (var process in processes)
            {
                process.Dispose();
            }
        }
    }

    /// <summary>
    /// A handle with the least rights that still tell the start, the end and the exit code (SYNCHRONIZE and
    /// PROCESS_QUERY_LIMITED_INFORMATION). Kept open, Windows keeps those readable after the process has ended.
    /// </summary>
    private sealed class WatchedProcess : IWatchedProcess
    {
        private IntPtr handle;

        private WatchedProcess(int id, IntPtr handle, DateTimeOffset started)
        {
            Id = id;
            this.handle = handle;
            Started = started;
        }

        public int Id { get; }

        public DateTimeOffset Started { get; }

        /// <summary>The process, when it runs from this exe and may be held; null otherwise.</summary>
        public static WatchedProcess? Open(int id, string exePath)
        {
            var handle = IntPtr.Zero;
            try
            {
                handle = OpenProcess(Synchronize | QueryLimitedInformation, false, (uint)id);
                if (handle == IntPtr.Zero)
                {
                    return null;
                }

                var name = new char[1024];
                var length = name.Length;
                if (!QueryFullProcessImageNameW(handle, 0, name, ref length)
                    || !string.Equals(Path.GetFullPath(new string(name, 0, length)), Path.GetFullPath(exePath), StringComparison.OrdinalIgnoreCase)
                    || !GetProcessTimes(handle, out var created, out _, out _, out _))
                {
                    return null;
                }

                var held = new WatchedProcess(id, handle, DateTimeOffset.FromFileTime(created).ToUniversalTime());
                handle = IntPtr.Zero; // the watched process owns it now
                return held;
            }
            catch (Exception e) when (e is EntryPointNotFoundException or DllNotFoundException or MarshalDirectiveException or ArgumentException or IOException)
            {
                return null;
            }
            finally
            {
                // Closed on every path that does not hand it over, a throw from Path.GetFullPath included (C# review 8).
                if (handle != IntPtr.Zero)
                {
                    CloseHandle(handle);
                }
            }
        }

        public ProcessEnd? Ending()
        {
            const uint Signalled = 0;
            if (handle == IntPtr.Zero || WaitForSingleObject(handle, 0) != Signalled || !GetProcessTimes(handle, out _, out var ended, out _, out _))
            {
                return null;
            }

            return new ProcessEnd(DateTimeOffset.FromFileTime(ended).ToUniversalTime(), GetExitCodeProcess(handle, out var code) ? code : null);
        }

        public void Dispose()
        {
            if (handle != IntPtr.Zero)
            {
                CloseHandle(handle);
                handle = IntPtr.Zero;
            }
        }
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial IntPtr OpenProcess(uint desiredAccess, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, uint processId);

    [LibraryImport("kernel32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryFullProcessImageNameW(IntPtr process, uint flags, [Out] char[] name, ref int size);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetProcessTimes(IntPtr process, out long creation, out long exit, out long kernel, out long user);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetExitCodeProcess(IntPtr process, out uint exitCode);

    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint WaitForSingleObject(IntPtr handle, uint milliseconds);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(IntPtr handle);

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
