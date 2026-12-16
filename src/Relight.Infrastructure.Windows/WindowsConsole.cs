using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Relight.Infrastructure.Windows;

/// <summary>
/// Tells a double-click from a start inside a terminal. When Windows opens a console window just
/// for this program, the program is the only process attached to it.
/// </summary>
[SupportedOSPlatform("windows")]
public static partial class WindowsConsole
{
    /// <summary>True when this process is alone in its console window (it was double-clicked).</summary>
    public static bool IsOurOwn()
    {
        try
        {
            var list = new uint[2];
            return GetConsoleProcessList(list, 2) == 1;
        }
        catch (Exception e) when (e is EntryPointNotFoundException or DllNotFoundException)
        {
            return false;
        }
    }

    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint GetConsoleProcessList([Out] uint[] processList, uint processCount);
}

/// <summary>
/// Escape codes on the console Relight writes to (M5c/X5): <see cref="Core.Ports.ConsoleEscapesSwitch"/> with the three kernel32
/// calls it needs (GetStdHandle, GetConsoleMode, SetConsoleMode) on standard output.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed partial class WindowsConsoleEscapes : Core.Ports.IConsoleEscapes
{
    private const int StdOutputHandle = -11;

    private readonly Core.Ports.ConsoleEscapesSwitch inner = new(Output, Mode, (handle, mode) => Call(() => SetConsoleMode(handle, mode)));

    /// <inheritdoc />
    public bool Enable() => inner.Enable();

    /// <inheritdoc />
    public void Restore() => inner.Restore();

    private static nint Output() => Call(() => GetStdHandle(StdOutputHandle));

    private static uint? Mode(nint handle) => Call(() => GetConsoleMode(handle, out var mode) ? mode : (uint?)null);

    // A Windows without these functions answers as no console does.
    private static T? Call<T>(Func<T> call)
    {
        try
        {
            return call();
        }
        catch (Exception e) when (e is EntryPointNotFoundException or DllNotFoundException)
        {
            return default;
        }
    }

    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial nint GetStdHandle(int handle);

    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetConsoleMode(nint handle, out uint mode);

    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetConsoleMode(nint handle, uint mode);
}
