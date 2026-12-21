using System.Globalization;
using System.Text;

namespace Relight.TestKit;

/// <summary>
/// Writes a loader log (relight\relight.log) the way the loader writes it: the lines of native/loader (loader.c,
/// interface.c, k1dc.c, save.c, apply.c) in the loader's own order and wording, for loader 8 (1.0.0-rc.9) to
/// loader 12, and for the older loaders whose logs the tool still reads (<see cref="For"/>: 4 to 7).
/// The one place in the tests that writes a loader's lines: <see cref="LoaderLog"/> (the end-to-end tests'
/// everyday starts) is built on it. A test says what happened on that start; the order, the line ends and the lines that are always there
/// come from here, so a fixture cannot be a log the loader would never write (test review T1).
///
/// The start itself (everything up to "done") is set with the methods of the first group, in any order: it is
/// written in the loader's order whatever the order of the calls. What happens afterwards (the HUD loading, counts,
/// "healthy", "exit") is appended in the order of the calls, as it is in time.
/// LoaderLogWordingTests holds every line written here against the log_text calls of native/loader.
/// </summary>
public sealed class LoaderLogBuilder
{
    private readonly int version;
    private readonly List<string> session = [];
    private int strikes;
    private bool uiOff;
    private string? stopped;
    private uint applyingAt = 31;
    private string fix = "k1dc loaded";
    private string? nulGuard = "k1dc nul guard in";
    private string? gate = "gate reached";
    private string[] memfix = ["memfix applied 4/4 waited=3 ms"];
    private string[] saveFix = ["savefix off"];
    private string[] wide = ["wide off"];
    private string? size;
    private bool wideIn;
    private bool uiRetired;
    private string[]? hud;
    private bool hudAsked = true;
    private bool hudIn;
    private bool hudSaid;
    private uint? hudTime;
    private bool hudHeld;
    private int hudResults;
    private bool ended;
    private int scaler;
    private uint gateSlotsLeft;
    private bool nulGuardPageLeft;
    private bool hudResultLost;
    private string? diedLog;
    private bool times;
    private string? codePageLeft;
    private string? puttingBack;

    private LoaderLogBuilder(int version) => this.version = version;

    /// <summary>What the graphics fix writes to logs\K1DriverCompat.log on a start that went well: the one copy in the tests.</summary>
    public const string FixLog = "hooks installed=28/28 waited=0.345\ncapability ati_fragment_shader=accepted\n";

    /// <summary>The line an older loader (up to 7) wrote when its crash guard kept the interface scaler off; no longer in the loader's source.</summary>
    private const string ScalerSkipped = "ui skipped: the game did not survive a start with it; off until 'relight install' is run";

    /// <summary>The line loaders 8 to 10 wrote for a ui= line in relight.cfg; loader 11 reads ui= again (ADR 0019).</summary>
    private const string UiRetiredLine = "ui retired: ignored";

    /// <summary>What <see cref="ScalerPanels"/> writes: a menu the scaler of loader 7 and older left alone, a font and a menu it enlarged.</summary>
    private static readonly string[] ScalerPanelLines = ["layout 0x0A001000 mainmenu16x12", "panel 0x0A001000 0,0,800,600 controls=14 left: not 640x480", "font fnt_d16x16b scaled", "panel 0x0A002000 0,0,640,480 controls=37 scaled"];

    /// <summary>
    /// Lines older loaders wrote that are no longer in the loader's source ("uinames applied": loader 7 and older;
    /// "ui off" and the interface scaler's lines: loader 11 and older, gone with loader 12).
    /// </summary>
    private static readonly string[] OlderLines =
    [
        ScalerSkipped, UiRetiredLine, "uinames applied", HudSkippedBefore11, "ui off",
        "applying ui", "ui applied s=2", "ui applied s=4", "uiwrap applied", "uifonts applied", "uirows applied 16/16",
        .. ScalerPanelLines,
    ];

