using System.IO.Abstractions;
using Relight.Core.Games;

namespace Relight.Core.Changes;

/// <summary>How one recorded change compares with what is on the PC now.</summary>
public enum OpState
{
    /// <summary>As it was before Relight.</summary>
    Before,

    /// <summary>As Relight set it.</summary>
    After,

    /// <summary>Neither: someone else changed it.</summary>
    Other,
}

/// <summary>
/// Works out what state Relight is in by comparing the journal with the game folder. It only reads.
/// Nothing is stored about progress: the truth is always what is on disk.
/// </summary>
public sealed partial class StateReader(IFileSystem files, Ports.IRegistryStore registry, JournalStore journals, Ports.IPayloadStore? payload = null)
{
    /// <summary>The path of a file in the game folder, given with forward slashes.</summary>
    public string InGame(string gamePath, string relative) =>
        files.Path.Combine(gamePath, relative.Replace('/', files.Path.DirectorySeparatorChar));

    /// <summary>The fingerprint of a file, or null if it does not exist.</summary>
    public string? Fingerprint(string path) => files.File.Exists(path) ? GameFiles.Fingerprint(files.File.ReadAllBytes(path)) : null;

    /// <summary>Looks at binkw32.dll.</summary>
    public BinkInfo ReadBink(string gamePath) => Describe(InGame(gamePath, GameFiles.Proxy));

    /// <summary>Says what a DLL file is.</summary>
    public BinkInfo Describe(string path)
    {
        if (!files.File.Exists(path))
        {
            return new BinkInfo(BinkKind.Missing, null, 0, []);
        }

        var bytes = files.File.ReadAllBytes(path);
        var pe = PeImage.Read(bytes);
        var kind = !pe.Valid || !pe.Is32Bit || !pe.IsDll ? BinkKind.Invalid
            : pe.Exports.Contains(GameFiles.MarkerExport) ? BinkKind.RelightProxy
            : pe.Forwards ? BinkKind.ForeignProxy
            : gamesTable.Value is { } table && !table.SetEquals(pe.Exports.Zip(pe.Ordinals)) ? BinkKind.Other
            : BinkKind.Original;
        return new BinkInfo(kind, GameFiles.Fingerprint(bytes), bytes.Length, pe.Exports);
    }

    /// <summary>
    /// The export table of the game's own video library, as the bundled loader knows it: every name it forwards, with
    /// its number (native/loader/proxy.def repeats tests/contract/binkw32-exports.txt, and the build checks that).
    /// Null when there is no loader to ask (a developer build, a reader made without the payload) or it cannot be
    /// read: then a library is judged by its shape alone, as before (M5c/X3).
    /// </summary>
    private readonly Lazy<HashSet<(string Name, int Ordinal)>?> gamesTable = new(() =>
    {
        if (payload is not { Complete: true })
        {
            return null;
        }

        try
        {
            var loader = PeImage.Read(payload.Read("loader"));
            var table = loader.Exports.Zip(loader.Ordinals).Where(e => e.First != GameFiles.MarkerExport).ToHashSet();
            return loader.Valid && table.Count > 0 ? table : null;
        }
        catch (Exception e) when (e is InvalidDataException or IOException)
        {
            return null; // a bundled loader that does not match its fingerprint: doctor's "this copy" says so
        }
    });

    /// <summary>What of a library's export table is not the game's: names the loader does not forward, and how many of the game's are missing or numbered differently.</summary>
    public (IReadOnlyList<string> Unknown, int Missing) TableDifference(BinkInfo library)
    {
        ArgumentNullException.ThrowIfNull(library);
        if (gamesTable.Value is not { } table)
        {
            return ([], 0);
        }

        var names = table.Select(e => e.Name).ToHashSet(StringComparer.Ordinal);
        return ([.. library.Exports.Where(e => !names.Contains(e))], names.Count(n => !library.Exports.Contains(n)));
    }

