namespace Relight.Core.Ports;

/// <summary>What Windows itself wrote down about a crash of the game, or about refusing to load a file.</summary>
/// <param name="When">When it happened.</param>
/// <param name="Blocked">True when Windows refused to load a file (Smart App Control and its kin); false for a crash.</param>
/// <param name="Module">The file named: for a crash, the module the fault was in.</param>
/// <param name="Code">For a crash, the exception code as Windows prints it (for example c0000005).</param>
public sealed record CrashRecord(DateTimeOffset When, bool Blocked, string Module, string Code);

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