    /// <summary>
    /// The end of loader 13's line for a code page given "read and execute" when its own protection was refused;
    /// loader 14 leaves the page writable instead (M14/N1), so the text is no longer in the loader's source.
    /// </summary>
    private const string ReadExecuteNow13 = "): the protection could not be put back; it is read and execute now (error ";

    /// <summary>The line loaders 8 to 10 wrote when the crash guard kept the HUD pinning off; loader 11 does not blame the HUD alone.</summary>
    private const string HudSkippedBefore11 = "hud skipped: the game did not survive a start with it; off until 'relight install' is run";

    /// <summary>Loader 11's line for the same (one flag for the whole interface step); loader 12 writes it word for word.</summary>
    public const string HudSkipped11 = "hud skipped: a start or session with the HUD or the interface changed did not end normally; off until 'relight install' is run";

    /// <summary>
    /// A start of the loader with this log format. 8 and later as <see cref="V8"/>, <see cref="V9"/> and <see cref="V10"/>.
    /// Older ones, as far as the tool still reads them: 7 (1.0.0-rc.8: the Intel workaround, no HUD lines, the
    /// interface scaler with <see cref="Scaler"/>), 6 (times on "applying" and "exit", the start gate), 5 (neither),
    /// 4 ("applying" only after the graphics fix was loaded).
    /// </summary>
    public static LoaderLogBuilder For(int version) =>
        version >= 4 ? new(version) : throw new ArgumentOutOfRangeException(nameof(version), "Loader logs before format 4 are typed out where a test needs one.");

    /// <summary>A start of loader 8 (1.0.0-rc.9): "hud pinned" without "stretched=", "applying hud" just before it.</summary>
    public static LoaderLogBuilder V8() => new(8);

    /// <summary>A start of loader 9: "hud pinned ... stretched=K", "hud stretch" lines, "applying hud" before the HUD's lines.</summary>
    public static LoaderLogBuilder V9() => new(9);

    /// <summary>A start of loader 10: as loader 9, and the counts of the workaround for Intel's driver end in "declined=N".</summary>
    public static LoaderLogBuilder V10() => new(10);

    // ---------------------------------------------------------------- the start, up to "done"

    /// <summary>The crash guard's count on the first line.</summary>
    public LoaderLogBuilder Strikes(int count)
    {
        strikes = count;
        return this;
    }

    /// <summary>"ui=off" on the first line: the crash guard keeps the interface step (the HUD pinning) off; with widescreen and hud=1 the loader then writes "hud skipped: ...".</summary>
    public LoaderLogBuilder GuardKeepsHudOff()
    {
        uiOff = true;
        return this;
    }

    /// <summary>The crash guard skipped this start: one strike ("the last start did not finish") or two.</summary>
    public LoaderLogBuilder SkippedByGuard()
    {
        stopped = strikes >= 2
            ? "stopped: two starts in a row did not finish; switched off until 'relight install' is run"
            : "stopped: the last start did not finish; nothing is applied this time";
        return this;
    }

    /// <summary>The loader stopped for another reason: the words after "stopped: " ("switched off in relight.cfg", "relight\relight.cfg is missing", ...).</summary>
    public LoaderLogBuilder Stopped(string why)
    {
        stopped = "stopped: " + why;
        return this;
    }

    /// <summary>The time on "applying" (milliseconds since the loader was loaded).</summary>
    public LoaderLogBuilder ApplyingAt(uint milliseconds)
    {
        applyingAt = milliseconds;
        return this;
    }

    /// <summary>k1dc=0.</summary>
    public LoaderLogBuilder GraphicsFixOff()
    {
        fix = "k1dc off in relight.cfg";
        nulGuard = null;
        return this;
    }

    /// <summary>The graphics fix was not loaded: the words after "k1dc refused: " ("Windows could not load it (error 1455)", "read error", ...).</summary>
    public LoaderLogBuilder GraphicsFixRefused(string why)
    {
        fix = "k1dc refused: " + why;
        nulGuard = null;
        return this;
    }

