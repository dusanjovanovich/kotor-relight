using System.IO.Abstractions;
using Relight.Core.Doctor;
using Relight.Core.Games;
using Relight.Core.Ports;

namespace Relight.Core.Changes;

/// <summary>
/// `relight verify`: compares an install with its journal, its backups and this tool's own
/// payload, and reads what the loader reported the last time the game started. It only reads.
/// </summary>
public sealed class Verifier(IFileSystem files, IPayloadStore payload, JournalStore journals, StateReader reader, IGameProfileProvider profiles, ICrashLog crashes, TimeProvider clock, IRegistryStore? registry = null)
{
    /// <summary>Runs every check. The report is healthy when none failed.</summary>
    public DoctorReport Verify(GameState state)
    {
        var game = state.Location.Path;
        Journal? journal = null;
        InvalidDataException? unusable = null;
        if (game is not null && state.Relight.Status is RelightStatus.Installed or RelightStatus.RevertedBySteam or RelightStatus.Damaged)
        {
            try
            {
                journal = journals.Read(game!);
            }
            catch (InvalidDataException e)
            {
                unusable = e; // reported by InstallState, with the way out for its kind
            }
        }

        var record = (unusable is not null && JournalStore.IsNewer(unusable)) || journal is { Schema: > Journal.CurrentSchema } ? Record.Newer
            : unusable is not null ? Record.Unreadable
            : Record.Usable;
        var checks = new List<CheckResult> { InstallState(state, record) };

        if (journal is null || journal.Schema > Journal.CurrentSchema)
        {
            return new DoctorReport(checks);
        }

        checks.Add(Files(journal));
        checks.Add(Payload(journal));
        checks.Add(Backups(journal));
        checks.Add(Exe(state, journal));
        checks.Add(Settings(state, journal));
        if (registry is not null && Doctor.GraphicsCardCheck.Check(registry, state) is { Status: Doctor.CheckStatus.Warn } card)
        {
            checks.Add(card); // only when the graphics fix is on where it crashes the game
        }

        checks.Add(LastRunWithWindowsRecord(state));
        checks.Add(WindowsRecord(state));
        return new DoctorReport(checks);
    }

    /// <summary>
    /// What the loader's log says about the last start, with Windows' crash record of that start put in front when
    /// there is one (<see cref="CrashedDespiteExit"/>). Added to, never replaced: the log's own worries (a refused
    /// graphics fix, widescreen not reported, the save fix's advice) stay (C# review 4).
    /// </summary>
    private CheckResult LastRunWithWindowsRecord(GameState state)
    {
        var check = AfterAStartThatDied(state, LastRun.Check(state));
        if (CrashedDespiteExit(state) is not { } crash)
        {
            return check;
        }

        return check with
        {
            Status = check.Status == CheckStatus.Fail ? CheckStatus.Fail : CheckStatus.Warn,
            Detail = crash.Detail + " The loader's log: " + check.Detail,
            Advice = string.IsNullOrEmpty(check.Advice) ? crash.Advice : crash.Advice + " " + check.Advice,
        };
    }

    /// <summary>What to do first after a hang, and the next time one comes: said wherever a hang is reported.</summary>
    public const string HangAdvice = "Run 'relight report' before you start the game again: a later start writes over the graphics fix's log of the start that froze, and after a hang past the first half minute the next start writes over Relight's log too. If it happens again, try Alt+Tab first, then Win+Ctrl+Shift+B (it restarts the graphics driver), before you close the game, and say in the report whether the picture came back.";

    /// <summary>
    /// After a start that died, or the start the crash guard skipped after one (2026-12-17: a black first start, then a
    /// skipped start, then verify): what else is known of that start, added to the log's own words (M13 design review,
    /// findings 5 and 7). Windows' record of the game not responding in that start, when one matches; and, after a
    /// skipped start, that the graphics fix's log in the game folder is still that of an earlier start (the skipped one
    /// does not load the fix), so 'relight report' should be run now. The log's own words stay.
    /// </summary>
    private CheckResult AfterAStartThatDied(GameState state, CheckResult check)
    {
        var run = state.Relight.LastRun;
        var game = state.Location.Path;
        var skipped = run.Stopped() is { } stopped && stopped.Contains("did not finish", StringComparison.Ordinal);
        if (game is null || state.GameRunning || !(skipped || run.DiedAfterApplying()))
        {
            return check;
        }

        var said = new List<string>();
        var hang = HangOfThatStart(state, skipped);
        if (hang is not null)
        {
            said.Add((skipped ? "In the start before it, " : string.Empty) + HangSentence(hang, withDate: false));
        }

        if (skipped && files.File.Exists(reader.InGame(game, GameFiles.FixLog)))
        {
            said.Add("The graphics fix's log in the game folder (logs\\K1DriverCompat.log) is still that of an earlier start, most likely the one that did not finish: the skipped start did not load the fix.");
        }

        if (said.Count == 0)
        {
            return check;
        }

        var first = hang is not null ? HangAdvice : "Run 'relight report' now, before the next start of the game: it keeps these logs, which the next start writes over.";
        return check with
        {
            Detail = check.Detail + " " + string.Join(" ", said),
            Advice = string.IsNullOrEmpty(check.Advice) ? first : first + " " + check.Advice,
        };
    }

    /// <summary>
    /// Windows' hang record of the start that died (M13 design review, finding 5). After a skipped start: the newest
    /// record of any kind newer than the install (a start that died resets nothing, and install resets the guard, so that
    /// start came after it) and not newer than the skipped start's beginning, when that newest record is a hang: an older
    /// hang with a crash after it is not the start before's (safety review of M13, finding 4). With the log of the start
    /// that died kept (relight.died.log, loader 13), the hang must also come after that log's last line, of a process
    /// that began before it. After a start that died, whose log this is: the same, against this log. Null when there is
    /// none, or no log to go by.
    /// </summary>
    private CrashRecord? HangOfThatStart(GameState state, bool skipped)
    {
        var game = state.Location.Path!;
        if (!crashes.Available || LastWrite(reader.InGame(game, GameFiles.LoaderLog)) is not { } logTime)
        {
            return null;
        }

        var slack = TimeSpan.FromSeconds(5);
        var installed = LastWrite(files.Path.Combine(journals.FolderFor(game), "journal.json"));
        bool AfterInstall(CrashRecord r) => installed is not { } at || (r.ProcessStarted ?? r.When) >= at - slack;
        var records = crashes.Recent(profiles.Profile.ExeName, GameFiles.Proxy, clock.GetUtcNow().AddDays(-7)).Where(AfterInstall);
        bool OfTheLog(CrashRecord r, DateTimeOffset written) => r.When >= written - slack && (r.ProcessStarted is not { } start || start <= written + slack);
        if (!skipped)
        {
            return records.FirstOrDefault(r => r.Hang && OfTheLog(r, logTime));
        }

        var began = LogStartAt(state.Relight.LastRun, logTime) ?? logTime;
        var newest = records.FirstOrDefault(r => r.When <= began + slack);
        if (newest is not { Hang: true })
        {
            return null;
        }

        return LastWrite(reader.InGame(game, GameFiles.DiedLog)) is not { } died || OfTheLog(newest, died) ? newest : null;
    }

