namespace Relight.Core.Ports;

/// <summary>What Windows itself wrote down about a crash of the game, or about refusing to load a file.</summary>
/// <param name="When">When it happened.</param>
/// <param name="Blocked">True when Windows refused to load a file (Smart App Control and its kin); false for a crash.</param>
/// <param name="Module">The file named: for a crash, the module the fault was in.</param>
/// <param name="Code">For a crash, the exception code as Windows prints it (for example c0000005).</param>
public sealed record CrashRecord(DateTimeOffset When, bool Blocked, string Module, string Code)
{
    /// <summary>For a crash: Windows' number for the process that crashed; null when the record does not give it.</summary>
    public int? ProcessId { get; init; }

    /// <summary>For a crash: when that process was created; null when the record does not give it.</summary>
    public DateTimeOffset? ProcessStarted { get; init; }

    /// <summary>For a crash: where in the module it happened, as Windows prints it (0x000e10ed); empty when not given.</summary>
    public string Offset { get; init; } = string.Empty;

    /// <summary>The module name Windows writes when it could not tell which module the fault was in.</summary>
    public const string UnknownModule = "unknown";

    /// <summary>
    /// True when this crash is of the process that ran from <paramref name="started"/> to <paramref name="ended"/>:
    /// the same process number when both are known (and the same start, against a number used again), else the
    /// same start within five seconds when the record gives it, else a time between the start and two minutes after
    /// the end (Windows writes the record when its report is done). A refusal to load a file is never a crash.
    /// </summary>
    public bool IsOf(int? processId, DateTimeOffset started, DateTimeOffset ended)
    {
        var close = TimeSpan.FromSeconds(5);
        if (Blocked)
        {
            return false;
        }

        if (ProcessId is { } id && processId is { } other && id != other)
        {
            return false;
        }

        if (ProcessStarted is { } began)
        {
            return (began - started).Duration() <= close;
        }

        return When >= started - close && When <= ended + TimeSpan.FromMinutes(2);
    }
}

/// <summary>
/// Windows' own record of recent trouble with one program: its Application log (crashes) and its
/// code-integrity log (files it refused to load). Reading only. Where the logs cannot be read,
/// there is simply nothing to report: that is never an error.
/// </summary>
public interface ICrashLog
{
    /// <summary>False where there is no such record to read (not Windows).</summary>
    bool Available { get; }

    /// <summary>The newest records about a program from the last few days, newest first.</summary>
    /// <param name="exeName">The program's file name, for example "swkotor.exe".</param>
    /// <param name="loaderName">A file whose refusal by Windows is of interest, for example "binkw32.dll" (the graphics fix it loads is looked for too).</param>
    /// <param name="since">Nothing older than this.</param>
    IReadOnlyList<CrashRecord> Recent(string exeName, string loaderName, DateTimeOffset since);
}