    /// <summary>Compares one recorded change with the PC.</summary>
    public OpState StateOf(Journal journal, JournalOp op)
    {
        switch (op.Kind)
        {
            case OpKind.File:
                var hash = Fingerprint(InGame(journal.GamePath, op.Target));
                return hash == op.After ? OpState.After : hash == op.Before ? OpState.Before : OpState.Other;
            case OpKind.IniKey:
                var path = InGame(journal.GamePath, op.Target);
                var value = files.File.Exists(path) ? IniEditor.Parse(files.File.ReadAllBytes(path)).Get(op.Section!, op.Key!) : null;
                return value == op.After ? OpState.After : value == op.Before ? OpState.Before : OpState.Other;
            default:
                // A value of another kind than plain text says neither: a state Relight does not understand (rule 1).
                var flags = registry.ReadValue(GameFiles.LayersKey, op.Target);
                if (flags.IsOtherKind)
                {
                    return OpState.Other;
                }

                // For a removed mode Relight's state is the word being gone; the rest of the value is the player's.
                var has = HasToken(flags.Text, op.Key!);
                return op.Kind == OpKind.RegistryTokenRemoved ? (has ? OpState.Before : OpState.After) : (has ? OpState.After : OpState.Before);
        }
    }

    /// <summary>True when a recorded file is on disk exactly as this or an earlier install wrote it.</summary>
    public bool IsOurs(Journal journal, JournalOp op)
    {
        if (op.Kind == OpKind.IniKey)
        {
            var path = InGame(journal.GamePath, op.Target);
            var value = files.File.Exists(path) ? IniEditor.Parse(files.File.ReadAllBytes(path)).Get(op.Section!, op.Key!) : null;
            return value is not null && (value == op.After || value == op.Prior);
        }

        var hash = Fingerprint(InGame(journal.GamePath, op.Target));
        return hash is not null && (hash == op.After || hash == op.Prior);
    }