    /// <summary>
    /// A hang in words: "Windows recorded the game as not responding at 15:25 and it was closed, 24 s after its start (a
    /// hang, not a crash)." The time is the PC's, as Event Viewer shows it; with the date for the Windows record's row.
    /// </summary>
    private string HangSentence(CrashRecord hang, bool withDate)
    {
        var local = TimeZoneInfo.ConvertTime(hang.When, clock.LocalTimeZone);
        var at = local.ToString(withDate ? "'on 'yyyy-MM-dd' at 'HH:mm" : "'at 'HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        var after = hang.ProcessStarted is { } began && hang.When >= began
            ? ", " + ((int)(hang.When - began).TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture) + " s after its start"
            : string.Empty;
        return $"Windows recorded the game as not responding {at} and it was closed{after} (a hang, not a crash: the game's window stopped answering).";
    }

    /// <summary>
    /// The last start, when its log ends in an ordinary close but Windows recorded a crash of the game between the
    /// log's start and that close: the game's 2004 C runtime closes the game in an orderly way after a crash, so the
    /// loader writes "exit" (M5f). The log's start is its last write (the "exit" line) minus the time on that line,
    /// which loader 6 writes; an older log has no time, and is left to <see cref="LastRun"/>. Null: nothing to add.
    /// </summary>
    private CheckResult? CrashedDespiteExit(GameState state)
    {
        var run = state.Relight.LastRun;
        var game = state.Location.Path;
        if (!crashes.Available || state.GameRunning || game is null || !run.Has("applying") || run.DiedAfterApplying() || run.ExitTime() is not { } lived
            || LastWrite(reader.InGame(game, GameFiles.LoaderLog)) is not { } closed)
        {
            return null;
        }

        var started = closed - TimeSpan.FromMilliseconds(lived);
        var exe = profiles.Profile.ExeName;
        var crash = crashes.Recent(exe, GameFiles.Proxy, started.AddMinutes(-1)).FirstOrDefault(r => r.IsOf(null, started, closed));
        if (crash is null)
        {
            return null;
        }

        var after = Math.Max(0, (crash.When - started).TotalSeconds);
        return new CheckResult("last-run", "Last game start", CheckStatus.Warn,
            $"The last start crashed: Windows recorded a crash of the game {after.ToString("0", System.Globalization.CultureInfo.InvariantCulture)} s after it started, in {GameLifetime.Describe(crash, exe)}. The loader's log ends in an ordinary close: the game's own runtime closes it that way after a crash, so Relight's crash guard did not count it.",
            "Run 'relight report' and send the zip. " + (HudToTryFirst(state)
                ? "The HUD was pinned in that start: if it happens again at the same place, try 'relight install --hud original' first (the game's own HUD layout), then 'relight install --graphics-fix off' to try without the graphics fix, or 'relight uninstall' to compare without Relight."
                : "If it happens again at the same place: 'relight install --graphics-fix off' to try without the graphics fix, or 'relight uninstall' to compare without Relight."));
    }

    /// <summary>
    /// True when the HUD pinning is the first thing to try without after a crash of the last start: the loader changed
    /// the game's HUD in that start (<see cref="LoaderRun.HudChanged"/>) and relight.cfg still asks for it. The HUD
    /// pinning is the newest part and the only one that changes what the game draws in play.
    /// </summary>
    private static bool HudToTryFirst(GameState state) => state.Relight.Hud && state.Relight.LastRun.HudChanged();

    /// <summary>
    /// When the start the log describes began: the log's last write minus the time on its "exit" line (loader 6 and
    /// later). Without an "exit" the start is not known, only that it was before the log's last write: that write is
    /// returned, and a crash of that start is never older than it (a dead game writes no more). Null for an "exit"
    /// without its time (an older loader), or without a log.
    /// </summary>
    private static DateTimeOffset? LogStartAt(LoaderRun run, DateTimeOffset? logTime) =>
        logTime is not { } written ? null
        : run.ExitTime() is { } lived ? written - TimeSpan.FromMilliseconds(lived)
        : run.Has("exit") ? null
        : written;

    /// <summary>The newest thing Windows itself recorded about the game crashing, or about refusing Relight's loader.</summary>
    public CheckResult WindowsRecord(GameState state)
    {
        const string id = "windows-record";
        const string title = "Windows crash record";
        if (!crashes.Available)
        {
            return new CheckResult(id, title, CheckStatus.Skip, "Not on Windows.");
        }

        var exe = profiles.Profile.ExeName;
        var all = crashes.Recent(exe, GameFiles.Proxy, clock.GetUtcNow().AddDays(-7));

        // A refusal of the loader is over once the loader has run after it: a refused start writes no log (H-C26).
        // The graphics fix is loaded by the running loader, which writes its log on that very start, so a refusal
        // of the fix is over only when a log newer than it says "k1dc loaded" (final safety review #2).
        var game = state.Location.Path;
        var logTime = game is null ? null : LastWrite(reader.InGame(game, GameFiles.LoaderLog));
        var installed = game is null ? null : LastWrite(files.Path.Combine(journals.FolderFor(game), "journal.json"));
        bool Loader(CrashRecord r) => string.Equals(r.Module, GameFiles.Proxy, StringComparison.OrdinalIgnoreCase);
        var over = all.Where(r => r.Blocked && logTime > r.When && (Loader(r) || state.Relight.LastRun.Lines.Contains("k1dc loaded"))).ToList();
        // A crash from before the last start that ended well is past (M5h): that start ran past half a minute
        // ("healthy"), or closed in an orderly way after the first ten seconds, and did not die, so an older record
        // says nothing about the install as it is now (the owner's PC check of 1.2.0-rc.1: a start closed at the
        // main menu after 23 s kept a hang of the day before a warning).
        var goodStart = GoodStartAt(state, logTime);
        // Heap damage with the save fix on since the install is never past (rule 8b): a later start may not have saved,
        // and the save fix acts only while a save is written (safety review of M13, release pass).
        bool HeapWithSaveFix(CrashRecord r) => r is { Kind: CrashKind.Crash, Code: "c0000374" } && state.Relight.SaveFix == 1 && !(installed is { } t && r.When < t);
        var past = all.Except(over).Where(r => !r.Blocked && !HeapWithSaveFix(r) && goodStart is { } at && r.When < at).ToList();
        var recent = all.Except(over).Except(past).ToList();
        // In the time of the PC's clock, as Event Viewer shows it (the injected clock's zone, so a test can say which).
        string When(CrashRecord record) => TimeZoneInfo.ConvertTime(record.When, clock.LocalTimeZone).ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        var earlier = past.Count == 0 ? string.Empty
            : past.Any(r => r.Hang) ? $" {past.Count} older record(s) of crashes or hangs from before the last good start (the newest on {When(past[0])}, {(past[0].Hang ? "the game not responding" : "in " + Place(past[0], exe))})."
            : $" {past.Count} older crash record(s) from before the last good start (the newest on {When(past[0])}, in {Place(past[0], exe)}).";
        if (recent.Count == 0)
        {
            return new CheckResult(id, title, CheckStatus.Pass, (past.Count > 0
                ? "Windows has recorded no crash of the game since the last good start." + earlier
                : over.Count == 0
                ? "Windows has recorded no crash of the game in the last seven days (as far as its log can be read)."
                : "Windows has recorded no crash of the game in the last seven days.")
                + (over.Count == 0 ? string.Empty : $" On {When(over[0])} it refused to load {over[0].Module}, but {(Loader(over[0]) ? "the loader has started" : "the graphics fix has loaded")} since then, so that is over."));
        }

        var last = recent[0];
        var when = When(last);
        var more = recent.Count > 1 ? $" ({recent.Count} records in seven days.)" : string.Empty;

        // A refusal not yet over comes first, also when a hang or a crash came after it: the game ran without the file
        // Windows refused (a hang is the likely result of a refused graphics fix), and the rule stays on (safety review
        // of M13, finding 1).
        if (recent.FirstOrDefault(r => r.Blocked) is { } refused)
        {
            var since = ReferenceEquals(refused, last) ? string.Empty
                : last.Hang ? " After it, " + HangSentence(last, withDate: true)
                : $" After it, on {when}, the game crashed in {Place(last, exe)}, code {last.Code}.";
            // Heap damage after the install with the save fix on keeps its own advice first (rule 8b): with the graphics
            // fix refused the loader still ran, and so did the save fix (safety review of M13, second pass).
            var saveFixFirst = last is { Kind: CrashKind.Crash, Code: "c0000374" } && state.Relight.SaveFix == 1 && !(installed is { } then && last.When < then)
                ? "The save fix is ON and the crash after it is the kind of damage a wrong save fix would do. Switch it off now ('relight install --save-fix off'), check your newest saves, and send 'relight report'. "
                : string.Empty;
            return new CheckResult(id, title, CheckStatus.Fail, $"On {When(refused)} Windows refused to load {refused.Module} into the game: it is not signed and Windows does not know it yet (Smart App Control or a similar rule).{since}{more}",
                saveFixFirst + "Relight cannot work on this PC while that rule is on. 'relight uninstall' puts the game back as it was. See the user guide, \"Windows blocks the loader\".");
        }

        if (last.Hang)
        {
            return new CheckResult(id, title, CheckStatus.Warn, HangSentence(last, withDate: true) + more, HangAdvice);
        }

        var module = last.Module.ToLowerInvariant();
        var heap = last.Code == "c0000374";
        // The save fix as it was then: an install since the crash may have switched it (H-C26).
        var before = installed is { } at && last.When < at;
        var detail = $"On {when} the game crashed in {Place(last, exe)}, code {last.Code}{(heap ? ": Windows found its memory bookkeeping damaged" : string.Empty)}{(before ? ", before the current install" : string.Empty)}.{more}";
        var advice = heap && state.Relight.SaveFix == 1 && !before
            ? "The save fix is ON and this is the kind of damage a wrong save fix would do. Switch it off now ('relight install --save-fix off'), check your newest saves, and send 'relight report'."
            : "Run 'relight report' and send the zip. "
                + (HudToTryFirst(state) && LogStartAt(state.Relight.LastRun, logTime) is { } began && last.When >= began - TimeSpan.FromSeconds(5)
                    ? $"This crash came after the last start began, and the HUD was pinned in that start: if it happens again at the same place, try 'relight install --hud original' first (the game's own HUD layout){(state.Relight.GraphicsFix ? ", then 'relight install --graphics-fix off'" : string.Empty)}. "
                    : string.Empty)
                + "A crash in the game's own code or the graphics driver can also happen without Relight; " + (module == GameFiles.Proxy ? "this one is in Relight's loader." : "to compare, 'relight uninstall' and try the same place again.");
        return new CheckResult(id, title, CheckStatus.Warn, detail, advice);
    }

    /// <summary>
    /// When the last start that ended well began (<see cref="LoaderRun.EndedWell"/>: "healthy", or an orderly close at
    /// least ten seconds after "applying" with the game's code reached). The start is the log's last write minus the time on its "exit" line (loader 6 and later), or the log's
    /// last write when it has no exit yet: a crash during that very start is then never taken for an older one. Null
    /// when the last start did not end well, or there is no log.
    /// </summary>
    private static DateTimeOffset? GoodStartAt(GameState state, DateTimeOffset? logTime)
    {
        var run = state.Relight.LastRun;
        if (logTime is not { } written || !run.EndedWell())
        {
            return null;
        }

        return LogStartAt(run, written); // null for an older loader's exit without its time: when that start began is not known
    }

    /// <summary>
    /// Where a crash happened, in words: the module and whose it is, and where in it when Windows says. Event 1000
    /// names the module "unknown" when the address was in none it could name: code made at run time, or a module
    /// already unloaded (M5f).
    /// </summary>
    public static string Place(CrashRecord record, string exe)
    {
        ArgumentNullException.ThrowIfNull(record);
        var at = record.Offset.Length > 0 ? " at " + record.Offset : string.Empty;
        var module = record.Module.ToLowerInvariant();
        if (module == CrashRecord.UnknownModule)
        {
            return "a module Windows could not name (often code loaded or made at run time)" + at;
        }

        var whose = module == GameFiles.Proxy ? "Relight's loader"
            : module == GameFiles.Original ? "the game's own video library"
            : module.EndsWith(".asi", StringComparison.Ordinal) ? "the graphics fix (Synchro's file)"
            : string.Equals(module, exe, StringComparison.OrdinalIgnoreCase) ? "the game's own code"
            : module.StartsWith("ig", StringComparison.Ordinal) || module.StartsWith("nvogl", StringComparison.Ordinal) || module.StartsWith("atio", StringComparison.Ordinal) || module.StartsWith("atig", StringComparison.Ordinal) ? "the graphics driver"
            : module is "ntdll.dll" or "kernelbase.dll" or "kernel32.dll" ? "Windows itself (the fault only surfaced there)"
            : "a file that is neither Relight's nor the game's";
        return $"{record.Module} ({whose}){at}";
    }

    private DateTimeOffset? LastWrite(string path) =>
        files.File.Exists(path) ? new DateTimeOffset(DateTime.SpecifyKind(files.File.GetLastWriteTimeUtc(path), DateTimeKind.Utc)) : null;

    /// <summary>Whether Relight's record of the install could be used, and if not, why: the way out differs.</summary>
    private enum Record
    {
        Usable,
        Newer,
        Unreadable,
    }

    private static CheckResult InstallState(GameState state, Record record)
    {
        const string id = "install";
        const string title = "Relight";
        var info = state.Relight;
        var detail = info.Problems.Count > 0 ? info.Summary + " " + string.Join(" ", info.Problems) : info.Summary;
        return info.Status switch
        {
            RelightStatus.Installed => new CheckResult(id, title, CheckStatus.Pass, detail),
            RelightStatus.NotInstalled when !state.Location.Found => new CheckResult(id, title, CheckStatus.Fail, state.Location.Detail, "Install the game from Steam, or point at it with --game-dir."),
            RelightStatus.NotInstalled => new CheckResult(id, title, CheckStatus.Fail, detail, "Run 'relight install'."),
            RelightStatus.RevertedBySteam => new CheckResult(id, title, CheckStatus.Fail, detail, "Run 'relight install' to put the loader back, or 'relight uninstall' to remove the rest."),
            RelightStatus.Interrupted => new CheckResult(id, title, CheckStatus.Fail, detail, "Run 'relight install' to finish it, or 'relight uninstall' to undo it."),
            RelightStatus.Orphaned => new CheckResult(id, title, CheckStatus.Fail, detail, "Run 'relight uninstall' to remove the files, then install again."),
            _ when record == Record.Newer => new CheckResult(id, title, CheckStatus.Fail, detail, StateReader.RecordByNewerAdvice),
            _ when record == Record.Unreadable => new CheckResult(id, title, CheckStatus.Fail, detail, StateReader.RecordUnreadableAdvice),
            _ => new CheckResult(id, title, CheckStatus.Fail, detail, "Run 'relight install' to repair it, or 'relight restore' to put the game back as it was."),
        };
    }

    private CheckResult Files(Journal journal)
    {
        var ops = journal.Ops.Where(o => o.Kind == OpKind.File).ToList();
        var config = reader.ReadConfig(journal.GamePath);
        var edited = false;
        var wrong = new List<string>();
        foreach (var op in ops.Where(o => reader.StateOf(journal, o) != OpState.After))
        {
            // The settings file is meant to be edited (user guide, section 8): judged as StateReader.Read judges it.
            if (op.Target == GameFiles.Config && config is { Sound: true })
            {
                edited = true;
                continue;
            }

            wrong.Add(op.Target);
        }

        if (wrong.Count > 0)
        {
            return new CheckResult("files", "Installed files", CheckStatus.Fail, "Not as installed: " + string.Join(", ", wrong) + ".", "Run 'relight install' to repair.");
        }

        return new CheckResult("files", "Installed files", CheckStatus.Pass, edited
            ? $"All {ops.Count} files are as installed; {GameFiles.Config.Replace('/', '\\')} was edited by hand, which is allowed."
            : $"All {ops.Count} files have the fingerprints recorded at install.");
    }

    private CheckResult Payload(Journal journal)
    {
        var stale = new List<string>();
        foreach (var (id, target) in new[] { ("loader", GameFiles.Proxy), ("k1dc", GameFiles.Fix) })
        {
            var item = payload.Items.FirstOrDefault(i => i.Id == id);
            var recorded = journal.Ops.FirstOrDefault(o => o.Kind == OpKind.File && o.Target == target)?.After;
            if (item is not null && recorded != item.Sha256)
            {
                stale.Add(target);
            }
        }

        return stale.Count == 0
            ? new CheckResult("payload", "Version", CheckStatus.Pass, "The installed files are the ones this Relight carries.")
            : new CheckResult("payload", "Version", CheckStatus.Warn, "Installed by a different Relight version: " + string.Join(", ", stale) + ".", "Run 'relight install' to update them.");
    }

    private CheckResult Backups(Journal journal)
    {
        var bink = reader.Fingerprint(journals.BackupPath(journal.GamePath, GameFiles.Proxy)) == journal.OriginalBinkSha256;
        var kept = reader.Fingerprint(reader.InGame(journal.GamePath, GameFiles.Original)) == journal.OriginalBinkSha256;
        var saves = journal.SavesBackup is null || files.Directory.Exists(journal.SavesBackup);
        return bink && saves
            ? new CheckResult("backups", "Backups", CheckStatus.Pass, $"The game's own {GameFiles.Proxy} is backed up{(journal.SavesBackup is null ? string.Empty : ", and so are the saves from before install")}.")
            : kept
                ? new CheckResult("backups", "Backups", CheckStatus.Warn, "A backup in Relight's data folder is missing; the copy kept in the game folder is intact.", "Uninstall still works. Steam's \"Verify integrity of game files\" is the fallback.")
                : new CheckResult("backups", "Backups", CheckStatus.Fail, $"No intact copy of the game's own {GameFiles.Proxy} was found.", "Steam's \"Verify integrity of game files\" restores it.");
    }

    private static CheckResult Exe(GameState state, Journal journal) => state.Exe.Sha256 == journal.ExeSha256
        ? new CheckResult("exe", "Game exe", CheckStatus.Pass, "Unchanged since install.")
        : new CheckResult("exe", "Game exe", CheckStatus.Warn, "The exe is not the one that was there at install (a game update?).", "Run 'relight doctor'.");

    private CheckResult Settings(GameState state, Journal journal)
    {
        // Each change is judged by the value it names, as uninstall judges it: a compatibility-flags change by the exe's
        // name in the record (H-C36: not the exe's current path).
        var states = journal.Ops.Where(o => o.Kind != OpKind.File).Select(o => (Op: o, State: reader.StateOf(journal, o))).ToList();
        var otherKind = states.Where(s => s.Op.Kind is OpKind.RegistryToken or OpKind.RegistryTokenRemoved && s.State == OpState.Other).Select(s => s.Op.Target).ToList();
        var changed = states.Where(s => s.State != OpState.After && !(s.Op.Kind is OpKind.RegistryToken or OpKind.RegistryTokenRemoved && s.State == OpState.Other)).Select(s => s.Op.Key!).ToList();
        var changedText = "Changed since install: " + string.Join(", ", changed) + ".";
        if (otherKind.Count > 0)
        {
            // Rule 1: neither "as set" nor "changed by you": a value Relight cannot read, which it leaves alone. Settings
            // changed by hand are still reported beside it.
            return new CheckResult(
                "settings",
                "Settings",
                CheckStatus.Warn,
                GameFiles.FlagsOfOtherKind(profiles.Profile.ExeName) + " Relight leaves them alone; uninstall does not change them." + (changed.Count == 0 ? string.Empty : " " + changedText),
                GameFiles.FlagsOfOtherKindAdvice(profiles.Profile.ExeName) + GameFiles.FlagsNamedElsewhere(otherKind, reader.InGame(journal.GamePath, profiles.Profile.ExeName)) + (changed.Count == 0 ? string.Empty : " A setting changed since install is allowed: uninstall leaves your values alone."));
        }

        var skipped = journal.Ops.All(o => o.Kind != OpKind.IniKey) ? $" {profiles.Profile.IniName} was not changed at install." : string.Empty;
        return changed.Count == 0
            ? new CheckResult("settings", "Settings", CheckStatus.Pass, "As Relight set them." + skipped)
            : new CheckResult("settings", "Settings", CheckStatus.Warn, changedText, "That is allowed. Uninstall will leave your values alone.");
    }
}

/// <summary>Reads what the loader said the last time the game started.</summary>
public static partial class LastRun
{
    /// <summary>
    /// After loader 11's crash guard took the interface step out (its scaler or observe was in): what puts it right.
    /// Interface scaling is removed since loader 12, so nothing brings it back (design review M11, finding 7).
    /// </summary>
    private static string ScalerRemoved => "Interface scaling, an experiment of 1.1.0-rc.1, is removed from Relight: 'relight install' takes its settings out of relight\\relight.cfg, puts in this version's loader and puts the HUD pinning back if it is set up.";

