using Relight.Core.Games;

namespace Relight.Core.Doctor;

/// <summary>Is this Windows, or a development simulation?</summary>
public sealed class PlatformCheck : IDoctorCheck
{
    public string Id => "platform";

    public string Title => "Windows";

    public bool NeedsGame => false;

    public CheckResult Run(GameState state) => state.Simulated
        ? new CheckResult(Id, Title, CheckStatus.Warn, "Not running on Windows: registry and process checks are simulated.", "Use this only for development. The game itself needs Windows 11.")
        : new CheckResult(Id, Title, CheckStatus.Pass, "Running on Windows.");
}

/// <summary>Was the game found?</summary>
public sealed class GameFoundCheck : IDoctorCheck
{
    public string Id => "game-found";

    public string Title => "Game folder";

    public bool NeedsGame => false;

    public CheckResult Run(GameState state) => state.Location.Found
        ? new CheckResult(Id, Title, CheckStatus.Pass, state.Location.Path!)
        : new CheckResult(Id, Title, CheckStatus.Fail, state.Location.Detail, "Install the game from Steam, or point at it with --game-dir.");
}

/// <summary>Is the exe one Relight knows, and is it Steam's?</summary>
public sealed class ExeBuildCheck : IDoctorCheck
{
    public string Id => "exe-build";

    public string Title => "Game exe";

    public bool NeedsGame => true;

    public CheckResult Run(GameState state) => state.Exe switch
    {
        { Kind: ExeKind.Known, Supported: true } exe => new CheckResult(Id, Title, CheckStatus.Pass, exe.Label),
        { Kind: ExeKind.Known } exe => new CheckResult(Id, Title, CheckStatus.Warn, exe.Label, "Relight targets Steam's own exe. Steam > Properties > Installed Files > Verify integrity puts it back."),
        { Kind: ExeKind.Unknown } => new CheckResult(Id, Title, CheckStatus.Fail, "The exe is not a build Relight knows (it may have been patched).", "Relight never changes a game it cannot identify. Steam's \"Verify integrity of game files\" restores the original."),
        _ => new CheckResult(Id, Title, CheckStatus.Fail, "The exe is missing.", "Steam's \"Verify integrity of game files\" restores it."),
    };
}

/// <summary>Is the game closed?</summary>
public sealed class GameNotRunningCheck : IDoctorCheck
{
    public string Id => "game-closed";

    public string Title => "Game is closed";

    public bool NeedsGame => true;

    public CheckResult Run(GameState state) => state.GameRunning
        ? new CheckResult(Id, Title, CheckStatus.Warn, "The game is running.", "Close it before installing or restoring anything.")
        : new CheckResult(Id, Title, CheckStatus.Pass, "The game is not running.");
}

/// <summary>Are there other mods that change the same things?</summary>
public sealed class ConflictsCheck : IDoctorCheck
{
    public string Id => "other-mods";

    public string Title => "Other mods";

    public bool NeedsGame => true;

    public CheckResult Run(GameState state)
    {
        var conflicts = state.Components.Where(c => c.Kind == SignatureKind.Conflict).ToList();
        if (conflicts.Count > 0)
        {
            return new CheckResult(Id, Title, CheckStatus.Fail, "Found: " + string.Join("; ", conflicts.Select(c => c.Name)) + ".", "Remove these first (use their own uninstall, or Steam's \"Verify integrity of game files\").");
        }

        var loaders = state.Components.Where(c => c.Kind == SignatureKind.Loader).ToList();
        return loaders.Count > 0
            ? new CheckResult(Id, Title, CheckStatus.Warn, "Found: " + string.Join("; ", loaders.Select(c => c.Name)) + ".", "These load other code into the game. They may overlap with Relight's fixes.")
            : new CheckResult(Id, Title, CheckStatus.Pass, "No conflicting mods found.");
    }
}

/// <summary>Is a Windows compatibility mode set on the exe? Those break in-memory patching.</summary>
public sealed class CompatibilityModeCheck : IDoctorCheck
{
    private static readonly string[] ModePrefixes = ["WIN", "VISTA", "NT4", "WINSRV"];

    public string Id => "compat-mode";

    public string Title => "Windows compatibility mode";

    public bool NeedsGame => true;

    public CheckResult Run(GameState state)
    {
        var modes = (state.CompatibilityFlags ?? string.Empty)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(token => ModePrefixes.Any(prefix => token.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        return modes.Count > 0
            ? new CheckResult(Id, Title, CheckStatus.Warn, "Set on the exe: " + string.Join(", ", modes) + ".", "Turn it off: right-click swkotor.exe > Properties > Compatibility. Old-Windows modes cause black screens with modern fixes.")
            : new CheckResult(Id, Title, CheckStatus.Pass, "No old-Windows compatibility mode is set.");
    }
}

/// <summary>Does the settings file exist yet?</summary>
public sealed class SettingsFileCheck : IDoctorCheck
{
    public string Id => "settings-file";

    public string Title => "Settings file";

    public bool NeedsGame => true;

    public CheckResult Run(GameState state) => state.IniExists
        ? new CheckResult(Id, Title, CheckStatus.Pass, "swkotor.ini exists.")
        : new CheckResult(Id, Title, CheckStatus.Warn, "swkotor.ini does not exist yet.", "Start the game once from Steam so it writes its settings.");
}

/// <summary>Is the game folder somewhere that is known to cause trouble?</summary>
public sealed class GamePathCheck : IDoctorCheck
{
    private const int LongPath = 180;

    public string Id => "game-path";

    public string Title => "Folder location";

    public bool NeedsGame => true;

    public CheckResult Run(GameState state)
    {
        var path = state.Location.Path!;
        if (path.Length > LongPath)
        {
            return new CheckResult(Id, Title, CheckStatus.Warn, $"The path is {path.Length} characters long.", "Old games and Windows limit paths to about 260 characters. A shorter Steam library path is safer.");
        }

        if (path.Any(c => c > 127))
        {
            return new CheckResult(Id, Title, CheckStatus.Warn, "The path contains characters outside plain ASCII.", "The game's engine handles such paths poorly. A Steam library in a plain-named folder is safer.");
        }

        return path.Contains("OneDrive", StringComparison.OrdinalIgnoreCase) || path.Contains("Documents", StringComparison.OrdinalIgnoreCase)
            ? new CheckResult(Id, Title, CheckStatus.Warn, "The game is inside a synced or protected folder.", "OneDrive sync and Windows \"Controlled folder access\" can block or undo changes there.")
            : new CheckResult(Id, Title, CheckStatus.Pass, "Nothing unusual about the folder.");
    }
}