    /// <summary>True when a compatibility-flags value contains a word.</summary>
    public static bool HasToken(string? value, string token) =>
        (value ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(token, StringComparer.OrdinalIgnoreCase);

    /// <summary>The summary of an install whose record a newer Relight wrote.</summary>
    public const string RecordByNewer = "This install was made by a newer Relight.";

    /// <summary>The way out for <see cref="RecordByNewer"/>, as doctor and verify give it.</summary>
    public const string RecordByNewerAdvice = "Use that newer version of Relight to change or remove this install.";

    /// <summary>The summary of an install whose record cannot be read.</summary>
    public const string RecordUnreadable = "Relight's record of this install cannot be read.";

    /// <summary>The way out for <see cref="RecordUnreadable"/>, as doctor and verify give it: install, restore and a plain uninstall all refuse there.</summary>
    public const string RecordUnreadableAdvice = "Run 'relight uninstall --forget-record', then 'relight install'.";

    /// <summary>Relight's state in a game folder.</summary>
    public RelightInfo Read(string gamePath, BinkInfo bink)
    {
        var run = ReadLastRun(gamePath);
        var folder = journals.FolderFor(gamePath);
        Journal? journal;
        try
        {
            journal = journals.Read(gamePath);
        }
        catch (InvalidDataException e) when (JournalStore.IsNewer(e))
        {
            return new RelightInfo(RelightStatus.Damaged, RecordByNewer, [e.Message, "Use that version of Relight for this game."], run, folder);
        }
        catch (InvalidDataException e)
        {
            return new RelightInfo(RelightStatus.Damaged, RecordUnreadable, [e.Message, "'relight uninstall --forget-record' removes Relight's files without it."], run, folder);
        }

        if (journal is null)
        {
            var traces = bink.Kind == BinkKind.RelightProxy || files.File.Exists(InGame(gamePath, GameFiles.Config)) || files.File.Exists(InGame(gamePath, GameFiles.Original));
            return traces
                ? new RelightInfo(RelightStatus.Orphaned, "Relight's files are here, but its record of the install is missing.", [], run, null)
                : new RelightInfo(RelightStatus.NotInstalled, "Not installed.", [], run, null);
        }

        if (journal.Schema > Journal.CurrentSchema)
        {
            return new RelightInfo(RelightStatus.Damaged, RecordByNewer, [$"Journal format {journal.Schema}; this tool understands {Journal.CurrentSchema}."], run, folder);
        }

        if (journal.Phase != JournalPhase.Installed)
        {
            var what = journal.Phase == JournalPhase.Installing ? "An install" : "A removal";
            return new RelightInfo(RelightStatus.Interrupted, what + " did not finish.", [], run, folder);
        }

        var problems = new List<string>();
        var notes = new List<string>();
        var reverted = false;
        var config = ReadConfig(gamePath);
        foreach (var op in journal.Ops.Where(o => o.Kind == OpKind.File))
        {
            var state = StateOf(journal, op);
            if (state == OpState.After)
            {
                continue;
            }

            if (op.Target == GameFiles.Config && config is not null)
            {
                // The settings file is meant to be edited. What matters is what the loader makes of it.
                if (config.Sound)
                {
                    // "Keeps that" only where install keeps it: a switch set by hand, yes; enabled=0 and another size,
                    // no (install writes enabled=1 and the recorded size back; the notes below say so). IMP-03.
                    // Interface scaling set by hand is the one choice a plain install does not keep (InstallPlanner.Interface).
                    var scaling = config.InterfaceScale >= 2;
                    var kept = config.Enabled && config.Wide == WideOf(journal) && !scaling;
                    var dropped = scaling ? " A plain 'relight install' takes the interface scaling out (an experiment, set only by Relight); 'relight install --ui-scale on' sets it." : string.Empty;
                    notes.Add($"{GameFiles.Config.Replace('/', '\\')} was edited by hand. In effect: {config.Describe()}.{(kept ? " 'relight install' keeps that." : string.Empty)}{dropped}");
                }
                else
                {
                    problems.AddRange(config.Ignored.Select(i => $"{GameFiles.Config.Replace('/', '\\')}: {i}."));
                    problems.AddRange(config.Unknown.Select(u => $"{GameFiles.Config.Replace('/', '\\')}: the loader does not know the line \"{u}\"."));
                }

                continue;
            }

            if (op.Target == GameFiles.Proxy && state == OpState.Before)
            {
                reverted = true;
                continue;
            }

            problems.Add(files.File.Exists(InGame(gamePath, op.Target)) ? $"{op.Target} has been changed." : $"{op.Target} is missing.");
        }

        // What is in effect is what the settings file says; the record only says what install wrote.
        var size = (config is null ? WideOf(journal) : config.Wide)?.ToString();
        // The interface as the loader will run it (ADR 0019): 0 original size, 1 observed, 2 or 3 enlarged. A file as an
        // install of 1.0.0-rc.8 left it has ui=2 at 1920-wide sizes (or ui=4 at 3840x2160), which loader 11 does not take.
        var scale = config?.InterfaceScale ?? 0;
        var configOp = journal.Ops.FirstOrDefault(o => o.Kind == OpKind.File && o.Target == GameFiles.Config);
        if (config is not null && scale == 0 && configOp is not null && StateOf(journal, configOp) == OpState.After
            && InterfaceKeys.Where(config.Present.Contains).ToList() is { Count: > 0 } stale)
        {
            notes.Add($"{GameFiles.Config.Replace('/', '\\')} has interface settings from an earlier version that the loader does not take ({string.Join(", ", stale)}); 'relight install' removes them.");
        }

        if (config is { Enabled: false })
        {
            notes.Add("Relight is switched off in its settings file (enabled is not 1): the game starts as if Relight were not there. 'relight install' switches it back on.");
        }

        if (config is not null && WideOf(journal) is { } recorded && config.Wide != recorded && config.Sound)
        {
            notes.Add($"The game's settings were set up for {recorded}, but the loader's settings file says {config.Wide?.ToString() ?? "no widescreen"}: the game will fall back to a small 4:3 picture. 'relight install --resolution {recorded}' puts the two in step.");
        }

        return (problems.Count > 0 ? new RelightInfo(RelightStatus.Damaged, "Installed, but some files are not as Relight left them.", problems, run, folder, size, scale)
            : reverted ? new RelightInfo(RelightStatus.RevertedBySteam, "Installed, but the game's own video library is back (Steam's file check does this), so Relight does not load.", [], run, folder, size, scale)
            : new RelightInfo(RelightStatus.Installed, "Installed.", [], run, folder, size, scale)) with
        { Notes = notes, SaveFix = config?.SaveFix ?? 0, GraphicsFix = config?.GraphicsFix ?? false, Hud = config?.Hud ?? false };
    }

    /// <summary>The loader's interface keys in relight.cfg (ADR 0019).</summary>
    internal static readonly string[] InterfaceKeys = ["ui", "uifonts", "uirows"];

    /// <summary>The loader's settings file in the game folder as the loader will read it, or null if there is none.</summary>
    public LoaderConfig? ReadConfig(string gamePath)
    {
        var path = InGame(gamePath, GameFiles.Config);
        return files.File.Exists(path) ? LoaderConfig.Parse(System.Text.Encoding.Latin1.GetString(files.File.ReadAllBytes(path))) : null;
    }

    /// <summary>The widescreen size a journal was set up for: it records Width and Height only then.</summary>
    public static ScreenSize? WideOf(Journal? journal)
    {
        var width = journal?.Ops.FirstOrDefault(o => o.Kind == OpKind.IniKey && o.Key == "Width")?.After;
        var height = journal?.Ops.FirstOrDefault(o => o.Kind == OpKind.IniKey && o.Key == "Height")?.After;
        return width is null || height is null ? null : ScreenSize.Parse($"{width}x{height}");
    }

    /// <summary>The size the game had before an install switched widescreen on, if the journal records one.</summary>
    public static ScreenSize? BeforeWide(Journal? journal)
    {
        var width = journal?.Ops.FirstOrDefault(o => o.Kind == OpKind.IniKey && o.Key == "Width")?.Before;
        var height = journal?.Ops.FirstOrDefault(o => o.Kind == OpKind.IniKey && o.Key == "Height")?.Before;
        return width is null || height is null ? null : ScreenSize.Parse($"{width}x{height}");
    }

    private LoaderRun ReadLastRun(string gamePath)
    {
        var log = InGame(gamePath, GameFiles.LoaderLog);
        if (!files.File.Exists(log))
        {
            return new LoaderRun(false, false, false, null, false, []);
        }

        var lines = ReadLines(log, asTheGuard: true, out var first);
        var fix = ReadLines(InGame(gamePath, GameFiles.FixLog), asTheGuard: false, out _);
        const string wide = "wide applied ";
        var header = lines.Count > 0 ? lines[0] : string.Empty;
        var (count, interfaceOff) = FirstLine(first);
        var run = new LoaderRun(
            true,
            lines.Any(l => l.StartsWith("k1dc loaded", StringComparison.Ordinal)),
            lines.Any(l => l.StartsWith("memfix applied ", StringComparison.Ordinal)),
            fix.FirstOrDefault(l => l.Contains("hooks ", StringComparison.Ordinal)),
            fix.Any(l => l.Contains("ati_fragment_shader=accepted", StringComparison.Ordinal)),
            lines,
            count,
            lines.FirstOrDefault(l => l.StartsWith(wide, StringComparison.Ordinal))?[wide.Length..],
            lines.Any(l => l == "gate reached"),
            ReadInterface(interfaceOff, lines))
        {
            Version = VersionOf(header),
            SaveFix = ReadSaveFix(lines),
            NulGuard = ReadNulGuard(lines),
        };
        return run.Version >= 8 ? run with { Hud = ReadHud(lines) } : run;
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"^hud pinned ([!-~]{1,64}) ([0-9]{1,5})x([0-9]{1,5}) to ([0-9]{1,5})x([0-9]{1,5}): moved=([0-9]{1,9}) kept=([0-9]{1,9})(?: stretched=([0-9]{1,9}))?$")]
    private static partial System.Text.RegularExpressions.Regex HudPinned();