    /// <summary>
    /// After a session of loader 11 with its scaler in that the guard did not judge: what puts the folder right. Nothing
    /// brings the scaler back, and the HUD pinning was not taken out.
    /// </summary>
    private static string ScaledSession => "Interface scaling, an experiment of 1.1.0-rc.1, is removed from Relight: 'relight install' takes its settings out of relight\\relight.cfg and puts in this version's loader.";

    /// <summary>One check result for the last start of the game.</summary>
    public static CheckResult Check(GameState state)
    {
        const string id = "last-run";
        const string title = "Last game start";
        var run = state.Relight.LastRun;
        if (state.Relight.Status is RelightStatus.NotInstalled or RelightStatus.Orphaned)
        {
            return new CheckResult(id, title, CheckStatus.Skip, "Relight is not installed.");
        }

        if (!run.Found)
        {
            return new CheckResult(id, title, CheckStatus.Skip, "The game has not been started since install.");
        }

        var stopped = run.Stopped();
        const string unreadable = "stopped: relight\\relight.cfg cannot be read (error ";
        if (stopped is not null && stopped.StartsWith(unreadable, StringComparison.Ordinal))
        {
            // Loader 5 opens the file sharing it for writing too; what is left is a program holding it shut, or no access.
            var error = stopped[unreadable.Length..].TrimEnd(')');
            var why = error switch
            {
                "32" or "33" => "another program has it open",
                "5" => "Windows refused access to it",
                _ => "Windows gave that error when the loader opened it",
            };
            return new CheckResult(id, title, CheckStatus.Warn, "The loader " + stopped + ": " + why + ". Nothing was applied on that start.",
                "Close any editor, backup or antivirus program that may hold relight\\relight.cfg, then start the game again. If it keeps happening, 'relight install' writes the file again.");
        }

        if (stopped is not null)
        {
            return stopped.Contains("did not finish", StringComparison.Ordinal)
                ? new CheckResult(id, title, run.Strikes >= 2 ? CheckStatus.Fail : CheckStatus.Warn, "The loader " + stopped + ".", run.Strikes >= 2
                    ? "The game died early twice in a row with Relight's changes in, so they are off. Run 'relight install' to try again, or 'relight install --resolution off' / 'relight uninstall' if it keeps happening."
                    : "The game ended abnormally right after its previous start, so that one start ran without Relight's changes. The next start tries again. If the game was simply closed from Task Manager, this is harmless.")
                : new CheckResult(id, title, CheckStatus.Warn, "The loader " + stopped, "Nothing was applied on that start. See relight\\relight.log in the game folder.");
        }

        // The start that this very log describes began changing the game and never reported a good
        // end. (A game still running is not judged: it may simply be younger than half a minute.)
        var began = run.Has("applying");
        if (run.Version >= 11 && run.InterfaceSessionUnended() && !run.DiedAfterApplying() && !state.GameRunning)
        {
            // Loader 11: the scaler or observe runs for the whole session; one that ended without "exit" keeps the
            // interface step off at the next start, "healthy" or not (guard.c: ui_session).
            return new CheckResult(id, title, CheckStatus.Warn,
                "In the last session the game did not close normally (a crash, or it was ended from outside) while the interface was changed. Relight's crash guard switches the interface scaling or observing, and the HUD pinning, off at the next start; everything else stays on.",
                ScalerRemoved + " 'relight report' collects the log of that session first, if you would like to send it.");
        }

        if (state.Relight.Hud && run.HudEndedEarly() && !run.DiedAfterApplying() && !state.GameRunning)
        {
            // Loader 9's second HUD rule: the game ended within five seconds of the HUD's first change, after a good
            // start ("healthy") or with an orderly "exit". The next start leaves the HUD pinning off.
            return new CheckResult(id, title, CheckStatus.Warn,
                "In the last session the game ended within five seconds of its HUD first being pinned. Relight's crash guard switches the HUD pinning off at the next start; everything else stays on.",
                "If the game closed by itself at that moment, the HUD pinning is the likely cause: it stays off until you run 'relight install', which tries it again; 'relight install --hud original' keeps the game's own HUD layout. If you closed the game yourself right after loading, run 'relight install' to switch the pinning back on. 'relight report' collects the log.");
        }

        if (run.DiedAfterApplying() && !state.GameRunning)
        {
            // The loader judges its interface step on its own (guard.c, rl_guard_decide): a start that died after
            // "applying hud" (loader 8) or "applying ui" (the scaler: loader 7 and older, and loader 11) switches only that step
            // off and is not counted against the rest.
            if (run.Lines.Contains("applying ui") && run.Version >= 11)
            {
                return new CheckResult(id, title, CheckStatus.Warn,
                    "The last start did not finish after the interface was changed. Relight's crash guard has switched the interface scaling or observing, and the HUD pinning, off; everything else stays on.",
                    ScalerRemoved + " 'relight report' collects the log of that start first, if you would like to send it.");
            }

            if (run.AppliedHud())
            {
                return new CheckResult(id, title, CheckStatus.Warn,
                    "The last start did not finish after the HUD was pinned. Relight's crash guard has switched the HUD pinning off; everything else stays on.",
                    "It stays off until you run 'relight install', which tries it again. To keep the game's own HUD layout: 'relight install --hud original'. 'relight report' collects the log.");
            }

            if (run.Lines.Contains("applying ui"))
            {
                return new CheckResult(id, title, CheckStatus.Warn,
                    "The last start did not finish after the interface scaler went in. Relight's crash guard has switched the interface scaler off; everything else stays on.",
                    "That scaler is from a release before 1.0: 'relight install' removes its settings from relight\\relight.cfg. 'relight report' collects the log.");
            }

            var next = run.NextStart().Strikes;
            var how = run.QuickExit() is { } quick
                ? $"The last start did not finish: the game closed {Math.Min(quick.TotalSeconds, 9.94).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} s after Relight began changing it, too soon for anyone to have quit it. The game's own runtime closes it that way after a crash, so the crash guard counts it as a crash."
                : "The last start did not finish: the game ended within half a minute of starting, without a normal exit.";
            return new CheckResult(id, title, next >= 2 ? CheckStatus.Fail : CheckStatus.Warn,
                how,
                next >= 2
                    ? "That is the second time in a row. On the next start Relight's crash guard keeps every change out until you run 'relight install'. Before that, run 'relight report' so the log of what happened is kept. If it keeps happening: 'relight install --resolution off', or 'relight uninstall'."
                    : "If you closed the game from Task Manager or Steam's Stop button, this is harmless. Either way the next start runs once without Relight's changes, and the one after tries again. 'relight report' collects the log.");
        }

        if (run.Strikes >= 2 && !began)
        {
            return new CheckResult(id, title, CheckStatus.Fail, "Relight is switched off by its crash guard: two starts in a row did not finish.", "Run 'relight report' (it keeps the logs), then 'relight install' to switch Relight back on. If it keeps happening: 'relight install --resolution off', or 'relight uninstall'.");
        }

        var parts = new List<string>();
        var worries = new List<string>();
        Note(run.Lines, "k1dc", run.FixLoaded, "graphics fix loaded", parts, worries);
        if (run.FixLoaded && run.Version >= 7)
        {
            NulGuard(run.NulGuard, parts, worries);
        }

        Note(run.Lines, "memfix", run.GuardsApplied, "crash guards applied", parts, worries);
        if (run.Wide is not null)
        {
            parts.Add($"widescreen {run.Wide} in place");
        }
        else if (run.Lines.FirstOrDefault(l => l.StartsWith("wide not applied", StringComparison.Ordinal)) is { } late)
        {
            worries.Add(late.TrimEnd(':'));
        }
        else if (state.Relight.Wide is not null && run.Lines.Contains("wide off"))
        {
            // The log is the last start's, relight.cfg is as it is now: "wide off" says widescreen was off at that
            // start, so it was set up since ('relight install --resolution ...' and no start yet). No trouble (IMP-01).
            parts.Add($"widescreen {state.Relight.Wide} was set up after that start: it goes in at the next start");
        }
        else if (state.Relight.Wide is not null && run.Version >= 2)
        {
            worries.Add($"widescreen {state.Relight.Wide} was set up but the loader did not report it");
        }

        Hud(state, parts, worries);
        LeftWritable(run, worries);

        // The interface scaler of an older loader, removed since loader 12: the guard's mark and the words of loaders 7
        // and older (loader 11's own are said with the HUD and widescreen); and a session it was on in.
        // An unreadable first line (version 0) is not taken for one: loader 11's own "ui skipped" names the removed option.
        if (run.Interface is { } ui && run.Version is >= 1 and < 8)
        {
            if (ui.SwitchedOff)
            {
                // Loader 8 switches its HUD pinning off with the same mark ("hud skipped", read with the HUD).
                worries.Add("the interface scaler was switched off by the crash guard because the game did not survive a start with it; interface scaling is retired in 1.0, and 'relight install' removes its settings and resets the guard");
            }
            else if (ui.Problem is not null)
            {
                worries.Add(ui.Problem);
            }
        }

        // Loader 11's scaler changed numbers in the game's code that it could not put back while the game ran (clicks
        // beside the buttons on the real PC, 2026-12-16): a session it was in is a worry, however it ended, while its
        // loader or settings are still in the folder. Once install took them out, that log stays until the next start
        // (a session that ended with "exit" leaves the guard alone): said, not held against the folder (safety review
        // M11). Only loader 11 wrote "ui stopped:", so it marks loader 11 even when the first line cannot be read.
        // Observing changed nothing, and the scaler of loaders 7 and older is said as before.
        string? advice = null;
        var scalerStopped = run.Lines.Any(l => l.StartsWith("ui stopped:", StringComparison.Ordinal));
        if ((run.Version == 11 || (run.Version == 0 && scalerStopped)) && (scalerStopped || run.Lines.Any(l => l.StartsWith("ui applied s=", StringComparison.Ordinal))))
        {
            var said = "the interface scaling of 1.1.0-rc.1 was on in that session" + (scalerStopped ? ", and stopped itself" : string.Empty);
            if (state.Relight.EarlierInterfaceLeft)
            {
                worries.Add(said + ": on the one real PC it was tried on, clicks then landed beside the buttons");
                var scaled = ScaledSession + " See relight\\relight.log and logs\\K1DriverCompat.log in the game folder.";
                advice = state.GameRunning ? "Close the game, then: " + char.ToLowerInvariant(scaled[0]) + scaled[1..] : scaled;
            }
            else
            {
                parts.Add(said + ", before this version was installed: the loader in place has none and relight\\relight.cfg no settings for it (the next start's log replaces that one)");
            }
        }
        else if (run.Lines.Any(l => l.StartsWith("ui applied s=", StringComparison.Ordinal)) || run.Lines.Contains("ui observing"))
        {
            parts.Add("the interface scaling or observing of an earlier version was on (this version of Relight has none; 'relight install' takes its settings out of relight\\relight.cfg)");
        }

        var saveFixAsked = state.Relight.SaveFix;
        if (run.SaveFix is { } save)
        {
            // Past the log's size limit the loader writes the counts only once more, at exit.
            var stale = save.Mode is not null && !state.GameRunning && run.SaveFixCountsStale();
            if (stale)
            {
                worries.Add("the log reached its size limit and the game did not exit normally, so the save fix's newest counts are missing: judge nothing from this session");
            }

            if (save.Mode is null)
            {
                worries.Add(save.Problem ?? "the save fix did not go in");
            }
            else if (save.Mode == "observe")
            {
                // Only pointers that were really looked at count; and a buffer the game keeps until
                // a save is over only shows itself at the next save. So: two saves, something seen.
                var examined = save.Hits - save.Refused;
                if (save.Hits == 0)
                {
                    parts.Add("save fix observing: the game has not saved in that session yet");
                }
                else if (save.Repeats != 0 || save.Changed != 0)
                {
                    parts.Add($"save fix observing: {examined} save buffer(s) looked at, {save.Repeats} handed out again and {save.Changed} changed");
                    worries.Add("the game seems to free that buffer itself: do NOT switch the save fix on; send the report");
                }
                else if (examined == 0)
                {
                    worries.Add($"save fix observing: the game came by {save.Hits} time(s), but none of the pointers looked like a buffer, so nothing could be judged. Do NOT switch the save fix on; send the report");
                }
                else if (save.Saves < 2)
                {
                    worries.Add($"save fix observing: {examined} save buffer(s) looked at in a single save. That is not enough to judge: save at least twice in one session (a minute apart), then look again. Do not switch the save fix on before");
                }
                else
                {
                    // Weak evidence (H-N10): Windows' heap may leave a freed block untouched and reuse its place late.
                    parts.Add($"save fix observing: {examined} save buffer(s) looked at over {save.Saves} saves; no free was seen (none handed out again, none changed){(save.Refused > 0 ? $" ({save.Refused} pointer(s) did not look like a buffer and were not looked at)" : string.Empty)}. That is not proof that the game never frees it: Windows may leave a freed buffer as it was and hand its place out much later. Send the report: the decision to switch it on is taken from it");
                }
            }
            else if (save.Disarmed)
            {
                worries.Add("the save fix stopped itself: the game's function did not behave like free(). Switch it off ('relight install --save-fix off') and send the report");
            }
            else
            {
                parts.Add($"save fix ON: {save.Freed} buffer(s) given back");
                // Saving happens long after the first half minute, so "healthy" proves nothing here:
                // only the loader's "exit" line shows that the game was closed in the ordinary way.
                if (!run.Has("exit") && !state.GameRunning)
                {
                    worries.Add("the game did not end normally with the save fix on. If it crashed while saving, switch the fix off ('relight install --save-fix off') and check your newest saves; Relight's copy from before the fix is in its data folder");
                }
            }
        }
        else if (saveFixAsked != 0 && run.Lines.Contains("savefix off"))
        {
            parts.Add("the save fix was set up after that start: it goes in at the next start");    // as for widescreen above
        }
        else if (saveFixAsked != 0 && run.Version >= 4)
        {
            worries.Add("the save fix was set up but the loader did not report it");
        }

        if (run.FixLoaded && run.FixHooks is not null)
        {
            (run.FixHooks.Contains("installed=28/28", StringComparison.Ordinal) && run.FixAccepted ? parts : worries).Add("the fix reports: " + run.FixHooks + (run.FixAccepted ? ", accepted by the game" : ", NOT confirmed before the renderer started"));
        }
        else if (run.FixLoaded)
        {
            worries.Add("the graphics fix left no log (logs\\K1DriverCompat.log)");
        }

        return worries.Count == 0
            ? new CheckResult(id, title, CheckStatus.Pass, Sentence(parts))
            : new CheckResult(id, title, CheckStatus.Warn, Sentence([.. parts, .. worries]), advice ?? "See relight\\relight.log and logs\\K1DriverCompat.log in the game folder.");
    }

