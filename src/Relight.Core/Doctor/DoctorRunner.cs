using Relight.Core.Games;

namespace Relight.Core.Doctor;

/// <summary>Runs every registered check against one snapshot of the game.</summary>
public sealed class DoctorRunner(IEnumerable<IDoctorCheck> checks)
{
    /// <summary>Runs the checks in registration order.</summary>
    public DoctorReport Run(GameState state) =>
        new([.. checks.Select(check => check.NeedsGame && !state.Location.Found
            ? new CheckResult(check.Id, check.Title, CheckStatus.Skip, "Skipped: the game was not found.")
            : check.Run(state))]);
}