    /// <summary>The workaround for Intel's driver did not go in: one of k1dc.c's reasons ("the fix does not import GetProcAddress by name", ...).</summary>
    public LoaderLogBuilder NulGuardNotIn(string why)
    {
        nulGuard = "k1dc nul guard not in: " + why;
        return this;
    }

    /// <summary>
    /// The line after "k1dc loaded" about the workaround for Intel's driver, in the loader's words, or none at all
    /// (null: a loader 7 log that says nothing about it). "k1dc nul guard in" when not said.
    /// </summary>
    public LoaderLogBuilder NulGuardLine(string? line)
    {
        nulGuard = line;
        return this;
    }

    /// <summary>Loader 10: the start gate worked, but the protection of this many of the game's import slots could not be put back (the line after "gate reached").</summary>
    public LoaderLogBuilder GateSlotsLeftWritable(uint slots)
    {
        gateSlotsLeft = Ten(slots);
        return this;
    }

    /// <summary>Loader 10: the workaround for Intel's driver is in, but the protection of the graphics fix's import page could not be put back (the line after "k1dc nul guard in").</summary>
    public LoaderLogBuilder NulGuardPageLeftWritable()
    {
        nulGuardPageLeft = Ten(true);
        return this;
    }

    /// <summary>
    /// Loader 10: the game loaded a HUD, but the line that says what became of it never reached the log (its note
    /// found the ring full, or the log had no room). <see cref="Healthy"/> then writes "hud: a HUD layout was seen; ..."
    /// where it would have written "hud: no HUD layout seen".
    /// </summary>
    public LoaderLogBuilder HudResultLost()
    {
        hudResultLost = Ten(true);
        return this;
    }

    private T Ten<T>(T value) => version >= 10 ? value : throw new InvalidOperationException("Only loader 10 and later write this line.");

    private T Thirteen<T>(T value) => version >= 13 ? value : throw new InvalidOperationException("Only loader 13 and later write this line.");

    /// <summary>
    /// Loader 13: what became of the log of the start that died, copied to relight\relight.died.log by the start the
    /// guard skips (the line after the first). <paramref name="bytes"/> null: the last log was empty.
    /// </summary>
    public LoaderLogBuilder DiedLogKept(uint? bytes, bool longer = false, uint? error = null)
    {
        diedLog = Thirteen(bytes is not { } n ? "died log not kept: the last log is empty now"
            : error is { } e ? $"died log not kept whole: {n} bytes (error {e})"
            : longer ? $"died log kept: {n} bytes, the start of a longer log"
            : $"died log kept: {n} bytes");
        return this;
    }

    /// <summary>Loader 13: the times of the graphics fix's load and the start gate ("k1dc t=", "gate t="), and "alive t=" every 5 s until "healthy", at most five.</summary>
    public LoaderLogBuilder Times()
    {
        times = Thirteen(true);
        return this;
    }

    /// <summary>
    /// Loader 13 and later: a code page of <paramref name="group"/> whose protection could not be put back after the
    /// group was written: still writable, or (<paramref name="writable"/> false, loader 13 only) read and execute now.
    /// </summary>
    public LoaderLogBuilder CodePageLeft(string group, bool writable, uint error = 5)
    {
        codePageLeft = writable ? Thirteen($"code page 0x00401000 ({group}): the protection could not be put back; it stays writable (error {error})")
            : version == 13 ? $"code page 0x00401000 ({group}{ReadExecuteNow13}{error})"
            : throw new InvalidOperationException("Only loader 13 wrote \"it is read and execute now\"; loader 14 leaves the page writable (M14/N1).");
        return this;
    }

    /// <summary>Loader 13: a group whose write failed part way is put back (the line before loader 12's "not applied: write failed at").</summary>
    public LoaderLogBuilder PuttingBack(string group)
    {
        puttingBack = Thirteen($"putting back {group} after a failed write at 0x00401000");
        memfix = [puttingBack, $"{group} not applied: write failed at 0x00401000"];
        return this;
    }