    /// <summary>
    /// The HUD pinning (loader 8 and later): said when it was pinned, with how many elements were moved and (loader 9)
    /// stretched; a worry when it was not although relight.cfg asks for it (hud=1) and widescreen went in on that
    /// start. An older loader cannot pin it, so its log is not judged.
    /// </summary>
    private static void Hud(GameState state, List<string> parts, List<string> worries)
    {
        var run = state.Relight.LastRun;
        if (run.Version < 8 || run.Hud is not { } hud)
        {
            return;
        }

        if (hud.Pinned)
        {
            parts.Add($"HUD pinned to {hud.Screen} ({hud.Moved} element(s) moved{(hud.Stretched > 0 ? $", {hud.Stretched} stretched" : string.Empty)})");
        }
        else if (hud.Problem == HudRun.NoLayoutYet)
        {
            parts.Add("HUD pinning in, no HUD layout seen yet (the game had not shown its HUD by then)");
        }
        else if (hud.Problem == HudRun.ResultLost)
        {
            // Loader 10: the HUD loaded; what became of it is not in the log. Said, and no worry: nothing is known to be wrong.
            parts.Add("HUD pinning in; the game showed its HUD, but the log line that says what became of it was lost (the log's limits), so whether it was pinned is not known from this start");
        }
        else if (state.Relight.Hud && hud.Problem == HudRun.OffInSettings)
        {
            parts.Add("HUD pinning was set up after that start: it goes in at the next start");     // hud=0 then, hud=1 now
        }
        else if (state.Relight.Hud && run.Wide is not null && hud.Problem is not null)
        {
            // Skipped by the crash guard ("hud skipped: ..."): the general advice ("see relight.log") says nothing
            // of what that means or what to do, so it is said here.
            var skipped = run.Lines.Any(l => l.StartsWith("hud skipped:", StringComparison.Ordinal) && l.EndsWith(hud.Problem, StringComparison.Ordinal));
            worries.Add("HUD not pinned: " + hud.Problem + (skipped ? " (Relight's crash guard left the HUD pinning off; 'relight install' switches it back on, 'relight install --hud original' keeps the game's own layout)" : string.Empty));
        }
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"^gate: the protection of ([0-9]{1,10}) import slot\(s\) could not be put back$")]
    private static partial System.Text.RegularExpressions.Regex GateSlotsLeftWritable();

