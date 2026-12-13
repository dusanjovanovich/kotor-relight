using System.Diagnostics;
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
