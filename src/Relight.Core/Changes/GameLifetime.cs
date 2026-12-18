using System.Globalization;
using Relight.Core.Ports;

namespace Relight.Core.Changes;

/// <summary>
/// How long the game's process lived when `run` started it, how it ended, and Windows' crash record of it. A game that
/// ends within <see cref="EarlyEnd"/> did not get past its opening (M5f, the first real PC: 0.94 s and 3-4 s).
///
/// Two limits, two rules, on purpose (L1):
/// <list type="bullet">
/// <item><see cref="EarlyEnd"/>, 15 s from the process's creation to its end, is what `run` calls "ended early"
/// (outcome ended-early, exit code 1). It only reports; nothing is switched off by it.</item>
/// <item><see cref="Relight.Core.Games.LoaderRun.QuickExitMs"/>, 10 s from the loader's "applying" to its "exit" with
/// the game's own code running, is the crash guard's rule (RL_QUICK_EXIT_MS in native/loader/rl.h): such a start is a
/// strike, and the next start applies nothing.</item>
/// </list>
/// So an early end is called "a failed start" only with a sign of failure (<see cref="Failed"/>): Windows' crash
/// record, an exit code other than 0, or a log the crash guard counts. A close with code 0 between the two limits is
/// an early end the guard does not count, and `run` says so instead of calling it a crash.
/// </summary>
/// <param name="Lived">From the process's creation to its end, as Windows recorded them.</param>
/// <param name="ExitCode">Its exit code; null when Windows did not give one.</param>
/// <param name="Crash">For an early end: Windows' crash record of this very process; null when there is none.</param>
public sealed record GameLifetime(TimeSpan Lived, uint? ExitCode, CrashRecord? Crash)
{
    /// <summary>A game whose process ends sooner than this after it was created ended early (not the crash guard's limit: see the type).</summary>
    public static readonly TimeSpan EarlyEnd = TimeSpan.FromSeconds(15);

    /// <summary>When the process was created; null when that is not known.</summary>
    public DateTimeOffset? Started { get; init; }

    /// <summary>True when the process ended within <see cref="EarlyEnd"/>.</summary>
    public bool Early => Lived < EarlyEnd;

    /// <summary>
    /// True for an early end with a sign of failure: Windows recorded a crash of it, its exit code is not 0, or its own
    /// log is one the crash guard counts as a start that died (<see cref="Relight.Core.Games.LoaderRun.DiedAfterApplying"/>).
    /// </summary>
    public bool Failed(Relight.Core.Games.LoaderRun log, DateTimeOffset? logWritten)
    {
        ArgumentNullException.ThrowIfNull(log);
        return Early && (Crash is not null || ExitCode is not (null or 0) || (OwnLog(logWritten) && log.DiedAfterApplying()));
    }

    /// <summary>
    /// True when the loader's log on disk, last written at <paramref name="logWritten"/>, is this process's own: not
    /// written before the process was created (two seconds of slack for coarse file times). A process that ends before
    /// the loader has created its log leaves an earlier start's log behind, which says nothing about it. Without a
    /// known start the log is taken as its own; without a log there is none.
    /// </summary>
    public bool OwnLog(DateTimeOffset? logWritten) =>
        logWritten is { } written && (Started is not { } started || written >= started - TimeSpan.FromSeconds(2));

    /// <summary>
    /// The lifetime in words: "0.9 s", "12 s", "25 min", "2 h 5 min". Cut, never rounded up: 9.96 s is "9.9 s" and
    /// 14.96 s is "14 s", so a time under one of the limits is never shown as the limit itself.
    /// </summary>
    public string LivedText => Lived.TotalSeconds < 10 ? string.Create(CultureInfo.InvariantCulture, $"{Tenths / 10}.{Tenths % 10} s")
        : Lived.TotalSeconds < 60 ? ((int)Lived.TotalSeconds).ToString(CultureInfo.InvariantCulture) + " s"
        : Lived.TotalHours < 1 ? ((int)Lived.TotalMinutes).ToString(CultureInfo.InvariantCulture) + " min"
        : string.Create(CultureInfo.InvariantCulture, $"{(int)Lived.TotalHours} h {Lived.Minutes} min");

    /// <summary>Whole tenths of a second lived, counted in the clock's own units: 3.4 s is 34, never 33 (a floating-point product is not floored here).</summary>
    private long Tenths => Lived.Ticks / (TimeSpan.TicksPerSecond / 10);

    /// <summary>The exit code as people look it up: small ones as numbers, Windows' own codes in hex ("0xC0000005").</summary>
    public string? ExitCodeText => ExitCode is not { } code ? null
        : code >= 0x8000_0000 ? "0x" + code.ToString("X8", CultureInfo.InvariantCulture)
        : code.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// The lifetime of a process that has ended, with the matching crash record for an early end; null while it runs,
    /// when nothing was held, or when Windows' times make no sense.
    /// </summary>
    public static GameLifetime? Of(IWatchedProcess? process, ICrashLog crashes, string exe)
    {
        ArgumentNullException.ThrowIfNull(crashes);
        if (process?.Ending() is not { } end || end.When < process.Started)
        {
            return null;
        }

        var lived = end.When - process.Started;
        var crash = lived < EarlyEnd && crashes.Available
            ? crashes.Recent(exe, GameFiles.Proxy, process.Started.AddMinutes(-1)).FirstOrDefault(r => r.IsOf(process.Id, process.Started, end.When))
            : null;
        return new GameLifetime(lived, end.ExitCode, crash) { Started = process.Started };
    }

    /// <summary>
    /// True when this early end is a hand-on, not the game: exit code 0, no crash record, and no sign in the loader's
    /// log that the game itself ran. Steam's stub does this when the exe is started directly with Steam closed: it
    /// starts Steam and ends (C# review 1). The signs that it was the game: "gate reached" after "applying" (its own
    /// code ran; the crash guard reads such a start the same way, guard.c), or a "stopped:" line (L2: a start the crash
    /// guard skipped, or one switched off, has no "applying" and so no gate line; it is reported as what it is).
    /// A log older than the process is not its log (<see cref="OwnLog"/>): the stub ended before the loader wrote one.
    /// </summary>
    public bool HandedOn(Relight.Core.Games.LoaderRun log, DateTimeOffset? logWritten)
    {
        ArgumentNullException.ThrowIfNull(log);
        if (!Early || ExitCode != 0 || Crash is not null)
        {
            return false;
        }

        return !OwnLog(logWritten) || (log.Stopped() is null && !log.GateReachedAfterApplying());
    }

    /// <summary>
    /// A crash in words, as verify words it: where, then the code. A hang or a refusal is never a crash of a start (they
    /// are not matched to one: <see cref="CrashRecord.IsOf"/>), and is worded as what it is should one be passed.
    /// </summary>
    public static string Describe(CrashRecord crash, string exe)
    {
        ArgumentNullException.ThrowIfNull(crash);
        return crash.Kind switch
        {
            CrashKind.Hang => $"{exe} not responding (Windows closed it; a hang, not a crash)",
            CrashKind.Blocked => $"{crash.Module} refused by Windows (not a crash)",
            _ => $"{Verifier.Place(crash, exe)}, code {crash.Code}",
        };
    }
}
