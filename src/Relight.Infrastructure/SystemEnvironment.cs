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

    /// <inheritdoc />
    public void ClaimDataFolder()
    {
        if (!string.IsNullOrWhiteSpace(GetVariable(HomeVariable)))
        {
            Claim(DataFolder);
        }
    }

    /// <summary>
    /// Creates a data folder named by RELIGHT_HOME if it is not there, and marks it as Relight's (a missing, empty, or
    /// earlier Relight's folder that <see cref="DataFolderFor"/> accepted). From then on purge may remove it.
    /// </summary>
    public static void Claim(string folder)
    {
        var marker = Path.Combine(folder, Core.Changes.GameFiles.DataFolderMarker);
        if (!File.Exists(marker))
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(marker, "This folder is Relight's data folder, named by the variable RELIGHT_HOME. 'relight uninstall --purge' removes it.\r\n");
        }
    }

    /// <summary>
    /// The data folder for a value of RELIGHT_HOME (null or blank: the usual one under local app data). A folder named by
    /// the variable must be missing, empty, carry Relight's mark (<see cref="Core.Changes.GameFiles.DataFolderMarker"/>),
    /// or hold nothing but Relight's own layout (an earlier Relight's folder, from before the mark: final M5e safety M2).
    /// Nothing is created or marked here: only a command that changes something does that (<see cref="Claim"/>).
    /// </summary>
    /// <exception cref="IOException">The value names a drive's root, the user's home folder, or a folder holding something else.</exception>
    public static string DataFolderFor(string? home, string userProfile, string localAppData)
    {
        if (string.IsNullOrWhiteSpace(home))
        {
            // .NET answers "" when the user's local application data folder is missing or cannot be read; a relative
            // answer would put Relight's records under whatever folder the tool was started from (2026-12-19).
            if (string.IsNullOrWhiteSpace(localAppData) || !Path.IsPathFullyQualified(localAppData))
            {
                throw new IOException($"Windows named no local application data folder for this user (LocalAppData), so Relight cannot tell where it keeps its records. Sign in with a working user profile, or point {HomeVariable} at an empty folder of its own.");
            }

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
        if (!File.Exists(marker) && Directory.Exists(full) && !OnlyRelightsLayout(full))
        {
            throw new IOException($"{HomeVariable} is set to {full}, a folder that holds files and is not one Relight made. Relight removes its data folder again with --purge, so it uses only an empty folder, or one it made. Point {HomeVariable} at an empty folder of its own, or remove the variable.");
        }

        return full;
    }

    /// <summary>
    /// True when a folder holds nothing but what Relight keeps in its data folder: games\&lt;16 hex digits&gt;\..., logs\
    /// with its daily logs and crash files, and the lock file. An empty folder passes too.
    /// </summary>
    private static bool OnlyRelightsLayout(string folder)
    {
        foreach (var entry in Directory.EnumerateFileSystemEntries(folder))
        {
            var name = Path.GetFileName(entry);
            var ok = name switch
            {
                "games" => Directory.Exists(entry) && Directory.EnumerateFileSystemEntries(entry).All(g => Directory.Exists(g) && IsGameId(Path.GetFileName(g))),
                "logs" => Directory.Exists(entry) && Directory.EnumerateFileSystemEntries(entry).All(l => File.Exists(l) && IsLogName(Path.GetFileName(l))),
                "lock" => File.Exists(entry),
                _ => false,
            };
            if (!ok)
            {
                return false;
            }
        }

        return true;
        static bool IsGameId(string name) => name.Length == 16 && name.All(char.IsAsciiHexDigit);
        static bool IsLogName(string name) =>
            (name.StartsWith("relight-", StringComparison.Ordinal) && name.EndsWith(".log", StringComparison.Ordinal))
            || (name.StartsWith("crash-", StringComparison.Ordinal) && name.EndsWith(".txt", StringComparison.Ordinal));
    }
}