    /// <summary>Loader 13 and later: "code page 0xADDR (group): the protection could not be put back; it stays writable (error E)".</summary>
    [System.Text.RegularExpressions.GeneratedRegex(@"^code page 0x[0-9A-Fa-f]{1,8} \(([A-Za-z0-9_ -]{1,32})\): the protection could not be put back; it stays writable \(error [0-9]{1,10}\)$")]
    private static partial System.Text.RegularExpressions.Regex CodePageLeftWritable();

    /// <summary>
    /// Loader 10's two warnings about memory whose protection it could not put back after writing an import slot:
    /// the game's (the start gate) and the graphics fix's (the workaround for Intel's driver). The change itself
    /// worked each time; a page that should be read-only stayed writable for that session. A worry each.
    /// </summary>
    private static void LeftWritable(LoaderRun run, List<string> worries)
    {
        if (run.Lines.Select(l => GateSlotsLeftWritable().Match(l)).FirstOrDefault(m => m.Success) is { } gate)
        {
            worries.Add($"the start gate could not put the protection of {gate.Groups[1].Value} import slot(s) of the game back (the gate worked; that memory stayed writable)");
        }

        if (run.Lines.Contains("k1dc nul guard: the protection of the fix's import page could not be put back"))
        {
            worries.Add("the Intel driver workaround could not put the protection of the graphics fix's import page back (the workaround is in; that memory stayed writable)");
        }

        // Loader 13 and later: a page of the game's code it changed stayed writable for that session. Loader 13's "it is
        // read and execute now" (gone with loader 14, M14/N1) is not a worry: the code cannot be written, only the
        // page's other rights were not those before. A group put back after a failed write can leave such a page too: then
        // nothing of it is in, and the line must not say so (native review of 1.3.0).
        foreach (var group in run.Lines.Select(l => CodePageLeftWritable().Match(l)).Where(m => m.Success).Select(m => m.Groups[1].Value).Distinct(StringComparer.Ordinal))
        {
            worries.Add(run.Lines.Any(l => l.StartsWith(group + " not applied", StringComparison.Ordinal))
                ? $"a page of the game's code could not get its protection back while {group} was going in ({group} was not applied; that memory stayed writable for that session; if it happens at every start, send 'relight report')"
                : $"a page of the game's code that {group} changed could not get its protection back (the change is in; that memory stayed writable for that session; if it happens at every start, send 'relight report')");
        }
    }