    /// <summary>The game's first call did not reach the start gate in time.</summary>
    public LoaderLogBuilder GateMissed()
    {
        gate = "gate missed";
        return this;
    }

    /// <summary>memfix=0.</summary>
    public LoaderLogBuilder CrashGuardsOff()
    {
        memfix = ["memfix off in relight.cfg"];
        return this;
    }

    /// <summary>The crash guards did not go in: the places did not hold the expected code after the wait.</summary>
    public LoaderLogBuilder CrashGuardsNotApplied(uint waited = 10000)
    {
        memfix = [$"memfix not applied: after {waited} ms these places did not hold the expected code:", "  0x005DDE2C holds 8B 4E 04 51 E8"];
        return this;
    }

    /// <summary>The save fix went in: "observe" or "on" (with the evidence lines the loader logs first).</summary>
    public LoaderLogBuilder SaveFix(string mode)
    {
        saveFix =
        [
            "savefix code after the site 0x005DDE32:",
            "  8B 4E 04 51 E8 79 D9 11 00 83 C4 04",
            "savefix function 0x006FB7B2:",
            "  55 8B EC 51 53 56",
            "savefix function 0x006FB7B2 callers=212",
            "savefix other function 0x006FA390:",
            "  E9 5B 14 00 00 90",
            "savefix other function 0x006FA390 callers=1433",
            "savefix applied mode=" + mode,
        ];
        return this;
    }

    /// <summary>Widescreen went in at this size ("1920x1200"). With hud=1 (the default here, as for install) the HUD pinning goes in too.</summary>
    public LoaderLogBuilder Wide(string screen)
    {
        size = screen;
        wideIn = true;
        wide = ["wide applied " + screen];
        return this;
    }

    /// <summary>Widescreen was asked for but the gate was missed: too late for this session.</summary>
    public LoaderLogBuilder WideTooLate(string screen)
    {
        size = screen;
        wideIn = false;
        gate = "gate missed";
        wide = [$"wide not applied: too late, the game had already started ({screen})"];
        return this;
    }

    /// <summary>
    /// Loader 7 and older, with widescreen: the interface scaler went in at this whole-number scale (2 or 4), with
    /// its line-breaker guard, fonts, rows and layout names. With <see cref="GuardKeepsHudOff"/> ("ui=off") the
    /// loader skipped it instead. Dormant since loader 8, which never writes these lines.
    /// </summary>
    public LoaderLogBuilder Scaler(int scale)
    {
        if (version >= 8 || scale is not (2 or 4))
        {
            throw new InvalidOperationException("Only loader 7 and older scaled the interface, by 2 or by 4.");
        }

        scaler = scale;
        return this;
    }

    /// <summary>relight.cfg still has a ui= line (an install of 1.0.0-rc.8): "ui retired: ignored".</summary>
    public LoaderLogBuilder UiRetired()
    {
        if (version is < 8 or > 10)
        {
            throw new InvalidOperationException("Only loaders 8 to 10 wrote \"ui retired: ignored\".");
        }

        uiRetired = true;
        return this;
    }

    /// <summary>hud=0, or no hud line: with widescreen, "hud off in relight.cfg".</summary>
    public LoaderLogBuilder HudOff()
    {
        hudAsked = false;
        return this;
    }

    /// <summary>The HUD pinning did not go in at the start: the words after "hud not pinned: " ("no memory", "swkotor.ini does not ask for 1920x1200").</summary>
    public LoaderLogBuilder HudNotIn(string why)
    {
        hud = ["hud not pinned: " + why];
        return this;
    }

    /// <summary>The panel-loaded call of the HUD pinning did not go in: apply_group's own line, then the line the tool reads (loader 9).</summary>
    public LoaderLogBuilder HudCallNotIn()
    {
        hud = ["hud hooks in", "hud not applied: these places do not hold the expected code:", "  0x0040B8F0 holds 90 90 90 90 90 90", "hud not pinned: the panel-loaded call did not go in"];
        return this;
    }

