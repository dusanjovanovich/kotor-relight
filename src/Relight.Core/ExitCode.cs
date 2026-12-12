namespace Relight.Core;

/// <summary>The only exit codes the tool returns. One place, so scripts can rely on them.</summary>
public enum ExitCode
{
    /// <summary>The command did what was asked.</summary>
    Ok = 0,

    /// <summary>The command ran and found a failure (for example a failed doctor check).</summary>
    Failure = 1,

    /// <summary>The command line could not be understood.</summary>
    Usage = 2,

    /// <summary>The tool refused to act because the state is unknown or unsafe.</summary>
    Refused = 3,

    /// <summary>Cancelled with Ctrl+C.</summary>
    Cancelled = 130,
}
