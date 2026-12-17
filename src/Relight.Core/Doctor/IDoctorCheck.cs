using Relight.Core.Games;

namespace Relight.Core.Doctor;

/// <summary>
/// One health check. Checks only look at the snapshot they are given; they never change anything.
/// To add one: write a class, register it in the CLI's service list, add a test (docs/internals.md says how).
/// </summary>
public interface IDoctorCheck
{
    /// <summary>Stable id, used in JSON output.</summary>
    string Id { get; }

    /// <summary>Short title shown to the user.</summary>
    string Title { get; }

    /// <summary>False when the check only makes sense once the game has been found.</summary>
    bool NeedsGame { get; }

    /// <summary>Runs the check.</summary>
    CheckResult Run(GameState state);
}
