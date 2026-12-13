using Relight.Core.Ports;

namespace Relight.Infrastructure;

/// <summary>The real machine.</summary>
public sealed class SystemEnvironment : IEnvironment
{
    /// <summary>
    /// Environment variable that moves Relight's data folder (the tests and eng/first-test.ps1 use it). A drive's
    /// root or the user's home folder is refused: purge and tidy delete Relight's files and empty folders there (H-C22).
    /// </summary>
    public const string HomeVariable = "RELIGHT_HOME";

    /// <inheritdoc />
    public bool IsWindows => OperatingSystem.IsWindows();

    /// <inheritdoc />
    /// <exception cref="IOException">RELIGHT_HOME names a drive's root or the user's home folder.</exception>
    public string DataFolder => DataFolderFor(
        GetVariable(HomeVariable),
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));

    /// <inheritdoc />
    public string? GetVariable(string name) => Environment.GetEnvironmentVariable(name);

    /// <summary>The data folder for a value of RELIGHT_HOME (null or blank: the usual one under local app data).</summary>
    /// <exception cref="IOException">The value names a drive's root or the user's home folder.</exception>
    public static string DataFolderFor(string? home, string userProfile, string localAppData)
    {
        if (string.IsNullOrWhiteSpace(home))
        {
            return Path.Combine(localAppData, "Relight");
        }

        var full = Path.GetFullPath(home);
        static string Trim(string path) => path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var root = Path.GetPathRoot(full);
        if (string.Equals(Trim(full), Trim(root ?? string.Empty), comparison) || (userProfile.Length > 0 && string.Equals(Trim(full), Trim(Path.GetFullPath(userProfile)), comparison)))
        {
            throw new IOException($"{HomeVariable} is set to {full}, a drive's root or your home folder. Relight keeps its data in a folder of its own and removes it again with --purge; it will not use that one. Point {HomeVariable} at an empty folder of its own, or remove the variable.");
        }

        return full;
    }
}
