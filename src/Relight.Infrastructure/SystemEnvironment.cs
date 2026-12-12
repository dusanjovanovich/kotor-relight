using Relight.Core.Ports;

namespace Relight.Infrastructure;

/// <summary>The real machine.</summary>
public sealed class SystemEnvironment : IEnvironment
{
    /// <summary>Environment variable that moves Relight's data folder (used by tests).</summary>
    public const string HomeVariable = "RELIGHT_HOME";

    /// <inheritdoc />
    public bool IsWindows => OperatingSystem.IsWindows();

    /// <inheritdoc />
    public string DataFolder
    {
        get
        {
            var home = GetVariable(HomeVariable);
            return !string.IsNullOrWhiteSpace(home)
                ? Path.GetFullPath(home)
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Relight");
        }
    }

    /// <inheritdoc />
    public string? GetVariable(string name) => Environment.GetEnvironmentVariable(name);
}