    /// <summary>
    /// The loader's HUD lines (loader 8 and later): "hud pinned LAYOUT WxH to WxH: moved=N kept=M" (loader 9 adds
    /// " stretched=K"), "hud not pinned: REASON" or "hud skipped: REASON" (the crash guard switched the pinning off),
    /// the newest of them winning (the HUD is built again on area changes); "hud: no HUD layout seen" (written at
    /// "healthy" when the pinning went in but no HUD had loaded yet), or loader 10's "hud: a HUD layout was seen; the
    /// line that says what became of it was lost" in its place; "hud off in relight.cfg" when switched off. The
    /// "hud control" and "hud stretch" lines (one per element, for a report's reader) are not read.
    /// </summary>
    private static HudRun? ReadHud(List<string> lines)
    {
        const string notPinned = "hud not pinned: ";
        const string skipped = "hud skipped: ";
        for (var i = lines.Count - 1; i >= 0; i--)
        {
            if (lines[i] == "hud: no HUD layout seen")
            {
                return new HudRun(false, null, null, null, 0, 0, HudRun.NoLayoutYet);
            }

            // Loader 10: a HUD did load, and its result line never reached the log. Not "no layout seen yet".
            if (lines[i] == "hud: " + HudRun.ResultLost)
            {
                return new HudRun(false, null, null, null, 0, 0, HudRun.ResultLost);
            }

            if (lines[i].StartsWith(skipped, StringComparison.Ordinal) && lines[i].Length > skipped.Length)
            {
                return new HudRun(false, null, null, null, 0, 0, lines[i][skipped.Length..]);
            }

            if (HudPinned().Match(lines[i]) is { Success: true } match)
            {
                string Group(int n) => match.Groups[n].Value;
                static string Size(string width, string height) => int.Parse(width, System.Globalization.CultureInfo.InvariantCulture).ToString(System.Globalization.CultureInfo.InvariantCulture) + "x" + int.Parse(height, System.Globalization.CultureInfo.InvariantCulture).ToString(System.Globalization.CultureInfo.InvariantCulture);
                return new HudRun(true, Group(1), Size(Group(2), Group(3)), Size(Group(4), Group(5)), int.Parse(Group(6), System.Globalization.CultureInfo.InvariantCulture), int.Parse(Group(7), System.Globalization.CultureInfo.InvariantCulture), null)
                {
                    Stretched = match.Groups[8].Success ? int.Parse(Group(8), System.Globalization.CultureInfo.InvariantCulture) : 0,
                };
            }

            if (lines[i].StartsWith(notPinned, StringComparison.Ordinal) && lines[i].Length > notPinned.Length)
            {
                return new HudRun(false, null, null, null, 0, 0, lines[i][notPinned.Length..]);
            }
        }

        return lines.Contains("hud off in relight.cfg") ? new HudRun(false, null, null, null, 0, 0, HudRun.OffInSettings) : null;
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"^k1dc nul guard handed=([0-9]{1,10}) calls=([0-9]{1,10}) terminated=([0-9]{1,10}) passed=([0-9]{1,10}) nomem=([0-9]{1,10}) missing=([0-9]{1,10})(?: declined=([0-9]{1,10}))?$")]
    private static partial System.Text.RegularExpressions.Regex NulGuardCounts();

    /// <summary>
    /// Loader 7's nul guard (M5g): one exact line on whether it went in, then its counts, written again whenever they
    /// grow. Loader 10 adds a last count, " declined=N"; a line of loaders 7 to 9 ends at "missing=N" and reads as 0 declined.
    /// </summary>
    private static NulGuardRun? ReadNulGuard(List<string> lines)
    {
        const string notIn = "k1dc nul guard not in: ";
        var went = lines.Contains("k1dc nul guard in");
        var problem = lines.FirstOrDefault(l => l.StartsWith(notIn, StringComparison.Ordinal))?[notIn.Length..]
            ?? (lines.Contains("k1dc nul guard off (test build)") ? "test build" : null);
        if (!went && problem is null)
        {
            return null;
        }

        // The newest line whose counts all fit in 32 bits (a count past 4294967295 is no count the loader wrote, and
        // such a line is skipped whole). Six counts, and loader 10's seventh when the line has it.
        static uint[]? Counts(string line)
        {
            var match = NulGuardCounts().Match(line);
            if (!match.Success)
            {
                return null;
            }

            var values = new uint[7];
            for (var i = 0; i < values.Length; i++)
            {
                var group = match.Groups[i + 1];
                if (group.Success && !uint.TryParse(group.Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out values[i]))
                {
                    return null;
                }
            }

            return values;
        }

        var c = lines.AsEnumerable().Reverse().Select(Counts).FirstOrDefault(v => v is not null) ?? new uint[7];
        return new NulGuardRun(went, went ? null : problem, c[0], c[1], c[2], c[3], c[4], c[5], c[6]);
    }

    private const string LoaderName = "relight-loader ";

    /// <summary>
    /// The loader's format number from the first line of its log, "relight-loader 9 strikes=0 ui=on": one to four
    /// digits, ended by a space or by the line. 0 for anything else (M2: read as one digit, loader 10 was loader 1).
    /// </summary>
    internal static int VersionOf(string header)
    {
        if (!header.StartsWith(LoaderName, StringComparison.Ordinal))
        {
            return 0;
        }

        var rest = header.AsSpan(LoaderName.Length);
        var end = rest.IndexOf(' ');
        var digits = end < 0 ? rest : rest[..end];
        if (digits.Length is < 1 or > 4)
        {
            return 0;
        }

        var version = 0;
        foreach (var c in digits)
        {
            if (!char.IsAsciiDigit(c))
            {
                return 0;
            }

            version = (version * 10) + (c - '0');
        }

        return version;
    }

    /// <summary>A number after "name=" in a log line, or 0.</summary>
    private static int Number(string line, string name)
    {
        var at = line.IndexOf(" " + name + "=", StringComparison.Ordinal);
        if (at < 0)
        {
            return 0;
        }

        var digits = new string([.. line[(at + name.Length + 2)..].TakeWhile(char.IsAsciiDigit)]);
        return digits.Length is > 0 and < 10 ? int.Parse(digits, System.Globalization.CultureInfo.InvariantCulture) : 0;
    }

    private static SaveFixRun? ReadSaveFix(List<string> lines)
    {
        const string applied = "savefix applied mode=";
        var went = lines.FirstOrDefault(l => l.StartsWith(applied, StringComparison.Ordinal));
        var problem = lines.FirstOrDefault(l => l.StartsWith("savefix not applied", StringComparison.Ordinal));
        if (went is null && problem is null)
        {
            return null;
        }

        // The loader writes its counts again whenever they have grown: the last line is the newest.
        var last = lines.LastOrDefault(l => l.StartsWith("savefix observed ", StringComparison.Ordinal) || l.StartsWith("savefix freed=", StringComparison.Ordinal)) ?? string.Empty;
        return new SaveFixRun(went?[applied.Length..], problem, Number(last, "hits"), Number(" " + last, "freed"), Number(last, "repeats"), Number(last, "changed"), Number(last, "refused"), last.Contains(" disarmed=1", StringComparison.Ordinal)) { Saves = Number(last, "saves") };
    }

    /// <summary>
    /// The crash guard's two counts on a log's first line, read as the guard reads them (native/loader/guard.c,
    /// rl_guard_feed; tests/contract/guard cases 41 to 45): the first line is everything before the first line feed,
    /// a carriage return and what follows it included; the count is the digit after the LAST "strikes=" that has one;
    /// "ui=off" counts wherever it stands. The loader writes each once, so only a made-up log differs (M6/TL-FIRSTLINE).
    /// </summary>
    internal static (int Strikes, bool InterfaceOff) FirstLine(string firstLine)
    {
        const string word = "strikes=";
        var strikes = 0;
        for (var at = firstLine.IndexOf(word, StringComparison.Ordinal); at >= 0; at = firstLine.IndexOf(word, at + 1, StringComparison.Ordinal))
        {
            if (at + word.Length < firstLine.Length && char.IsAsciiDigit(firstLine[at + word.Length]))
            {
                strikes = firstLine[at + word.Length] - '0';
            }
        }

        return (strikes, firstLine.Contains("ui=off", StringComparison.Ordinal));
    }

    private static InterfaceRun? ReadInterface(bool switchedOff, List<string> lines)
    {
        const string applied = "ui applied s=";
        var went = lines.FirstOrDefault(l => l.StartsWith(applied, StringComparison.Ordinal));
        var problem = lines.FirstOrDefault(l => l.StartsWith("ui not applied", StringComparison.Ordinal) || l.StartsWith("ui skipped", StringComparison.Ordinal));
        var observing = lines.Contains("ui observing");
        const string stoppedWord = "ui stopped: ";
        var stopped = lines.FirstOrDefault(l => l.StartsWith(stoppedWord, StringComparison.Ordinal))?[stoppedWord.Length..];
        if (went is null && problem is null && !switchedOff && !observing)
        {
            return null;
        }

        const string left = " left: ";
        var reasons = lines.Where(l => l.StartsWith("panel ", StringComparison.Ordinal) && l.Contains(left, StringComparison.Ordinal))
            .GroupBy(l => l[(l.IndexOf(left, StringComparison.Ordinal) + left.Length)..])
            .ToDictionary(g => g.Key, g => g.Count());
        return new InterfaceRun(
            went is not null && int.TryParse(went.AsSpan(applied.Length), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var s) && s is 2 or 3 or 4 ? s : 0,
            lines.Contains("uifonts applied"),
            lines.Any(l => l.StartsWith("uirows applied", StringComparison.Ordinal)),
            switchedOff,
            lines.Count(l => l.StartsWith("panel ", StringComparison.Ordinal) && l.EndsWith(" scaled", StringComparison.Ordinal)),
            reasons,
            problem)
        {
            Observing = observing,
            PanelsSeen = lines.Count(l => l.StartsWith("ui seen ", StringComparison.Ordinal) && !l.StartsWith("ui seen control ", StringComparison.Ordinal)),
            Stopped = stopped,
        };
    }

    /// <summary>
    /// The lines of a log. The loader's own log is read line by line as the loader's crash guard reads it
    /// (<paramref name="asTheGuard"/>, see <see cref="Lines"/>); the graphics fix's log is another program's, and its
    /// lines are trimmed as before. <paramref name="first"/> is the first line raw: everything before the first line feed.
    /// </summary>
    private List<string> ReadLines(string path, bool asTheGuard, out string first)
    {
        first = string.Empty;
        if (!files.File.Exists(path))
        {
            return [];
        }

        // The game may still have the file open for writing, so share it, and treat "cannot read now"
        // as "no log". A long log is read as its head and its tail (design review 1, H-C11): the
        // first line holds the guard's count, the end holds "exit" and the newest save-fix counts.
        try
        {
            using var stream = files.FileStream.New(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            static string FirstOf(string text) => text.IndexOf('\n', StringComparison.Ordinal) is >= 0 and var end ? text[..end] : text;
            if (stream.Length <= 2 * LogPart)
            {
                var whole = Read(stream, (int)stream.Length);
                first = FirstOf(whole);
                return Lines(whole, cutStart: false, cutEnd: false, asTheGuard);
            }

            var head = Read(stream, LogPart);
            first = FirstOf(head);
            stream.Seek(-LogPart, SeekOrigin.End);
            var tail = Read(stream, LogPart);
            return [.. Lines(head, cutStart: false, cutEnd: true, asTheGuard), .. Lines(tail, cutStart: true, cutEnd: false, asTheGuard)];
        }
        catch (IOException)
        {
            first = string.Empty;
            return [];
        }
    }

    /// <summary>How much of each end of a long log is read: the loader's own budget is 512 KB (log.c).</summary>
    private const int LogPart = 1024 * 1024;

    private static string Read(Stream stream, int count)
    {
        var buffer = new byte[count];
        var read = stream.ReadAtLeast(buffer, count, throwOnEndOfStream: false);
        return System.Text.Encoding.Latin1.GetString(buffer, 0, read);
    }

    /// <summary>
    /// The lines of a piece of log; a line cut in two where the piece begins or ends is left out. With
    /// <paramref name="asTheGuard"/> a line is read as the loader's crash guard reads it (native/loader/guard.c,
    /// rl_guard_feed; tests/contract/guard cases 30 to 33):
    /// it ends at a line feed, and what follows a carriage return in it does not count. Nothing is trimmed: the guard
    /// matches its words ("applying", "healthy", "exit", "gate reached", "applying hud", "applying ui") from the very
    /// start of a line to its end, so " healthy" and "healthy " are not "healthy" here either. An empty line, and one
    /// with anything but printable ASCII before its carriage return, is left out: it can match no word, and is not
    /// shown to anyone. Without it (another program's log) a line is trimmed of spaces at both ends.
    /// </summary>
    private static List<string> Lines(string text, bool cutStart, bool cutEnd, bool asTheGuard)
    {
        var lines = text.Split('\n').ToList();
        if (cutStart && lines.Count > 0)
        {
            lines.RemoveAt(0);
        }

        if (cutEnd && lines.Count > 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        static string BeforeCarriageReturn(string line) => line.IndexOf('\r', StringComparison.Ordinal) is >= 0 and var at ? line[..at] : line;
        return [.. lines.Select(l => asTheGuard ? BeforeCarriageReturn(l) : l.Trim()).Where(l => l.Length > 0 && l.All(c => c is >= ' ' and <= '~'))];
    }
}
