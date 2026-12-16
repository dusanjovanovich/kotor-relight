using System.IO.Abstractions;
using Relight.Core.Ports;

namespace Relight.Core.Games;

/// <summary>Finds the game folder: from --game-dir, or by reading Steam's library files.</summary>
public sealed class GameLocator(IFileSystem files, IRegistryStore registry, IEnvironment environment, IGameProfileProvider profiles, IFolderIdentity folders)
{
    /// <summary>Environment variable naming a Steam folder, used where there is no registry (development).</summary>
    public const string SteamRootVariable = "RELIGHT_STEAM_ROOT";

    private const string SteamKey = @"Software\Valve\Steam";

    /// <summary>Finds the game. Never throws for a missing game; the result says what was tried.</summary>
    public GameLocation Locate(string? gameDirOption)
    {
        var profile = profiles.Profile;
        if (!string.IsNullOrWhiteSpace(gameDirOption))
        {
            // Windows PowerShell 5.1 turns  "C:\Games\swkotor\"  into  C:\Games\swkotor"  (a backslash
            // before the closing quote escapes it): a quote is never part of a Windows path (H-C16).
            var given = gameDirOption.Trim().Trim('"').Trim();
            string folder;
            try
            {
                folder = files.Path.GetFullPath(given);
            }
            catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
            {
                return new GameLocation(false, null, LocationSource.None, $"--game-dir: '{gameDirOption}' is not a folder path.");
            }

            return files.File.Exists(files.Path.Combine(folder, profile.ExeName))
                ? new GameLocation(true, folder, LocationSource.Option, "Given with --game-dir.")
                : new GameLocation(false, null, LocationSource.None, $"No {profile.ExeName} in {folder}.");
        }

        var roots = SteamRoots();
        if (roots.Count == 0)
        {
            return new GameLocation(false, null, LocationSource.None, "Steam was not found on this computer.");
        }

        var found = roots.SelectMany(Libraries).Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(library => (Library: library, Folder: InstallFolder(library, profile)))
            .Where(f => f.Folder is not null)
            // One folder under two names (a junction left after Steam was moved, a link) is one game (H-C36, junction).
            .DistinctBy(f => folders.FinalPath(f.Folder!) ?? f.Folder, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (found.Count > 1)
        {
            return new GameLocation(true, found[0].Folder, LocationSource.Steam, $"Found in the Steam library {found[0].Library}, and in {found.Count - 1} more. Choose one with --game-dir.", Ambiguous: true);
        }

        if (found.Count == 1)
        {
            return new GameLocation(true, found[0].Folder, LocationSource.Steam, $"Found in the Steam library {found[0].Library}.");
        }

        return new GameLocation(false, null, LocationSource.None, "Steam is installed, but the game is not in any Steam library.");
    }

    /// <summary>
    /// The Steam folders to look in: the one a developer names with <see cref="SteamRootVariable"/>, and the one the
    /// registry names (SteamPath). The default place, %ProgramFiles(x86)%\Steam, is a fallback only: it is looked at
    /// when the registry names no folder that exists. Looked at always, an old Steam folder left there after Steam
    /// was moved made the game appear in two libraries, and install refused (H-C36, Steam root). Roots are told apart
    /// by their path text here; a junction that gives one game folder two names is seen through in <see cref="Locate"/>,
    /// where the game folders found are compared by their final paths.
    /// </summary>
    private List<string> SteamRoots()
    {
        List<string> Existing(params string?[] candidates) =>
        [
            .. candidates
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Select(c => files.Path.GetFullPath(c!))
                .Where(files.Directory.Exists),
        ];

        var named = Existing(registry.ReadString(SteamKey, "SteamPath"));
        var roots = Existing(environment.GetVariable(SteamRootVariable));
        roots.AddRange(named);
        if (named.Count == 0 && environment.GetVariable("ProgramFiles(x86)") is { } programFiles)
        {
            roots.AddRange(Existing(files.Path.Combine(programFiles, "Steam")));
        }

        return [.. roots.Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    private IEnumerable<string> Libraries(string steamRoot)
    {
        yield return steamRoot;
        var list = files.Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf");
        if (!files.File.Exists(list))
        {
            yield break;
        }

        foreach (var path in VdfReader.FindValues(files.File.ReadAllText(list), "path"))
        {
            if (!string.IsNullOrWhiteSpace(path) && files.Directory.Exists(path))
            {
                yield return files.Path.GetFullPath(path);
            }
        }
    }

    private string? InstallFolder(string library, GameProfile profile)
    {
        var manifest = files.Path.Combine(library, "steamapps", $"appmanifest_{profile.SteamAppId}.acf");
        if (!files.File.Exists(manifest))
        {
            return null;
        }

        var names = VdfReader.FindValues(files.File.ReadAllText(manifest), "installdir");
        var name = names.Count > 0 ? names[0] : null;

        // The folder name comes from a file; it must be a plain name, never a path that leads elsewhere.
        if (string.IsNullOrWhiteSpace(name) || name is "." or ".." || name.IndexOfAny(['/', '\\', ':']) >= 0)
        {
            return null;
        }

        var folder = files.Path.Combine(library, "steamapps", "common", name);
        return files.File.Exists(files.Path.Combine(folder, profile.ExeName)) ? folder : null;
    }
}
