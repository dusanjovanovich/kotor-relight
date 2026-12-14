using System.Globalization;
using Relight.Core.Ports;

namespace Relight.Core.Changes;

/// <summary>
/// How long the game's process lived when `run` started it, how it ended, and Windows' crash record of it. A game that
/// ends within <see cref="EarlyEnd"/> did not get past its opening: a failed start, whatever the loader's log ends with
/// (the game's 2004 C runtime turns a crash into an orderly close; M5f, the owner's PC: 0.94 s and 3-4 s).
/// </summary>
/// <param name="Lived">From the process's creation to its end, as Windows recorded them.</param>
/// <param name="ExitCode">Its exit code; null when Windows did not give one.</param>
/// <param name="Crash">For an early end: Windows' crash record of this very process; null when there is none.</param>
public sealed record GameLifetime(TimeSpan Lived, uint? ExitCode, CrashRecord? Crash)
{
    /// <summary>A game that ends sooner than this after its process was created has failed to start.</summary>
    public static readonly TimeSpan EarlyEnd = TimeSpan.FromSeconds(15);

    /// <summary>True for a failed start.</summary>
    public bool Early => Lived < EarlyEnd;

    /// <summary>The lifetime in words: "0.9 s", "12 s", "25 min", "2 h 5 min".</summary>
    public string LivedText => Lived.TotalSeconds < 10 ? Lived.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s"
        : Lived.TotalSeconds < 60 ? ((int)Math.Round(Lived.TotalSeconds)).ToString(CultureInfo.InvariantCulture) + " s"
        : Lived.TotalHours < 1 ? ((int)Lived.TotalMinutes).ToString(CultureInfo.InvariantCulture) + " min"
        : string.Create(CultureInfo.InvariantCulture, $"{(int)Lived.TotalHours} h {Lived.Minutes} min");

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
        return new GameLifetime(lived, end.ExitCode, crash);
    }

    /// <summary>
    /// True when this early end is a hand-on, not a failed start: exit code 0, no crash record, and the loader's log
    /// of it has no "gate reached" after "applying", so the game's own code never ran. Steam's stub does this when
    /// the exe is started directly with Steam closed: it starts Steam and ends (C# review 1). The crash guard reads
    /// such a start the same way (guard.c).
    /// </summary>
    public bool HandedOn(Relight.Core.Games.LoaderRun log)
    {
        ArgumentNullException.ThrowIfNull(log);
        return Early && ExitCode == 0 && Crash is null && !log.GateReachedAfterApplying();
    }

    /// <summary>A crash in words, as verify words it: where, then the code.</summary>
    public static string Describe(CrashRecord crash, string exe)
    {
        ArgumentNullException.ThrowIfNull(crash);
        return $"{Verifier.Place(crash, exe)}, code {crash.Code}";
    }
}
