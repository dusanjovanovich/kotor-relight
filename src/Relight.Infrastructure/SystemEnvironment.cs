using Relight.Core.Ports;

namespace Relight.Infrastructure;

/// <summary>The real machine.</summary>
public sealed class SystemEnvironment : IEnvironment
{
    /// <summary>
    /// Environment variable that moves Relight's data folder (the tests and eng/first-test.ps1 use it). A drive's
    /// root or the user's home folder is refused: purge and tidy delete Relight's files and empty folders there (H-C22).
    /// So is any folder that holds something and lacks Relight's mark (M5e A3).
    /// </summary>
    public const string HomeVariable = "RELIGHT_HOME";

    private readonly Lazy<string> dataFolder;

    /// <summary>Reads the data folder once, on first use: a purge removes it, and nothing may create it again afterwards.</summary>
    public SystemEnvironment() => dataFolder = new Lazy<string>(() => DataFolderFor(
        GetVariable(HomeVariable),
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)));

    /// <inheritdoc />
    public bool IsWindows => OperatingSystem.IsWindows();

    /// <inheritdoc />
    /// <exception cref="IOException">RELIGHT_HOME names a drive's root, the user's home folder, or a folder that is not Relight's.</exception>
    public string DataFolder => dataFolder.Value;

    /// <inheritdoc />
    public string? GetVariable(string name) => Environment.GetEnvironmentVariable(name);

    /// <summary>
    /// The data folder for a value of RELIGHT_HOME (null or blank: the usual one under local app data). A folder named by
    /// the variable must be missing, empty, or carry Relight's mark (<see cref="Core.Changes.GameFiles.DataFolderMarker"/>);
    /// a missing or empty one is created and marked here, on first use.
    /// </summary>
    /// <exception cref="IOException">The value names a drive's root, the user's home folder, or a folder holding something else.</exception>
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

        var marker = Path.Combine(full, Core.Changes.GameFiles.DataFolderMarker);
        if (!File.Exists(marker))
        {
            if (Directory.Exists(full) && Directory.EnumerateFileSystemEntries(full).Any())
            {
                throw new IOException($"{HomeVariable} is set to {full}, a folder that holds files and is not one Relight made. Relight removes its data folder again with --purge, so it uses only an empty folder, or one it made. Point {HomeVariable} at an empty folder of its own, or remove the variable.");
            }

            Directory.CreateDirectory(full);
            File.WriteAllText(marker, "This folder is Relight's data folder, named by the variable RELIGHT_HOME. 'relight uninstall --purge' removes it.\r\n");
        }

        return full;
    }
}
