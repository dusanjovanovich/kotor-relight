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
/// <param name="Found">True when a game folder with the exe was found.</param>
/// <param name="Path">The game folder.</param>
/// <param name="Source">How it was found.</param>
/// <param name="Detail">One line for people.</param>
/// <param name="Ambiguous">True when Steam has the game in more than one library and none was chosen with --game-dir.</param>
public sealed record GameLocation(bool Found, string? Path, LocationSource Source, string Detail, bool Ambiguous = false);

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
/// <param name="Kind">What kind of file it is.</param>
/// <param name="Size">Its size in bytes.</param>
/// <param name="Sha256">Its fingerprint.</param>
/// <param name="BuildId">The profile's name for this build.</param>
/// <param name="Label">The build, in words.</param>
/// <param name="Supported">True for the one build Relight changes.</param>
/// <param name="StartCalls">
/// Which of the Windows functions the loader's start gate watches this exe imports by name
/// (read from the file's import table, which Steam leaves readable). Empty means the gate cannot
/// be set and widescreen would always arrive too late.
/// </param>
public sealed record ExeInfo(ExeKind Kind, long Size, string? Sha256, string? BuildId, string Label, bool Supported, IReadOnlyList<string>? StartCalls = null);

/// <summary>Another mod (or Relight) recognised in the game folder.</summary>
public sealed record DetectedComponent(string Id, string Name, SignatureKind Kind, string Note);

/// <summary>One ini setting and its current value (null when absent).</summary>
public sealed record IniSetting(string Section, string Key, string? Value);

/// <summary>What the file called binkw32.dll in the game folder is.</summary>
public enum BinkKind
{
    /// <summary>There is no such file.</summary>
    Missing,

    /// <summary>
    /// The game's video library: a 32-bit DLL with its own code whose export table (names and numbers) is the one
    /// Relight's bundled loader forwards. A developer build without the loader cannot compare, and calls any such DLL this.
    /// </summary>
    Original,

    /// <summary>Relight's loader.</summary>
    RelightProxy,

    /// <summary>A DLL that passes calls on to another one and is not Relight's: another mod's loader.</summary>
    ForeignProxy,

    /// <summary>Not a 32-bit DLL at all.</summary>
    Invalid,

    /// <summary>
    /// A 32-bit DLL with its own code that is not the game's video library: its export table differs (another mod's
    /// stub-style proxy, another version of the library, or some other DLL under this name). Added in 1.0.0 (M5c/X3).
    /// </summary>
    Other,
}

/// <summary>The game's video library as found on disk.</summary>
public sealed record BinkInfo(BinkKind Kind, string? Sha256, long Size, IReadOnlyList<string> Exports)
{
    /// <summary>
    /// True for a 32-bit DLL with its own code (no forwarders, not Relight's loader), whatever its export table:
    /// <see cref="BinkKind.Original"/> or <see cref="BinkKind.Other"/>. Removal's rules are written for this shape,
    /// as they were before the two were told apart. A method, so it is not part of status --json.
    /// </summary>
    public bool HasOwnCode() => Kind is BinkKind.Original or BinkKind.Other;
}

/// <summary>Whether Relight is installed in this game folder, and in what shape.</summary>
public enum RelightStatus
{
    /// <summary>No trace of Relight.</summary>
    NotInstalled,

    /// <summary>Installed and every file is as Relight left it.</summary>
    Installed,

    /// <summary>Installed, but Steam's "Verify integrity of game files" put the game's own video library back, so nothing loads.</summary>
    RevertedBySteam,

    /// <summary>An install or removal did not finish.</summary>
    Interrupted,

    /// <summary>Installed, but files are missing or changed.</summary>
    Damaged,

    /// <summary>Relight's files are in the game folder but its record of the install is gone.</summary>
    Orphaned,
}