    /// <summary>The time on loader 9's "applying hud t=N" line (41250 when not given). Loader 8's line has none.</summary>
    public LoaderLogBuilder HudChangedAt(uint milliseconds)
    {
        hudTime = milliseconds;
        return this;
    }

    // ---------------------------------------------------------------- the session, in the order of the calls

    /// <summary>
    /// The game loaded its HUD and the loader pinned it: the layout line, one "hud control" line (and for loader 9 one
    /// "hud stretch" line when something was stretched), and the "hud pinned" line. "applying hud" comes with the
    /// first of them: loader 9 writes it before the HUD's lines, loader 8 wrote it just before "hud pinned".
    /// </summary>
    /// <param name="held">Loader 9: the game was still running five seconds after the HUD's first change, so "hud held" follows (false: the game ended in those five seconds).</param>
    public LoaderLogBuilder HudPinned(int moved = 75, int kept = 30, int stretched = 3, string layout = "mipc28x6", string from = "800x600", bool held = true)
    {
        Before();
        if (!hudIn)
        {
            throw new InvalidOperationException("The HUD is pinned only on a start with widescreen in and the HUD pinning in.");
        }

        SayApplyingHud(version >= 9);
        session.Add("layout 0x0A3F1C20 " + layout);
        session.Add("hud control 548,6 -> " + (Width - 252).ToString(CultureInfo.InvariantCulture) + ",6");
        if (version >= 9 && stretched > 0)
        {
            session.Add($"hud stretch 3,129 -> 3,129 {Width - 6}x{Height - 267}");
        }

        SayApplyingHud(true);
        session.Add($"hud pinned {layout} {from} to {size}: moved={moved} kept={kept}" + (version >= 9 ? $" stretched={stretched}" : string.Empty));
        if (version >= 9 && held && !hudHeld)
        {
            hudHeld = true;
            session.Add("hud held");
        }

        hudResults++;
        return this;
    }

    /// <summary>The game loaded a HUD the loader left alone: one of interface.c's reasons ("a control is not as documented", "the game is not at the configured size", ...).</summary>
    public LoaderLogBuilder HudLeft(string why)
    {
        Before();
        session.Add("layout 0x0A3F1C20 mipc28x6");
        session.Add("hud not pinned: " + why);
        hudResults++;
        return this;
    }

    /// <summary>The HUD was changed and the game died before anything else was written: "applying hud" alone.</summary>
    public LoaderLogBuilder HudChangedOnly()
    {
        Before();
        SayApplyingHud(true);
        return this;
    }

    /// <summary>Loader 7 and older with the scaler in: the game loaded a menu the scaler left alone, a font and a menu it enlarged.</summary>
    public LoaderLogBuilder ScalerPanels()
    {
        Before();
        if (scaler == 0 || uiOff)
        {
            throw new InvalidOperationException("Panels are scaled only on a start with the interface scaler in.");
        }

        session.AddRange(ScalerPanelLines);
        return this;
    }

    /// <summary>The counts of the workaround for Intel's driver, written when they have changed.</summary>
    /// <param name="declined">Loader 10: lookups that got the driver's own function, unwrapped; the line's new last count. Loaders 7 to 9 have none.</param>
    public LoaderLogBuilder NulGuardCounts(uint handed, uint calls, uint terminated, uint passed = 0, uint noMem = 0, uint missing = 0, uint declined = 0)
    {
        Before();
        if (version < 7)
        {
            throw new InvalidOperationException("The workaround for Intel's driver came with loader 7.");
        }

        if (version < 10 && declined != 0)
        {
            throw new InvalidOperationException("Only loader 10 and later count declined lookups.");
        }

        session.Add($"k1dc nul guard handed={handed} calls={calls} terminated={terminated} passed={passed} nomem={noMem} missing={missing}" + (version >= 10 ? $" declined={declined}" : string.Empty));
        return this;
    }

