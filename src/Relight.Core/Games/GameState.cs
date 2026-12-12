namespace Relight.Core.Games;

/// <summary>How the game folder was found.</summary>
public enum LocationSource
{
    /// <summary>Not found.</summary>
    None,

    /// <summary>Given with --game-dir.</summary>
    Option,

    /// <summary>Found through Steam's library files.</summary>
    Steam,
}

/// <summary>Where the game is, or why it was not found.</summary>
public sealed record GameLocation(bool Found, string? Path, LocationSource Source, string Detail);

/// <summary>What kind of exe is in the game folder.</summary>
public enum ExeKind
{
    /// <summary>No exe.</summary>
    Missing,

    /// <summary>A build listed in the profile.</summary>
    Known,

    /// <summary>Not a build Relight knows. Relight will not change a game in this state.</summary>
    Unknown,
}

/// <summary>The exe as found on disk.</summary>
public sealed record ExeInfo(ExeKind Kind, long Size, string? Sha256, string? BuildId, string Label, bool Supported);

/// <summary>Another mod (or Relight) recognised in the game folder.</summary>
public sealed record DetectedComponent(string Id, string Name, SignatureKind Kind, string Note);

/// <summary>One ini setting and its current value (null when absent).</summary>
public sealed record IniSetting(string Section, string Key, string? Value);

/// <summary>A read-only snapshot of the game install. Every command starts from one of these.</summary>
public sealed record GameState(
    string GameName,
    GameLocation Location,
    ExeInfo Exe,
    bool RelightInstalled,
    IReadOnlyList<DetectedComponent> Components,
    bool IniExists,
    IReadOnlyList<IniSetting> Settings,
    string? CompatibilityFlags,
    bool GameRunning,
    bool Simulated);