/// <summary>What the loader and the graphics fix reported the last time the game was started.</summary>
/// <param name="Found">A loader log exists.</param>
/// <param name="FixLoaded">The loader loaded the graphics fix.</param>
/// <param name="GuardsApplied">The loader applied the crash guards.</param>
/// <param name="FixHooks">The graphics fix's own line about its hooks, if any.</param>
/// <param name="FixAccepted">The graphics fix reported that the game accepted it before the renderer started.</param>
/// <param name="Lines">The loader's log, line by line.</param>
/// <param name="Strikes">How many starts in a row began applying and did not report a good end (the crash guard's count).</param>
/// <param name="Wide">The size the loader made the game accept, as "1920x1200"; null if it did not.</param>
/// <param name="GateReached">True when the loader got in before the game's own code ran.</param>
/// <param name="Interface">What the loader said about its interface step; null when the log has nothing on it. Not null when
/// the first line says "ui=off" (<see cref="InterfaceRun.SwitchedOff"/>), the crash guard's mark, which since loader 8 means
/// the HUD pinning is off; or when an older loader's interface scaler (loader 11, loaders 7 and older; removed in loader 12)
/// did not go in.</param>
public sealed record LoaderRun(bool Found, bool FixLoaded, bool GuardsApplied, string? FixHooks, bool FixAccepted, IReadOnlyList<string> Lines, int Strikes = 0, string? Wide = null, bool GateReached = false, InterfaceRun? Interface = null)
{
    /// <summary>The loader's own format number from the first line of its log ("relight-loader 4"); 0 if unknown.</summary>
    public int Version { get; init; }

    /// <summary>What the loader said about the save fix; null when the log has nothing on it.</summary>
    public SaveFixRun? SaveFix { get; init; }

    /// <summary>
    /// What loader 7 said about its nul guard, the wrapper that hands Intel's OpenGL driver NUL-terminated shader
    /// text from the graphics fix (M5g); null when the log has no "k1dc nul guard" line about it.
    /// </summary>
    public NulGuardRun? NulGuard { get; init; }

    /// <summary>
    /// What loader 8 said about pinning the game's HUD to the screen's edges (1.0.0-rc.9): the last "hud pinned" or
    /// "hud not pinned" line wins; null when the log says nothing about the HUD (and always for an older loader's log).
    /// </summary>
    public HudRun? Hud { get; init; }

    /// <summary>
    /// True when the log has the line the loader writes once it has begun changing the game's HUD: "applying hud"
    /// (loader 8), or "applying hud t=N" with its time (loader 9). A method, so it is not part of status --json.
    /// </summary>
    public bool AppliedHud() => Lines.Any(l => l == "applying hud" || TimeOf(l, "applying hud") is not null);

    /// <summary>
    /// True when the game ended within five seconds of the HUD's first change: loader 9 writes "applying hud t=N" at
    /// that change and "hud held" five seconds later, and this log has the first without the second after it. The
    /// crash guard then leaves the HUD pinning off at the next start, whatever else the log says, also after
    /// "healthy" (guard.c, rl_guard_decide: hud_watch; tests/contract/guard 26 to 36). Loader 8's line has no time
    /// and never counts here. A method, so it is not part of status --json.
    /// </summary>
    public bool HudEndedEarly()
    {
        var watch = false;
        foreach (var line in Lines)
        {
            if (TimeOf(line, "applying hud") is not null)
            {
                watch = true;
            }
            else if (line == "hud held")
            {
                watch = false;
            }
        }

        return watch;
    }

    /// <summary>
    /// True when the game's HUD was changed in this start: <see cref="AppliedHud"/>, or a "hud pinned" line (should
    /// the first be missing). A crash of such a start may be the HUD pinning's. A method, so it is not part of status --json.
    /// </summary>
    public bool HudChanged() => Version >= 8 && (AppliedHud() || Lines.Any(l => l.StartsWith("hud pinned ", StringComparison.Ordinal)));

    /// <summary>
    /// The loader's "stopped: ..." line, when it applied nothing on this start (the crash guard skipped it, relight.cfg
    /// is missing, unreadable or switched off, or the exe is not the known one); null otherwise. Such a log has no
    /// "applying". A method, so it is not part of status --json.
    /// </summary>
    public string? Stopped() => Lines.FirstOrDefault(l => l.StartsWith("stopped:", StringComparison.Ordinal));

