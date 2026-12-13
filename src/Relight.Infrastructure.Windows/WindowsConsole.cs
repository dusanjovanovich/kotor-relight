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