    /// <summary>The save fix's counts in observe mode, written when they have changed.</summary>
    public LoaderLogBuilder SaveFixObserved(int saves, int hits, int distinct, int repeats = 0, int changed = 0, int refused = 0)
    {
        Before();
        session.Add($"savefix observed saves={saves} hits={hits} distinct={distinct} repeats={repeats} changed={changed} refused={refused}");
        return this;
    }

    /// <summary>The save fix's counts when it is on.</summary>
    public LoaderLogBuilder SaveFixFreed(int freed, int saves, int hits, int refused = 0, bool disarmed = false)
    {
        Before();
        session.Add($"savefix freed={freed} saves={saves} hits={hits} refused={refused}" + (disarmed ? " disarmed=1 (the function did not behave like free(); nothing more is freed)" : " disarmed=0"));
        return this;
    }

    /// <summary>The log reached its size budget: the save fix's counts are held back until the game exits.</summary>
    public LoaderLogBuilder SaveFixLogLimit()
    {
        Before();
        session.Add("savefix: log size limit reached; the counts are written once more when the game exits");
        return this;
    }

    /// <summary>Half a minute after the start the game is still running. With the HUD pinning in and no HUD loaded yet, the loader says so right after.</summary>
    public LoaderLogBuilder Healthy()
    {
        Before();
        session.Add("healthy");
        if (hudIn && hudResultLost)
        {
            session.Add("hud: a HUD layout was seen; the line that says what became of it was lost");
        }
        else if (hudIn && hudResults == 0)
        {
            session.Add("hud: no HUD layout seen");
        }

        return this;
    }

    /// <summary>The game closed (in the ordinary way, or ended by its runtime after a crash): an empty line, then "exit" with its time.</summary>
    public LoaderLogBuilder Exit(uint milliseconds)
    {
        Before();
        session.Add(string.Empty);
        session.Add(version >= 6 ? "exit t=" + milliseconds.ToString(CultureInfo.InvariantCulture) : "exit"); // loader 6 brought the times
        ended = true;
        return this;
    }

    /// <summary>The whole log, as <see cref="Text"/> gives it.</summary>
    public override string ToString() => Text();

    /// <summary>The whole log, lines ended CR LF as the loader ends them. Throws for a line in words the loader does not have.</summary>
    public string Text()
    {
        var lines = new List<string> { FirstLine() };
        if (diedLog is not null)
        {
            lines.Add(diedLog);
        }

        lines.AddRange(Start());
        if (times)
        {
            // After the session's own lines up to "healthy": the loader's thread writes them as time passes.
            var healthy = session.IndexOf("healthy");
            session.InsertRange(healthy < 0 ? session.Count : healthy, ["alive t=5031", "alive t=10031", "alive t=15031"]);
            times = false;
        }

        lines.AddRange(session);
        var text = new StringBuilder();
        foreach (var line in lines)
        {
            // Held against the loader's source: a line in words the loader does not have is a mistake in the test.
            if (!OlderLines.Contains(line) && !line.Contains(ReadExecuteNow13, StringComparison.Ordinal) && LoaderWords.Unknown(line) is { } unknown)
            {
                throw new InvalidOperationException($"The loader has no text \"{unknown}\" (in the line \"{line}\"): see the log_text calls in native/loader.");
            }

            text.Append(line).Append("\r\n");
        }

        return text.ToString();
    }

    /// <summary>The log's first line, without its line end: the format, the crash guard's count, and whether its interface step is switched off.</summary>
    public string FirstLine() => string.Create(CultureInfo.InvariantCulture, $"relight-loader {version} strikes={strikes} ui={(uiOff ? "off" : "on")}");

    /// <summary>The log as text: a builder can stand wherever a log's text is wanted.</summary>
    public static implicit operator string(LoaderLogBuilder log)
    {
        ArgumentNullException.ThrowIfNull(log);
        return log.Text();
    }