    /// <summary>
    /// True when the crash guard keeps the HUD pinning off although relight.cfg asks for it: this start skipped it
    /// ("ui=off" on the log's first line, or a "hud skipped:" line), or this start died after the HUD was changed, or
    /// ended within five seconds of its first change (<see cref="HudEndedEarly"/>), or (loader 11, one flag for the
    /// whole interface step) died with the scaler or observe in, or ended such a session without "exit", so the next one will skip it
    /// (guard.c, rl_guard_decide). It stays off until 'relight install' removes the log.
    /// A game still running is not judged dead. A method, so it is not part of status --json.
    /// </summary>
    public bool HudOffByGuard(bool gameRunning) =>
        Interface is { SwitchedOff: true }
        || Lines.Any(l => l.StartsWith("hud skipped:", StringComparison.Ordinal))
        || (!gameRunning && (((AppliedHud() || Lines.Contains("applying ui")) && DiedAfterApplying()) || HudEndedEarly() || InterfaceSessionUnended()));

    /// <summary>
    /// True when the scaler or observe was in ("applying ui", loader 11) and the session has no "exit": the game crashed
    /// or was ended from outside at any time, "healthy" or not. The crash guard then keeps the interface step off at the
    /// next start (guard.c, rl_guard_decide: ui_session; tests/contract/guard 46 to 50). Only a log with
    /// "applying t=" (loader 6 on) is judged so: older loaders wrote no "exit". Loader 12 has no scaler and never writes
    /// "applying ui"; its guard still reads the line in a log loader 11 left, and so does this twin. A method, so it is
    /// not part of status --json.
    /// </summary>
    public bool InterfaceSessionUnended() => Lines.Contains("applying ui") && Lines.Any(l => TimeOf(l, "applying") is not null) && !Has("exit");

    /// <summary>
    /// What the loader's crash guard will make of this log at the next start: the twin of rl_guard_decide
    /// (native/loader/guard.c), checked case by case against tests/contract/guard. <see cref="Strikes"/> and the
    /// first line's "ui=off" are read as the guard reads them (StateReader.FirstLine). A method, so it is not part of
    /// status --json.
    /// </summary>
    public GuardVerdict NextStart()
    {
        var off = Interface is { SwitchedOff: true } || HudEndedEarly() || InterfaceSessionUnended();
        var died = DiedAfterApplying();
        if (died && (AppliedHud() || Lines.Contains("applying ui")))
        {
            return new GuardVerdict(Strikes, true, Strikes >= 2); // the interface step alone is held against it
        }

        if (died)
        {
            return new GuardVerdict(Strikes >= 8 ? 9 : Strikes + 1, off, true);
        }

        var ended = Lines.Contains("healthy") || Has("exit");
        var strikes = ended && Has("applying") ? 0 : Strikes; // a start that applied something and ended well: a clean slate
        return new GuardVerdict(strikes, off, strikes >= 2);
    }

    /// <summary>
    /// An "exit" this soon after "applying" (both with their times) is a start that died: the game's 2004 C runtime
    /// turns a crash into an orderly close, and nobody quits before the opening logos are over. The loader's
    /// RL_QUICK_EXIT_MS (native/loader/rl.h).
    /// </summary>
    public const uint QuickExitMs = 10_000;

    /// <summary>
    /// The start this log describes began changing the game ("applying") and never reported a good end
    /// ("healthy" or "exit"), or its "exit" came less than <see cref="QuickExitMs"/> after "applying" past the start
    /// gate (<see cref="QuickExit"/>; loader 6
    /// writes both with their times; an older log keeps the old meaning): the crash guard's strike. The one copy of
    /// that rule in the tool, the twin of rl_guard_died (native/loader/guard.c, tests/contract/guard); the install
    /// plan resets the guard on it and verify reports it. A method, so it is not part of status --json.
    /// </summary>
    public bool DiedAfterApplying() => Has("applying") && !Lines.Contains("healthy") && (!Has("exit") || QuickExit() is not null);

