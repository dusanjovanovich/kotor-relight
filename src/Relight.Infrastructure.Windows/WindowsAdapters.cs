using System.Diagnostics;
using System.Runtime.Versioning;
using Microsoft.Win32;
using Relight.Core.Ports;

[assembly: SupportedOSPlatform("windows")]

namespace Relight.Infrastructure.Windows;

/// <summary>The real per-user registry. Read-only in this version.</summary>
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
}

/// <summary>The real process list.</summary>
public sealed class WindowsProcessInspector : IProcessInspector
{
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