    /// <summary>
    /// Loader 7's nul guard (M5g): it hands Intel's OpenGL driver NUL-terminated shader text from the graphics fix.
    /// Without it the fix crashes the game on Intel Arc a few seconds after start; elsewhere it changes nothing.
    /// </summary>
    private static void NulGuard(NulGuardRun? guard, List<string> parts, List<string> worries)
    {
        if (guard is null)
        {
            worries.Add("the loader did not report its Intel driver workaround");
            return;
        }

        if (!guard.In)
        {
            worries.Add($"Relight's workaround for Intel's OpenGL driver is not in: {guard.Problem}. That matters on Intel Arc graphics, where the graphics fix then crashes the game a few seconds after start");
            return;
        }

        parts.Add(guard.Calls == 0
            ? "Intel driver workaround in: the fix had not compiled its programs yet"
            : $"Intel driver workaround in: {guard.Terminated} program(s) handed over terminated");
        if (guard.Calls != 0 && guard.Terminated == 0)
        {
            worries.Add($"the Intel driver workaround saw {guard.Calls} program call(s) and terminated none of them, which matters on Intel Arc graphics");
        }

        if (guard.NoMem != 0 || guard.Missing != 0)
        {
            worries.Add($"the Intel driver workaround passed {guard.NoMem} program(s) on unterminated for lack of memory and had no driver function for {guard.Missing} call(s), which matters on Intel Arc graphics");
        }

        if (guard.Declined != 0)
        {
            // Loader 10: a later lookup of a name returned another address, and the fix got the driver's own function.
            worries.Add($"the Intel driver workaround had {guard.Declined} lookup(s) declined (the graphics fix got the driver's own function there, unwrapped), which matters on Intel Arc graphics");
        }
    }

    private static void Note(IReadOnlyList<string> lines, string prefix, bool good, string goodText, List<string> parts, List<string> worries)
    {
        if (good)
        {
            parts.Add(goodText);
            return;
        }

        var line = lines.FirstOrDefault(l => l.StartsWith(prefix, StringComparison.Ordinal));
        if (line is null)
        {
            worries.Add($"no word about {prefix}");
        }
        else if (line.Contains(" off in relight.cfg", StringComparison.Ordinal))
        {
            parts.Add(line);
        }
        else
        {
            worries.Add(line.TrimEnd(':'));
        }
    }

    private static string Sentence(IReadOnlyList<string> parts)
    {
        var text = string.Join("; ", parts);
        return text.Length == 0 ? "Nothing reported." : char.ToUpperInvariant(text[0]) + text[1..] + ".";
    }
}