    /// <summary>
    /// How long after "applying" the game ended, when its "exit" came less than <see cref="QuickExitMs"/> after it
    /// (both with their times, as loader 6 writes them) and "gate reached" stands between the last "applying" line
    /// before that "exit" and the "exit": the game's own code ran. Without the gate a quick exit is Steam's wrapper
    /// handing the start on to Steam (or a DRM message closed at once), no crash (M5f native review). Null
    /// otherwise, and always for an older log. The loader's rule (native/loader/guard.c, died_in).
    /// </summary>
    public TimeSpan? QuickExit()
    {
        var applying = Lines.Select(l => TimeOf(l, "applying")).LastOrDefault(t => t is not null);
        var exitAt = Lines.ToList().FindLastIndex(l => TimeOf(l, "exit") is not null);
        if (applying is not { } from || exitAt < 0 || TimeOf(Lines[exitAt], "exit") is not { } to || unchecked(to - from) >= QuickExitMs)
        {
            return null;
        }

        var began = Lines.Take(exitAt).ToList().FindLastIndex(l => l == "applying" || TimeOf(l, "applying") is not null);
        if (began < 0 || !Lines.Skip(began + 1).Take(exitAt - began - 1).Contains("gate reached"))
        {
            return null;
        }

        return TimeSpan.FromMilliseconds(unchecked(to - from));
    }

    /// <summary>
    /// True when "gate reached" comes after the log's last "applying" line (timed or not): the game's own code ran on
    /// that start (the gate is set on every start that changes anything). A method, so it is not part of status --json.
    /// </summary>
    public bool GateReachedAfterApplying()
    {
        var began = Lines.ToList().FindLastIndex(l => l == "applying" || TimeOf(l, "applying") is not null);
        return began >= 0 && Lines.Skip(began + 1).Contains("gate reached");
    }

    /// <summary>
    /// True when the last start ended well: it ran past half a minute ("healthy") and did not die, or the game's own
    /// code ran ("gate reached" after "applying") and its "exit" came at least <see cref="QuickExitMs"/> after
    /// "applying" (both timed): an orderly close, not a strike. A quick exit without the gate is no strike but says
    /// nothing about the game (Steam's wrapper, a DRM message), and a start the crash guard skipped has no "applying":
    /// neither ended well. A method, so it is not part of status --json.
    /// </summary>
    public bool EndedWell()
    {
        if (!Has("applying") || DiedAfterApplying())
        {
            return false;
        }

        if (Lines.Contains("healthy"))
        {
            return true;
        }

        var applying = Lines.Select(l => TimeOf(l, "applying")).LastOrDefault(t => t is not null);
        return applying is { } from && ExitTime() is { } to && GateReachedAfterApplying() && unchecked(to - from) >= QuickExitMs;
    }

    /// <summary>The time on the log's "exit" line: milliseconds from the loader's load (about the process's start) to the close; null without one. A method, so it is not part of status --json.</summary>
    public uint? ExitTime() => Lines.Select(l => TimeOf(l, "exit")).LastOrDefault(t => t is not null);

    /// <summary>
    /// True when the log has this word as a whole line. "applying" and "exit" may carry their time since loader 6
    /// ("applying t=31"), as guard.c reads them.
    /// </summary>
    public bool Has(string word) => Lines.Any(l => l == word || TimeOf(l, word) is not null);

    /// <summary>
    /// The time of a line that is this word, " t=" and one to ten digits making at most 4294967295; null for any
    /// other line. The loader's line_timed (native/loader/guard.c).
    /// </summary>
    public static uint? TimeOf(string line, string word)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(word);
        var prefix = word + " t=";
        if (!line.StartsWith(prefix, StringComparison.Ordinal))
        {
            return null;
        }

        var digits = line[prefix.Length..];
        return digits.Length is >= 1 and <= 10 && digits.All(char.IsAsciiDigit)
            && ulong.Parse(digits, System.Globalization.CultureInfo.InvariantCulture) is var value && value <= uint.MaxValue
            ? (uint)value
            : null;
    }

    /// <summary>
    /// The save fix's counts in this log may be old: past the log's size limit the loader writes them only once
    /// more, when the game exits, and this start has no "exit". The one copy of that rule; verify judges nothing
    /// from such a session and the install plan does not switch the save fix on from it (final differential review F1).
    /// </summary>
    public bool SaveFixCountsStale() => !Has("exit") && Lines.Any(l => l.StartsWith("savefix: log size limit reached", StringComparison.Ordinal));
}

/// <summary>The crash guard's verdict on a log, for the start after it (rl_guard_decide).</summary>
/// <param name="Strikes">The count the next start writes on its first line.</param>
/// <param name="InterfaceOff">The interface step (the HUD pinning) stays off: the next first line says "ui=off".</param>
/// <param name="Skip">The next start applies nothing.</param>
public readonly record struct GuardVerdict(int Strikes, bool InterfaceOff, bool Skip);