    private int Width => int.Parse(size!.Split('x')[0], CultureInfo.InvariantCulture);

    private int Height => int.Parse(size!.Split('x')[1], CultureInfo.InvariantCulture);

    /// <summary>Fixes what the start was before the first line of the session: whether the HUD pinning went in.</summary>
    private void Before()
    {
        if (ended)
        {
            throw new InvalidOperationException("Nothing is written after \"exit\".");
        }

        hudIn = version >= 8 && stopped is null && wideIn && hudAsked && !uiOff && hud is null;
    }

    private void SayApplyingHud(bool now)
    {
        if (now && !hudSaid)
        {
            hudSaid = true;
            // Loader 9 writes the line with its time; loader 8 wrote it bare.
            session.Add(version >= 9 ? "applying hud t=" + (hudTime ?? 41250).ToString(CultureInfo.InvariantCulture) : "applying hud");
        }
    }

    /// <summary>The lines of loader_thread after the first one, in its order (loader.c).</summary>
    private List<string> Start()
    {
        if (stopped is not null)
        {
            return [stopped, "done"];
        }

        // Loader 6 brought the times and the start gate, loader 7 the workaround for Intel's driver. Loader 4 wrote
        // "applying" only after the graphics fix was loaded (H-N1).
        var applying = version >= 6 ? "applying t=" + applyingAt.ToString(CultureInfo.InvariantCulture) : "applying";
        List<string> lines = version == 4 ? [fix, applying] : [applying, fix];
        if (nulGuard is not null && version >= 7)
        {
            lines.Add(nulGuard);
            if (nulGuardPageLeft && nulGuard == "k1dc nul guard in")
            {
                lines.Add("k1dc nul guard: the protection of the fix's import page could not be put back");
            }
        }

        if (times && fix == "k1dc loaded")
        {
            lines.Insert(lines.IndexOf(fix) + 1, "k1dc t=412");
        }

        if (gate is not null && version >= 6)
        {
            lines.Add(gate);
            if (times && gate == "gate reached")
            {
                lines.Add("gate t=1388");
            }
        }

        if (gateSlotsLeft != 0)
        {
            lines.Add($"gate: the protection of {gateSlotsLeft} import slot(s) could not be put back");
        }

        lines.AddRange(memfix);
        if (codePageLeft is not null)
        {
            lines.Add(codePageLeft);
        }

        lines.AddRange(saveFix);
        lines.AddRange(wide);
        if (version < 8)
        {
            // The interface scaler's own lines (dormant since loader 8), and no HUD lines at all.
            lines.AddRange(scaler == 0 || !wideIn ? ["ui off"]
                : uiOff ? [ScalerSkipped]
                : ["applying ui", "ui applied s=" + scaler.ToString(CultureInfo.InvariantCulture), "uiwrap applied", "uifonts applied", "uirows applied 16/16", "uinames applied"]);
        }
        else if (version < 12)
        {
            // Loader 12 has no interface scaler and no line about it.
            lines.Add(uiRetired ? UiRetiredLine : "ui off");
        }

        if (version < 8)
        {
        }
        else if (!hudAsked)
        {
            if (size is not null)
            {
                lines.Add("hud off in relight.cfg");
            }
        }
        else if (size is null)
        {
            // hud=1 is written only with widescreen: without it there is no hud line in relight.cfg, and none here.
        }
        else if (uiOff)
        {
            lines.Add(version >= 11 ? HudSkipped11 : HudSkippedBefore11);
        }
        else if (!wideIn)
        {
            lines.Add("hud not pinned: widescreen is not in");
        }
        else
        {
            lines.AddRange(hud ?? ["hud hooks in", "hud applied"]);
        }

        if (gate == "gate reached" && version >= 6)
        {
            lines.Add("gate released held=6 ms");
        }

        lines.Add("done");
        return lines;
    }
}
