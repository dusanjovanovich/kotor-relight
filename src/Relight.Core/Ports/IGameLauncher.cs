namespace Relight.Core.Ports;

/// <summary>
/// Starts the game the way a player would. Nothing more: no arguments of our own, no elevated
/// rights, no waiting and no control over the game once it runs.
/// </summary>
public interface IGameLauncher
{
    /// <summary>False where the game cannot be started (not Windows).</summary>
    bool Available { get; }

    /// <summary>Asks Windows to start the game.</summary>
    /// <param name="gamePath">The game folder.</param>
    /// <param name="exeName">The game's exe in that folder.</param>
    /// <param name="steamAppId">Not null when Steam should start it (the game is in Steam's library): Steam's number for the game.</param>
    void Start(string gamePath, string exeName, string? steamAppId);
}