/// <summary>The save fix at the last start of the game (docs/adr/0016).</summary>
/// <param name="Mode">"observe" or "on" when it went in; null when it did not.</param>
/// <param name="Problem">The loader's own words when it did not go in.</param>
/// <param name="Hits">How often the game came by (one for each resource of each save).</param>
/// <param name="Freed">on: buffers given back.</param>
/// <param name="Repeats">observe: buffers the game handed out again (so it frees them itself).</param>
/// <param name="Changed">observe: earlier buffers that no longer held what they held.</param>
/// <param name="Refused">Pointers that did not look like a buffer.</param>
/// <param name="Disarmed">on: the game's function did not behave like free(); the fix stopped itself.</param>
public sealed record SaveFixRun(string? Mode, string? Problem, int Hits, int Freed, int Repeats, int Changed, int Refused, bool Disarmed)
{
    /// <summary>Separate saves in that session (a pause of more than two seconds starts a new one).</summary>
    public int Saves { get; init; }
}

/// <summary>
/// The loader's nul guard at the last start (loader 7, M5g): it wraps the graphics fix's GetProcAddress import so the
/// fix's shader programs reach the OpenGL driver NUL-terminated. Intel's driver ignores the length the fix passes and
/// reads past the text, which crashed the game on Intel Arc a few seconds after start. The counts are the loader's
/// newest line of them.
/// </summary>
/// <param name="In">The guard went in ("k1dc nul guard in").</param>
/// <param name="Problem">Why it did not, in the loader's words ("test build" for a test build of the loader); null when it went in.</param>
/// <param name="Handed">Wrapper functions handed to the fix.</param>
/// <param name="Calls">Program-string calls seen.</param>
/// <param name="Terminated">Calls given a NUL-terminated copy.</param>
/// <param name="Passed">Calls passed on unchanged (other targets or formats, a negative length, no text).</param>
/// <param name="NoMem">Copies that could not be made; those calls went on unchanged.</param>
/// <param name="Missing">Calls with no driver function to pass them to.</param>
/// <param name="Declined">
/// Loader 10: lookups the guard declined to wrap (a later lookup of a name that returned another address than the
/// first), so the fix got the driver's own function there. The line's last count; 0 for loaders 7 to 9, which do not write it.
/// </param>
public sealed record NulGuardRun(bool In, string? Problem, uint Handed, uint Calls, uint Terminated, uint Passed, uint NoMem, uint Missing, uint Declined = 0);

/// <summary>
/// The game's HUD at the last start (loader 8 and later): pinned to the screen's edges at its original size, or why not.
/// </summary>
/// <param name="Pinned">The loader pinned it ("hud pinned ...").</param>
/// <param name="Layout">The HUD layout that was pinned ("mipc28x6"); null when not pinned.</param>
/// <param name="Base">The layout's own size ("800x600"); null when not pinned.</param>
/// <param name="Screen">The size it was pinned to ("1920x1080"); null when not pinned.</param>
/// <param name="Moved">Elements moved to the right or bottom edge.</param>
/// <param name="Kept">Elements left where they were (top left).</param>
/// <param name="Problem">Why it was not pinned, in the loader's words ("off in relight.cfg" for hud off); null when pinned.</param>
public sealed record HudRun(bool Pinned, string? Layout, string? Base, string? Screen, int Moved, int Kept, string? Problem)
{
    /// <summary>
    /// Elements stretched across the wider screen (loader 9: the pinned line's "stretched=K"); 0 for a loader 8 log,
    /// which has no such count.
    /// </summary>
    public int Stretched { get; init; }

    /// <summary>The <see cref="Problem"/> of a start with widescreen and hud=0 (the loader's "hud off in relight.cfg"): the pinning was not asked for then.</summary>
    public const string OffInSettings = "off in relight.cfg";

    /// <summary>The <see cref="Problem"/> of a start whose pinning went in but that loaded no HUD before "healthy": no trouble.</summary>
    public const string NoLayoutYet = "no HUD layout seen yet";

