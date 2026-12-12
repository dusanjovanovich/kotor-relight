namespace Relight.Core.Doctor;

/// <summary>The outcome of one doctor check.</summary>
public enum CheckStatus
{
    /// <summary>Fine.</summary>
    Pass,

    /// <summary>Works, but worth knowing.</summary>
    Warn,

    /// <summary>Relight would refuse to change the game in this state.</summary>
    Fail,

    /// <summary>Could not be checked (for example because the game was not found).</summary>
    Skip,
}

/// <summary>One line of the doctor report.</summary>
public sealed record CheckResult(string Id, string Title, CheckStatus Status, string Detail, string? Advice = null);

/// <summary>The whole doctor report.</summary>
public sealed record DoctorReport(IReadOnlyList<CheckResult> Checks)
{
    /// <summary>True when no check failed.</summary>
    public bool Healthy => Checks.All(c => c.Status != CheckStatus.Fail);
}