    /// <summary>
    /// The <see cref="Problem"/> of a start (loader 10) that loaded a HUD whose result line never reached the log
    /// ("hud: a HUD layout was seen; the line that says what became of it was lost"): the HUD did load; no trouble known.
    /// </summary>
    public const string ResultLost = "a HUD layout was seen; the line that says what became of it was lost";
}

/// <summary>
/// The interface step at the last start of the game. Since loader 8 it is the HUD pinning; the interface scaler of
/// loader 11 (1.1.0-rc.1) and of loaders 7 and older is removed (loader 12), and only these two marks of it are read.
/// </summary>
/// <param name="SwitchedOff">The crash guard has switched the interface step off: "ui=off" on the log's first line.</param>
/// <param name="Problem">An older loader's own words when its interface scaler did not go in ("ui not applied: ..." or
/// "ui skipped: ..."); null otherwise, and always for loader 12.</param>
public sealed record InterfaceRun(bool SwitchedOff, string? Problem);

/// <summary>Relight's own state in this game folder.</summary>
/// <param name="Status">The state.</param>
/// <param name="Summary">One line for people.</param>
/// <param name="Problems">What is wrong, when something is.</param>
/// <param name="LastRun">What happened the last time the game started.</param>
/// <param name="DataFolder">Where the journal and backups for this game are.</param>
/// <param name="Wide">The widescreen size this install was set up for, as "1920x1200"; null when widescreen is off.</param>
public sealed record RelightInfo(RelightStatus Status, string Summary, IReadOnlyList<string> Problems, LoaderRun LastRun, string? DataFolder, string? Wide = null)
{
    /// <summary>The save fix as set up: 0 off, 1 on, 2 observing.</summary>
    public int SaveFix { get; init; }

    /// <summary>The graphics fix as the loader's settings file sets it (k1dc=1); false when off or unknown.</summary>
    public bool GraphicsFix { get; init; }

    /// <summary>The HUD pinned to the screen's edges as the loader's settings file sets it (hud=1); false when off or unknown.</summary>
    public bool Hud { get; init; }

    /// <summary>Things worth knowing that are not problems, such as settings changed by hand.</summary>
    public IReadOnlyList<string> Notes { get; init; } = [];

    /// <summary>
    /// True while an earlier version's interface scaling is still in the folder: its settings (ui, uifonts, uirows) in
    /// relight.cfg, or a loader of Relight's in place that is not this version's. Told by the files, not by the log,
    /// whose first line may be older than the loader installed since (safety review M11). True unless both were read:
    /// a folder the reader stops at before it looks at them (interrupted, a record it cannot read) counts as still left.
    /// The reader's own fact for verify's advice, not part of the --json format (docs/json.md).
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool EarlierInterfaceLeft { get; init; } = true;
}

/// <summary>The main screen, as far as it can be read.</summary>
/// <param name="Current">How it is driven now.</param>
/// <param name="Modes">Every mode it offers.</param>
public sealed record DisplayInfo(Ports.DisplayMode? Current, IReadOnlyList<Ports.DisplayMode> Modes)
{
    /// <summary>True when the screen offers this size at 32-bit colour (at any refresh rate).</summary>
    public bool Offers(int width, int height) => Modes.Any(m => m.Width == width && m.Height == height && m.BitsPerPixel == 32);

    /// <summary>The refresh rates offered for a size at 32-bit colour.</summary>
    public IReadOnlyList<int> RatesFor(int width, int height) =>
        [.. Modes.Where(m => m.Width == width && m.Height == height && m.BitsPerPixel == 32).Select(m => m.RefreshRate).Distinct().Order()];
}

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
    bool Simulated,
    BinkInfo Bink,
    RelightInfo Relight,
    DisplayInfo Display)
{
    /// <summary>True when Relight itself runs elevated with UAC on (a full token, TokenElevationTypeFull): the changing commands refuse then.</summary>
    public bool Elevated { get; init; }

    /// <summary>
    /// True when the per-user compatibility flags are there but are not plain text (a list, a number):
    /// <see cref="CompatibilityFlags"/> is null then, and the value is a state Relight does not understand (rule 1).
    /// </summary>
    public bool CompatibilityFlagsOfOtherKind { get; init; }
}
