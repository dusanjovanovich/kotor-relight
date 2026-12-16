using System.IO.Abstractions;
using System.Text;
using Relight.Core.Games;
using Relight.Core.Ports;

namespace Relight.Core.Changes;

/// <summary>What to do about the game's screen size.</summary>
public enum ResolutionChoice
{
    /// <summary>Not said: keep what an earlier install set up; a first install leaves the size alone.</summary>
    Keep,

    /// <summary>Widescreen off: the game's own 4:3 sizes.</summary>
    Off,

    /// <summary>The size the main screen is running at now.</summary>
    Native,

    /// <summary>The size given in <see cref="InstallOptions.Size"/>.</summary>
    Exact,
}

/// <summary>What to do about the size of the game's menus and text (ADR 0019): experimental, off unless asked for.</summary>
public enum InterfaceChoice
{
    /// <summary>Not said: keep what an earlier install set up, if it still goes with the size (off for a first install).</summary>
    Keep,

    /// <summary>Original size.</summary>
    Off,

    /// <summary>Original size, and the loader writes down each panel the game builds (ui=1): what the census is checked against.</summary>
    Observe,

    /// <summary>Enlarged by the whole number that goes with the screen size (2 at 2560x1440 and 2560x1600, 3 at 3840x2160), the HUD with it.</summary>
    On,
}

/// <summary>What to do about the game's HUD at widescreen (1.0.0-rc.9).</summary>
public enum HudChoice
{
    /// <summary>Not said: keep what is set up; pinned for a first install with widescreen, or a settings file without hud.</summary>
    Keep,

    /// <summary>Pinned to the screen's edges at its original size (hud=1).</summary>
    Pinned,

    /// <summary>The game's own layout (hud=0, written so that a later plain install keeps the choice).</summary>
    Original,
}

/// <summary>What to do about the save fix (docs/adr/0016).</summary>
public enum SaveFixChoice
{
    /// <summary>Not said: keep what is set up (off for a first install).</summary>
    Keep,

    /// <summary>Off.</summary>
    Off,

    /// <summary>Watch what the game does with the buffer when it saves; change nothing.</summary>
    Observe,

    /// <summary>Free the buffer the game forgets when it saves. Experimental: it can damage saves.</summary>
    On,
}

/// <summary>Which parts to switch on.</summary>
/// <param name="GraphicsFix">Synchro's graphics fix. Null: keep what is set up now (on for a first install, Intel Arc graphics
/// included, where Relight works around Intel's OpenGL driver since 1.0.0-rc.8).</param>
/// <param name="CrashFixes">The four crash guards. Null: keep what is set up now (on for a first install).</param>
/// <param name="Resolution">What to do about the screen size.</param>
/// <param name="Size">The size, for <see cref="ResolutionChoice.Exact"/>.</param>
/// <param name="Interface">What to do about the size of menus and text (experimental, ADR 0019).</param>
/// <param name="SaveFix">What to do about the save fix.</param>
/// <param name="GraphicsFixAuto">'--graphics-fix auto': the default now, whatever is set up: on, on every graphics card
/// (Intel Arc too, since 1.0.0-rc.9). Ignored when <paramref name="GraphicsFix"/> is given.</param>
/// <param name="Hud">What to do about the game's HUD at widescreen.</param>
public sealed record InstallOptions(bool? GraphicsFix = null, bool? CrashFixes = null, ResolutionChoice Resolution = ResolutionChoice.Keep, ScreenSize? Size = null, InterfaceChoice Interface = InterfaceChoice.Keep, SaveFixChoice SaveFix = SaveFixChoice.Keep, bool GraphicsFixAuto = false, HudChoice Hud = HudChoice.Keep);

/// <summary>One line of a plan, as shown to the user.</summary>
/// <param name="Text">What will be done.</param>
/// <param name="AlreadyDone">True when the PC is already in that state.</param>
public sealed record PlanStep(string Text, bool AlreadyDone);

/// <summary>
/// Everything an install would do, worked out before anything is touched. If there are refusals
/// there is no journal and nothing can be applied.
/// </summary>
/// <param name="Journal">The record the engine will write and follow; null when refused.</param>
/// <param name="Steps">The plan in words.</param>
/// <param name="Refusals">Why Relight will not install here.</param>
/// <param name="Notes">Things worth knowing that do not stop the install.</param>
/// <param name="Content">The bytes of the small files generated for this install, by target.</param>
/// <param name="Fresh">True when there is no earlier install to build on (backups will be made).</param>
/// <param name="Retired">Changes of an earlier install that this one no longer wants (widescreen switched off): undone first.</param>
/// <param name="ClearGuard">True when the loader's crash guard has a strike against it: its log is removed so it starts clean.</param>
/// <param name="CopySavesAs">Not null when a fresh copy of the saves is to be made first; the text is the copy's name suffix.</param>
/// <param name="BackUpSettingsFile">
/// True when an earlier install never changed the game's settings file and this one will: the file is backed
/// up first, so `restore` can put it back (the game wrote it after the first install).
/// </param>
public sealed record InstallPlan(
    Journal? Journal,
    IReadOnlyList<PlanStep> Steps,
    IReadOnlyList<string> Refusals,
    IReadOnlyList<string> Notes,
    IReadOnlyDictionary<string, byte[]> Content,
    bool Fresh,
    IReadOnlyList<JournalOp>? Retired = null,
    bool ClearGuard = false,
    string? CopySavesAs = null,
    bool BackUpSettingsFile = false)
{
    /// <summary>True when the game is already exactly as an install would leave it.</summary>
    public bool NothingToDo => Journal is { Phase: JournalPhase.Installed } && !Fresh && Steps.All(s => s.AlreadyDone);
}

/// <summary>Builds the plan for `relight install`. It only reads.</summary>
public sealed class InstallPlanner(IFileSystem files, IRegistryStore registry, IPayloadStore payload, JournalStore journals, StateReader reader, IGameProfileProvider profiles)
{
    private const string GraphicsSection = "Graphics Options";
    private const int DesignedRate = 60; // the game's speed is tied to 60 pictures a second

    /// <summary>Works out what installing would do to this game.</summary>
    public InstallPlan Plan(GameState state, InstallOptions options, string toolVersion)
    {
        var refusals = new List<string>();
        var notes = new List<string>();
        if (state.Elevated)
        {
            return Refused([GameFiles.ElevatedRefusal]); // its record would land in another profile (M5e A1)
        }

        if (!state.Location.Found || state.Location.Path is null)
        {
            return Refused([state.Location.Detail + " Install the game from Steam, or point at it with --game-dir."]);
        }

        var game = state.Location.Path;
        if (state.Location.Ambiguous)
        {
            refusals.Add("The game is in more than one Steam library. Say which one with --game-dir <folder>.");
        }

        refusals.AddRange(new[] { reader.InGame(game, GameFiles.Folder) }.Concat(journals.DeletedIn(game)).Where(f => AtomicFile.IsLink(files, f)).Select(GameFiles.LinkRefusal));

        var settings = reader.InGame(game, profiles.Profile.IniName);
        if (files.File.Exists(settings) && !IniEditor.IsPlainText(files.File.ReadAllBytes(settings)))
        {
            refusals.Add($"{profiles.Profile.IniName} is not a plain text file (it looks like it was saved as UTF-16 by an editor). Relight will not edit it in that form. Open it in Notepad, choose Save As with the encoding ANSI or UTF-8, then run this again.");
        }

        if (state.Exe is not { Kind: ExeKind.Known, Supported: true })
        {
            refusals.Add($"The exe is not Steam's own ({state.Exe.Label}). Relight only changes a game it can identify. Steam's \"Verify integrity of game files\" restores the original.");
        }

        if (state.GameRunning)
        {
            refusals.Add("The game is running. Close it first.");
        }

        if (state.CompatibilityFlagsOfOtherKind)
        {
            // Install writes the per-user flags and uninstall puts them back: neither may guess at a value it cannot read (rule 1).
            refusals.Add($"{GameFiles.FlagsOfOtherKind(profiles.Profile.ExeName)} Relight changes them at install, so it changes nothing. {GameFiles.FlagsOfOtherKindAdvice(profiles.Profile.ExeName)}");
        }

        foreach (var conflict in state.Components.Where(c => c.Kind == SignatureKind.Conflict))
        {
            refusals.Add($"Another mod is installed: {conflict.Name}. {conflict.Note}");
        }

        if (!payload.Complete)
        {
            refusals.Add("This build of Relight does not contain the loader (a developer build). Use a release zip.");
        }

        Journal? existing = null;
        var recordUnusable = false;
        try
        {
            existing = journals.Read(game);
        }
        catch (InvalidDataException e) when (JournalStore.IsNewer(e))
        {
            recordUnusable = true;
            refusals.Add("This game was set up by a newer Relight. Use that version, or uninstall with it first.");
        }
        catch (InvalidDataException)
        {
            recordUnusable = true;
            refusals.Add("Relight's record of an earlier install cannot be read. Run 'relight uninstall --forget-record' first: it removes Relight's files without the record.");
        }

        if (existing is { Schema: > Journal.CurrentSchema })
        {
            recordUnusable = true;
            refusals.Add("This game was set up by a newer Relight. Use that version, or uninstall with it first.");
        }

        // A record that cannot be used is refused with its own way out; the look at the video library would add
        // "Run 'relight uninstall' first", which refuses there too (M6 end-to-end bug 4).
        var original = recordUnusable ? null : OriginalBink(state, game, existing, refusals);
        if (refusals.Count > 0 || original is null)
        {
            return Refused(refusals);
        }

        var wide = Widescreen(state, options, existing, refusals, notes);
        if (refusals.Count > 0)
        {
            return Refused(refusals);
        }

        // A switch that was not named keeps its present value, hand-set or not: running a plain
        // 'relight install' (the advice after a crash-guard stop) must not switch a part back on.
        var present = existing is null ? null : reader.ReadConfig(game);
        var hud = Hud(options, wide, existing, present, refusals, notes);
        if (refusals.Count > 0)
        {
            return Refused(refusals);
        }

        var ui = Interface(state, game, options, wide, hud, existing, present, refusals, notes);
        if (refusals.Count > 0)
        {
            return Refused(refusals);
        }

        if (ui >= 2)
        {
            // Said better by the interface note: the menus and the HUD are enlarged, not left at their pixel size.
            notes.RemoveAll(n => n.Contains("original pixel size", StringComparison.Ordinal) || n.StartsWith("The game's HUD is pinned to the screen's edges at its original size.", StringComparison.Ordinal));
        }

        // A switch the file does not mention (an empty or unreadable file) is repaired to its default, on;
        // one it mentions keeps its value, a deliberate k1dc=0 included (H-C5).
        // The graphics fix by default: on, on every graphics card. On Intel Arc its shader programs crashed Intel's OpenGL
        // driver a few seconds after start (M5f); loader 7 works around that driver bug (the nul guard, M5g), which worked
        // on the owner's Arc PC (the rc.8 test), so since 1.0.0-rc.9 the default is on there too (the owner's decision).
        // Named on or off always wins.
        var (arc, other) = GraphicsAdapters.ArcAndOther(registry);
        var keepPresent = options.GraphicsFix is null && !options.GraphicsFixAuto && present?.Present.Contains("k1dc") == true;
        var graphicsFix = options.GraphicsFix ?? (!keepPresent || present!.GraphicsFix);
        if (arc is not null && !graphicsFix && keepPresent)
        {
            notes.Add($"Intel Arc graphics found ({arc.Name}): the graphics fix stays off, as set up. '--graphics-fix auto' now switches it on, with Relight's workaround for Intel's OpenGL driver (it worked on a real Arc PC).");
        }
        else if (arc is not null && other is not null && graphicsFix)
        {
            notes.Add($"Intel Arc graphics ({arc.Name}) and {other.Name} found: the graphics fix is on. Should the game run on the Intel Arc, Relight works around Intel's OpenGL driver bug (it worked on a real Arc PC); if it still closes a few seconds after start: 'relight install --graphics-fix off'.");
        }
        else if (arc is not null && graphicsFix)
        {
            notes.Add($"Intel Arc graphics found ({arc.Name}): with the graphics fix on, Relight works around Intel's OpenGL driver bug (it worked on a real Arc PC). If the game still closes a few seconds after start: 'relight install --graphics-fix off'.");
        }

        var crashFixes = options.CrashFixes ?? (present?.Present.Contains("memfix") == true ? present.CrashFixes : true);
        if (present is { Enabled: false })
        {
            notes.Add("Relight was switched off in its settings file (enabled was not 1). This install switches it on again.");
        }

        // The save fix (docs/adr/0016): off unless asked for; "on" never on a first install.
        var saveFix = options.SaveFix switch
        {
            SaveFixChoice.Off => 0,
            SaveFixChoice.On => 1,
            SaveFixChoice.Observe => 2,
            _ => present?.SaveFix ?? 0,
        };
        if (options.SaveFix == SaveFixChoice.On && existing is null)
        {
            return Refused(["The save fix cannot be switched on with a first install. Install first, play and save a few times with '--save-fix observe', look at what 'relight verify' says about it, and only then decide (docs: known issues, saving)."]);
        }

        if (options.SaveFix == SaveFixChoice.On && present?.SaveFix != 1 && NotYetForOn(state) is { Count: > 0 } missing)
        {
            return Refused([$"The save fix cannot be switched on yet: {string.Join("; ", missing)}. It is switched on only after an observe run over two saves or more in which no buffer was handed out again or changed, with Windows' Fault Tolerant Heap off for the game. Run 'relight install --save-fix observe', play and save at least twice, quit, look at 'relight verify', then try again (docs: known issues, saving)."]);
        }

        string? copySavesAs = null;
        if (saveFix == 1)
        {
            notes.Add("THE SAVE FIX IS EXPERIMENTAL. It changes how the game writes saves. If it is wrong for this build of the game it can damage the save being written, including an older save that is being overwritten. 'relight install --save-fix off' switches it off.");
            // A fresh copy every time the save fix goes from not on to on (rule 8b, H-C19). Only while it
            // is on already, and a copy from before it exists, is none made: the plan names that copy.
            var backups = journals.BackupsFolder(game);
            var newest = files.Directory.Exists(backups) ? files.Directory.EnumerateDirectories(backups, SavesCopies.BeforeSaveFixPattern).OrderBy(c => SavesCopies.Order(files.Path.GetFileName(c))).ThenBy(c => c, StringComparer.Ordinal).LastOrDefault() : null;
            if (present?.SaveFix != 1 || newest is null)
            {
                copySavesAs = SavesCopies.BeforeSaveFix;
                notes.Add("A copy of your saves as they are now is made first. Only those are copied: saves made later, and copies in Steam Cloud, are not protected.");
            }
            else
            {
                notes.Add($"The save fix is already on, so no new copy of your saves is made. The copy made before it was switched on is {newest}{Made(newest)}; saves made since then, and copies in Steam Cloud, are not protected.");
            }
        }
        else if (saveFix == 2)
        {
            notes.Add("The save fix only observes: it changes nothing about saving. Play, save a few times, quit, then run 'relight verify' (and 'relight report'): the log says what the game does with the buffer.");
        }

        var config = Encoding.ASCII.GetBytes(GameFiles.ConfigText(graphicsFix, crashFixes, wide, ui, saveFix, hud));
        var licences = Encoding.UTF8.GetBytes(payload.Licences);
        var content = new Dictionary<string, byte[]> { [GameFiles.Config] = config, [GameFiles.Licences] = licences };
        var loader = payload.Items.Single(i => i.Id == "loader");
        var fix = payload.Items.Single(i => i.Id == "k1dc");

        var ops = new List<JournalOp>();
        var text = new List<string>();
        void AddFile(string target, string after, string words)
        {
            var before = existing?.Ops.FirstOrDefault(o => o.Kind == OpKind.File && o.Target == target);
            var current = reader.Fingerprint(reader.InGame(game, target));
            if (before is null && current is not null && current != after)
            {
                refusals.Add($"{target} already exists in the game folder and is not Relight's. Move it away first.");
            }

            // A file an earlier install wrote differently is still ours: remember that fingerprint.
            ops.Add(new JournalOp(OpKind.File, target, before?.Before, after, Prior: PriorOf(before, current, after)));
            text.Add(words);
        }

        AddFile(GameFiles.Fix, fix.Sha256, $"Add {GameFiles.Fix.Replace('/', '\\')}  ({fix.Name} {fix.Version}, unmodified)");
        AddFile(GameFiles.Config, GameFiles.Fingerprint(config), $"Add {GameFiles.Config.Replace('/', '\\')}  (graphics fix {OnOff(graphicsFix)}, crash fixes {OnOff(crashFixes)}, widescreen {wide?.ToString() ?? "off"}{(wide is null ? string.Empty : hud ? ", HUD pinned to the screen edges" : ", HUD original layout")}{ui switch { 1 => ", interface observed", 2 or 3 => $", interface x{ui} (experimental)", _ => string.Empty }}{saveFix switch { 1 => ", save fix ON (experimental)", 2 => ", save fix observing", _ => string.Empty }})");
        AddFile(GameFiles.Licences, GameFiles.Fingerprint(licences), $"Add {GameFiles.Licences.Replace('/', '\\')}");
        AddFile(GameFiles.Original, original, $"Keep the game's own video library as {GameFiles.Original}");
        var kept = new HashSet<JournalOp>(ReferenceEqualityComparer.Instance);
        var retired = AddSettings(state, game, existing, wide, ops, text, notes, kept);
        AddCompatibilityFlag(state, game, existing, ops, text, notes);
        var earlierProxy = existing?.Ops.FirstOrDefault(o => o.Kind == OpKind.File && o.Target == GameFiles.Proxy);
        ops.Add(new JournalOp(OpKind.File, GameFiles.Proxy, original, loader.Sha256, Prior: PriorOf(earlierProxy, state.Bink.Sha256, loader.Sha256)));
        text.Add($"Replace {GameFiles.Proxy} with Relight's loader (last, in one step)");
        if (refusals.Count > 0)
        {
            return Refused(refusals);
        }

        var preexisting = existing?.Preexisting ?? [.. GameFiles.RuntimeFiles.Concat(["logs"]).Where(f => Exists(reader.InGame(game, f)))];
        var journal = new Journal(Journal.SchemaFor(ops), toolVersion, game, state.Exe.Sha256!, existing?.Phase ?? JournalPhase.Installing, original, existing?.SavesBackup, preexisting, ops, existing?.IniBackupSha256);
        // The record is checked as it will be read back before anything is written: a record Relight itself would
        // call damaged must never be the only way back (final M5e reviews: safety M1).
        if (journals.Problem(journal) is { } problem)
        {
            return Refused([$"Relight would write a record of this install that it could not read back ({problem}). Nothing was changed. Please report this as a bug ('relight report' collects what is needed)."]);
        }

        var steps = new List<PlanStep>();
        if (existing is null)
        {
            steps.Add(new PlanStep($"Back up {GameFiles.Proxy}, {profiles.Profile.IniName} and your saves to Relight's data folder", false));
        }

        // The game wrote its settings file after the first install, and this install is the first to change it:
        // back it up as it is now, before anything of Relight's is in it (finding H-C3). Decided by the record, not
        // by a backup file being there: one left by an install cut off before its journal was written has no
        // recorded fingerprint, so restore could never check it; it is taken again (final differential review F2).
        var backUpSettings = existing is { IniBackupSha256: null } && !existing.Ops.Any(o => o.Kind == OpKind.IniKey) && ops.Any(o => o.Kind == OpKind.IniKey)
            && files.File.Exists(settings);
        if (backUpSettings)
        {
            steps.Add(new PlanStep($"Back up {profiles.Profile.IniName} to Relight's data folder (before Relight first changes it)", false));
        }

        if (copySavesAs is not null && existing is not null)
        {
            steps.Add(new PlanStep("Copy your saves as they are now to Relight's data folder (before the save fix is switched on)", false));
        }

        var name = profiles.Profile.IniName;
        steps.AddRange(retired.Select(op => new PlanStep(op.Before is null ? $"Remove {op.Key} from {name}  (widescreen off)" : $"Put {op.Key} back to {op.Before} in {name}  (widescreen off)", false)));
        var lines = state.Relight.LastRun.Lines;
        var clearGuard = state.Relight.LastRun.Interface is { SwitchedOff: true } || lines.Any(l => l.StartsWith("stopped:", StringComparison.Ordinal) && l.Contains("did not finish", StringComparison.Ordinal))
            || state.Relight.LastRun.DiedAfterApplying()
            || state.Relight.LastRun.HudEndedEarly()    // loader 9's five-second HUD rule: the guard reads it from this log
            || state.Relight.LastRun.NextStart() is { Skip: true } or { InterfaceOff: true }; // whatever else the guard would hold back
        if (clearGuard)
        {
            steps.Add(new PlanStep("Reset the crash guard (the game did not survive a recent start with Relight in it)", false));
        }

        steps.AddRange(ops.Select((op, i) => new PlanStep(text[i], reader.StateOf(journal, op) == OpState.After || kept.Contains(op))));
        return new InstallPlan(journal, steps, [], notes, content, existing is null, retired, clearGuard, existing is null ? null : copySavesAs, backUpSettings);
    }

    /// <summary>
    /// What the last start's log lacks before the save fix may be switched on (the owner's rule, M5c): an observe
    /// run over two saves or more that ended with "exit", with buffers really looked at, none handed out again and
    /// none changed, and no Fault Tolerant Heap on the exe, which can hide the very fault observe looks for (H-K1). Empty: nothing.
    /// </summary>
    private List<string> NotYetForOn(GameState state)
    {
        var missing = new List<string>();
        var log = state.Relight.LastRun;
        var run = log.SaveFix;
        if (run?.Mode != "observe")
        {
            missing.Add("the last start of the game has no observe run in its log");
        }
        else
        {
            // The counts are written now and then and once more at exit: without "exit" the newest may be missing,
            // a repeat seen last among them (final differential review F1).
            if (log.SaveFixCountsStale())
            {
                missing.Add("the log reached its size limit and the game did not exit normally, so the newest counts are missing");
            }
            else if (!log.Has("exit"))
            {
                missing.Add("the observe session did not end with a normal exit, so its newest counts may be missing");
            }

            if (run.Saves < 2)
            {
                missing.Add($"the observe run saw {run.Saves} save(s); at least 2 are needed");
            }

            if (run.Saves > 0 && run.Hits <= run.Refused)
            {
                missing.Add("the observe run could look at none of the save buffers");
            }

            if (run.Repeats > 0)
            {
                missing.Add($"the game handed {run.Repeats} buffer(s) out again, so it frees them itself: do not switch the fix on");
            }

            if (run.Changed > 0)
            {
                missing.Add($"{run.Changed} buffer(s) changed after the game let go of them: do not switch the fix on");
            }
        }

        if (Doctor.CompatibilityLayers.FaultTolerantHeapOn(registry, profiles, state).Count > 0)
        {
            missing.Add($"Windows' Fault Tolerant Heap is on for {profiles.Profile.ExeName} ('relight doctor' says how to clear it), so an observe run cannot be judged");
        }

        return missing;
    }

    private static string OnOff(bool on) => on ? "on" : "off";

    /// <summary>When a saves copy was made, from its name (saves-yyyyMMdd-HHmmss...), as ", made 2026-12-13 10:15 UTC".</summary>
    private string Made(string copy) =>
        SavesCopies.MadeAt(files.Path.GetFileName(copy)) is { } made
            ? ", made " + made.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture) + " UTC"
            : string.Empty;

    private static InstallPlan Refused(IReadOnlyList<string> refusals) => new(null, [], refusals, [], new Dictionary<string, byte[]>(), false);

    private bool Exists(string path) => files.File.Exists(path) || files.Directory.Exists(path);

    /// <summary>
    /// The one earlier value of Relight's a new record remembers for a file or setting (<see cref="JournalOp.Prior"/>),
    /// so that what is on the PC stays Relight's to undo while the new value is not written yet. It is what is there
    /// NOW, when the record before this one already calls that Relight's (its value, or the one it remembered) and it
    /// is not the new value: the disk decides, not the record (M5c/C7: two changes in a row that each stopped before
    /// writing left a record of the second and third value while the PC still held the first). Otherwise, as
    /// before: the earlier record's value when it differs from the new one, else the one that record remembered.
    /// </summary>
    private static string? PriorOf(JournalOp? earlier, string? now, string after)
    {
        if (earlier is null)
        {
            return null;
        }

        if (now is not null && now != after && (now == earlier.After || now == earlier.Prior))
        {
            return now;
        }

        return earlier.After != after ? earlier.After : earlier.Prior;
    }

    /// <summary>Finds the fingerprint of the game's own video library, or adds the reason it cannot be trusted.</summary>
    private string? OriginalBink(GameState state, string game, Journal? existing, List<string> refusals)
    {
        var kept = reader.Fingerprint(reader.InGame(game, GameFiles.Original));
        switch (state.Bink.Kind)
        {
            case BinkKind.Original:
                if (existing is not null && existing.OriginalBinkSha256 != state.Bink.Sha256)
                {
                    refusals.Add($"{GameFiles.Proxy} is not the file recorded at install time (the game may have been updated). Run 'relight uninstall', then install again: uninstall leaves the game's new file as it is.");
                    return null;
                }

                return state.Bink.Sha256;
            case BinkKind.Other:
                // A library with its own code and another export table than the game's (M5c/X3): another mod's
                // stub-style proxy, another version of the library, or a stray DLL. Never replaced, and never kept
                // as "the game's own": every name the loader would not pass on is listed (the first PC test showed 3 of 28).
                var (unknown, missing) = reader.TableDifference(state.Bink);
                var what = unknown.Count > 0
                    ? $"it has {unknown.Count} function{(unknown.Count == 1 ? string.Empty : "s")} Relight's loader does not pass on: {string.Join(", ", unknown)}"
                    : missing > 0 ? $"{missing} of the functions of the Steam game's library are missing from it"
                    : "its functions are numbered differently from the Steam game's library";
                refusals.Add($"{GameFiles.Proxy} is not the game's own video library: {what}. Relight will not replace a library it does not fully cover. If another mod put it there, remove that mod, or use Steam's \"Verify integrity of game files\"; if it is the game's own file, 'relight report' collects its full list for a bug report.");
                return null;
            case BinkKind.RelightProxy or BinkKind.Missing when existing is not null && kept == existing.OriginalBinkSha256:
                return existing.OriginalBinkSha256;
            case BinkKind.RelightProxy or BinkKind.Missing when existing is not null && reader.Fingerprint(journals.BackupPath(game, GameFiles.Proxy)) == existing.OriginalBinkSha256:
                // The kept original is gone from the game folder, but the backup taken at install is
                // intact: the engine puts it back from there (a repair).
                return existing.OriginalBinkSha256;
            case BinkKind.RelightProxy:
                refusals.Add("Relight's loader is in the game folder but its record or the kept original is missing. Run 'relight uninstall' first.");
                return null;
            case BinkKind.Missing:
                refusals.Add($"{GameFiles.Proxy} is missing from the game folder. Steam's \"Verify integrity of game files\" restores it.");
                return null;
            case BinkKind.ForeignProxy:
                refusals.Add($"{GameFiles.Proxy} has been replaced by another mod's loader. Remove that mod first (or use Steam's \"Verify integrity of game files\").");
                return null;
            default:
                refusals.Add($"{GameFiles.Proxy} is not a 32-bit Windows library. Steam's \"Verify integrity of game files\" restores it.");
                return null;
        }
    }

    /// <summary>
    /// Decides the widescreen size, or null for none. A size newly asked for is checked hard (it must
    /// be on the list and the screen must offer it); a size kept from an earlier install is not
    /// re-argued here: `doctor` warns if the screen has changed since.
    /// </summary>
    private ScreenSize? Widescreen(GameState state, InstallOptions options, Journal? existing, List<string> refusals, List<string> notes)
    {
        var allowed = string.Join(", ", ScreenSize.Allowed);
        ScreenSize? size;
        switch (options.Resolution)
        {
            case ResolutionChoice.Off:
                if (StateReader.WideOf(existing) is not null && state.Location.Path is not null && !IniWritable(state, state.Location.Path))
                {
                    refusals.Add($"{profiles.Profile.IniName} cannot be written (missing or read-only), so the size cannot be put back. Fix that, then run this again.");
                }

                return null;
            case ResolutionChoice.Keep:
                size = StateReader.WideOf(existing);
                return size is { IsAllowed: true } ? size : null;
            case ResolutionChoice.Native:
                if (state.Display.Current is not { } now)
                {
                    refusals.Add("The screen's size cannot be read here. Give the size instead: --resolution 1920x1200.");
                    return null;
                }

                size = new ScreenSize(now.Width, now.Height);
                break;
            default:
                size = options.Size;
                break;
        }

        if (size is not { IsAllowed: true })
        {
            var offered = ScreenSize.OfferedBy(state.Display);
            var hint = offered.Count == 0 ? " This screen offers none of them." : $" This screen offers {string.Join(" and ", offered)}: for example 'relight install --resolution {offered[^1]}'.";
            refusals.Add($"{size?.ToString() ?? "That"} is not a size Relight sets. Version 1 sets {allowed} and nothing else.{hint}");
            return null;
        }

        if (state.Display.Modes.Count == 0)
        {
            refusals.Add($"The screen's modes cannot be read here, so Relight cannot check that it offers {size}. It only sets a size it has checked.");
            return null;
        }

        if (!state.Display.Offers(size.Width, size.Height))
        {
            refusals.Add($"This screen does not offer {size} at 32-bit colour. The game would fall back to a small 4:3 size.");
            return null;
        }

        var name = profiles.Profile.IniName;
        var path = state.Location.Path is null ? null : reader.InGame(state.Location.Path, name);
        if (!state.IniExists || path is null)
        {
            refusals.Add($"{name} does not exist yet, and the size is set there. Start the game once from Steam, then run this again.");
            return null;
        }

        if (files.File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly))
        {
            refusals.Add($"{name} is read-only, and the size is set there. Clear the read-only flag, then run this again.");
            return null;
        }

        if (state.Exe.StartCalls is { Count: 0 })
        {
            notes.Add("This exe's import table shows none of the Windows calls the loader waits for at start. Widescreen may arrive too late; 'relight verify' will say after the first start.");
        }

        notes.Add($"The game's menus keep their original pixel size: at {size} they are small and centred.");
        if (size is { Width: 3840, Height: 2160 })
        {
            notes.Add("At 3840x2160 the game's interface keeps its original pixel size and is small. For the size it has on a 1080p screen, use --resolution 1920x1080: a 4K screen enlarges it exactly 2x (switch on integer scaling in Intel's or AMD's graphics settings for a sharp picture).");
        }

        return size;
    }

    /// <summary>
    /// Decides whether the game's HUD is pinned to the screen's edges (hud=1, 1.0.0-rc.9; the original layout is written
    /// as hud=0, so a plain install keeps it). Only with widescreen: without it the game's own layout fits its 4:3 sizes,
    /// and no hud line is written. Not said: keep what is set up; pinned for a first install with widescreen, or a
    /// settings file that does not mention hud (one from before rc.9).
    /// </summary>
    private static bool Hud(InstallOptions options, ScreenSize? wide, Journal? existing, LoaderConfig? present, List<string> refusals, List<string> notes)
    {
        if (wide is null)
        {
            if (options.Hud == HudChoice.Pinned)
            {
                refusals.Add("Pinning the HUD needs widescreen: add --resolution native (or a size).");
            }

            return false;
        }

        var pinned = options.Hud switch
        {
            HudChoice.Pinned => true,
            HudChoice.Original => false,
            _ => existing is null || present?.Present.Contains("hud") != true || present.Hud,
        };
        notes.Add(pinned
            ? "The game's HUD is pinned to the screen's edges at its original size. '--hud original' keeps the game's own layout (top-left corner)."
            : $"The game's HUD keeps its own layout: at {wide} it sits in the top-left corner. '--hud pinned' pins it to the screen's edges.");
        return pinned;
    }

    /// <summary>
    /// Decides the interface (ADR 0019, experimental): 0 original size, 1 observed, 2 or 3 the factor written for the
    /// loader. Only with widescreen; a factor only at a size that takes one, with the HUD pinned, after a first install,
    /// and with no interface layouts of a mod in the Override folder. Not named: kept while it still fits.
    /// </summary>
    private int Interface(GameState state, string game, InstallOptions options, ScreenSize? wide, bool hud, Journal? existing, LoaderConfig? present, List<string> refusals, List<string> notes)
    {
        var kept = present?.InterfaceScale ?? 0;
        if (options.Interface == InterfaceChoice.Keep && kept == 0 && present is not null && StateReader.InterfaceKeys.Where(present.Present.Contains).ToList() is { Count: > 0 } stale)
        {
            // An install of 1.0.0-rc.8 wrote ui=2 at 1920x1200 (or ui=4 at 3840x2160): the loader no longer takes those.
            notes.Add($"{GameFiles.Config.Replace('/', '\\')} has interface settings the loader does not take ({string.Join(", ", stale)}): this install removes them. 'relight install --ui-scale on' (experimental) sets them anew.");
        }

        if (options.Interface == InterfaceChoice.Off || (options.Interface == InterfaceChoice.Keep && kept == 0))
        {
            return 0;
        }

        var asked = options.Interface switch { InterfaceChoice.Observe => 1, InterfaceChoice.On => 2, _ => kept };
        var named = options.Interface != InterfaceChoice.Keep;
        var written = existing?.Ops.FirstOrDefault(o => o.Kind == OpKind.File && o.Target == GameFiles.Config)?.After;
        if (!named && kept >= 2 && (written is null || written != reader.Fingerprint(reader.InGame(game, GameFiles.Config))))
        {
            // The file is not the one Relight wrote (a hand edit, or one from before this record): other hand-set choices
            // are kept, but a plain install never switches the scaling experiment on by itself (differential review M10).
            // Observe set by hand is kept: it enlarges nothing.
            notes.Add($"{GameFiles.Config.Replace('/', '\\')} asks for the interface enlarged x{kept}, but the file was changed since Relight wrote it: this install leaves the interface as the game draws it. '--ui-scale on' sets it.");
            return 0;
        }

        var run = state.Relight.LastRun;
        if (!named && (run.Interface is { SwitchedOff: true } || run.NextStart().InterfaceOff))
        {
            // The crash guard took the interface out after a start or session that did not end well: a plain install
            // (the general advice after a guard stop) does not put an experiment back; naming it does.
            notes.Add($"The crash guard switched the interface {(kept == 1 ? "observing" : "scaling")} off after a start that did not end well: this install leaves it off. '--ui-scale {(kept == 1 ? "observe" : "on")}' tries it again.");
            return 0;
        }

        if (wide is null)
        {
            if (named)
            {
                refusals.Add("'--ui-scale' needs widescreen: add --resolution native (or a size).");
            }
            else
            {
                notes.Add("Widescreen is off, so the interface goes back to its original size, and observing it stops.");
            }

            return 0;
        }

        if (asked == 1)
        {
            notes.Add("The interface keeps its size; the loader writes down each panel the game builds, to check Relight's list of them (an experiment, ADR 0019). Play a little: the main menu, the inventory, a dialogue, a fight. Quit, then 'relight report' collects the log. '--ui-scale off' stops it.");
            return 1;
        }

        var layouts = InterfaceLayouts(game);
        string? why = wide.InterfaceScale == 0
            ? $"At {wide} no whole-number enlargement fits: interface scaling is set for 2560x1440 and 2560x1600 (x2) and 3840x2160 (x3); 1920x1200 waits for what '--ui-scale observe' shows of the main menu."
            : !hud ? "Interface scaling enlarges the HUD too, and pins it to the screen's edges: add --hud pinned."
            : !named && wide.InterfaceScale != kept ? $"At {wide} the factor is x{wide.InterfaceScale}, not the x{kept} that was set up: '--ui-scale on' sets the new one."
            : layouts is null ? "The game's Override folder cannot be read, so Relight cannot tell whether a mod changes the panels: it does not enlarge them. Check the folder's permissions; '--ui-scale observe' still works."
            : layouts.Count > 0 ? $"The game's Override folder has interface layouts from a mod ({string.Join(", ", layouts.Take(3))}{(layouts.Count > 3 ? ", ..." : string.Empty)}). Relight's list of panels is the game's own, so it does not enlarge them. '--ui-scale observe' still works."
            : null;
        if (why is not null)
        {
            if (named)
            {
                refusals.Add(why);
            }
            else
            {
                notes.Add($"The interface goes back to its original size. {why}");
            }

            return 0;
        }

        if (named && existing is null)
        {
            refusals.Add("Interface scaling cannot be switched on with a first install. Install first and start the game once (with '--ui-scale observe' if you like), then run 'relight install --ui-scale on'.");
            return 0;
        }

        notes.Add($"INTERFACE SCALING DOES NOT WORK YET (an experiment, a work in progress). In its first run in the real game (2026-12-16) the enlarging stopped at the first panel the game builds (a tooltip), before it enlarged anything, and clicks then missed the buttons: the menus could not be clicked through to load a game. In that run no file and no save was harmed; 'relight install --ui-scale off', then a new start of the game, put it right. '--ui-scale observe' is what helps the next version. (At {wide} it is meant to show menus, popups, the main menu, the HUD and the text enlarged x{wide.InterfaceScale}. Do not change the screen size in the game's own options while it is on.)");
        return wide.InterfaceScale;
    }

    /// <summary>
    /// The interface layouts (.gui files) in the game's Override folder, by name: a mod that changes panels. Null when
    /// the folder cannot be listed: not known, so not "none" (differential review M10).
    /// </summary>
    private List<string>? InterfaceLayouts(string game)
    {
        var folder = reader.InGame(game, "Override");
        try
        {
            return files.Directory.Exists(folder)
                ? [.. files.Directory.EnumerateFiles(folder).Select(f => files.Path.GetFileName(f)).Where(n => n.EndsWith(".gui", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.OrdinalIgnoreCase)
                    .Select(n => new string([.. n.Select(c => c is >= ' ' and <= '~' ? c : '?')]))]   // a name as the user is shown it: printable ASCII
                : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private bool IniWritable(GameState state, string game) =>
        state.IniExists && !files.File.GetAttributes(reader.InGame(game, profiles.Profile.IniName)).HasFlag(FileAttributes.ReadOnly);

    /// <summary>
    /// Adds the ini changes and returns the earlier install's ini changes that are no longer wanted
    /// (to be undone first). An earlier change carried over only as a record (the file cannot be written
    /// now) goes into <paramref name="kept"/>: the plan shows it as already in place.
    /// </summary>
    private List<JournalOp> AddSettings(GameState state, string game, Journal? existing, ScreenSize? wide, List<JournalOp> ops, List<string> text, List<string> notes, HashSet<JournalOp> kept)
    {
        var name = profiles.Profile.IniName;
        var path = reader.InGame(game, name);
        var earlierOps = existing?.Ops.Where(o => o.Kind == OpKind.IniKey).ToList() ?? [];
        var blocked = !state.IniExists ? $"{name} does not exist yet, so V-Sync and the refresh rate are left alone. Start the game once, then run install again."
            : files.File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly) ? $"{name} is read-only, so its settings are left alone."
            : null;
        if (blocked is not null)
        {
            notes.Add(blocked);

            // What an earlier install changed stays on record, so uninstall can still put it back.
            foreach (var earlier in earlierOps)
            {
                ops.Add(earlier);
                kept.Add(earlier);
                text.Add($"Keep the record of {earlier.Key} in {name}");
            }

            return [];
        }

        var ini = IniEditor.Parse(files.File.ReadAllBytes(path));
        var settings = new List<(string Key, string Value)> { ("V-Sync", "1"), ("RefreshRate", RefreshRate(state, ini, wide, StateReader.BeforeWide(existing), notes).ToString(System.Globalization.CultureInfo.InvariantCulture)) };
        if (wide is not null)
        {
            settings.Add(("Width", wide.Width.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            settings.Add(("Height", wide.Height.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        foreach (var (key, value) in settings)
        {
            var earlier = earlierOps.FirstOrDefault(o => o.Key == key);
            var before = earlier is not null ? earlier.Before : ini.Get(GraphicsSection, key);
            // A value an earlier install wrote (another size, say) is still ours: remember it.
            var now = ini.Get(GraphicsSection, key);
            ops.Add(new JournalOp(OpKind.IniKey, name, before, value, GraphicsSection, key, PriorOf(earlier, now, value)));
            text.Add(now == value ? $"Set {key}={value} in {name}" : $"Set {key}={value} in {name}  (now {now ?? "not set"})");
        }

        return [.. earlierOps.Where(o => settings.All(s => s.Key != o.Key))];
    }

    /// <summary>
    /// The refresh rate to write. The game asks the screen for a size, a colour depth and a refresh
    /// rate together; if the screen has no such mode it falls back to a small size without a word.
    /// So the rate must be one the screen offers at the size the game will ask for.
    /// </summary>
    private static int RefreshRate(GameState state, IniEditor ini, ScreenSize? wide, ScreenSize? beforeWide, List<string> notes)
    {
        // The size the game will have after this install: the widescreen size; or, when widescreen
        // is being switched off, the size it had before widescreen; or what the ini says now.
        var size = wide ?? beforeWide ?? ScreenSize.Parse($"{ini.Get(GraphicsSection, "Width")}x{ini.Get(GraphicsSection, "Height")}");
        var rates = size is null ? [] : state.Display.RatesFor(size.Width, size.Height);
        if (rates.Count == 0 || rates.Contains(DesignedRate))
        {
            return DesignedRate;
        }

        var nearest = rates.OrderBy(r => Math.Abs(r - DesignedRate)).ThenBy(r => r).First();
        notes.Add($"This screen offers {size} only at {string.Join(", ", rates)} Hz, not at {DesignedRate}. The refresh rate is set to {nearest}; above {DesignedRate} the game can misbehave (it was made for {DesignedRate}).");
        return nearest;
    }

    /// <summary>
    /// Takes each old compatibility mode off the exe's per-user flags, one recorded change per word, so uninstall puts
    /// back exactly what was there (M5e A2). Changes of an earlier install whose word is still gone are kept as they
    /// were. Returns the value the flags will have afterwards. The machine-wide value is never written: a note only.
    /// </summary>
    private string? RemoveCompatibilityModes(GameState state, string game, Journal? existing, List<JournalOp> ops, List<string> text, List<string> notes)
    {
        var current = state.CompatibilityFlags;
        var forAll = Doctor.CompatibilityLayers.Tokens(Doctor.CompatibilityLayers.ForAllUsers(registry, profiles, state), GameFiles.IsCompatibilityMode);
        if (forAll.Count > 0)
        {
            notes.Add($"An old compatibility mode is set on {profiles.Profile.ExeName} for all users of this PC ({string.Join(", ", forAll)}). Relight never changes machine-wide settings: turn it off under Properties > Compatibility > Change settings for all users (this needs an administrator), or the game may show black screens.");
        }

        if (registry.IsSimulated)
        {
            return current;
        }

        var name = reader.InGame(game, profiles.Profile.ExeName);
        foreach (var earlier in existing?.Ops.Where(o => o.Kind == OpKind.RegistryTokenRemoved && !StateReader.HasToken(current, o.Key!)) ?? [])
        {
            ops.Add(earlier);
            text.Add(TakeOff(earlier.Key!));
        }

        // Each word once, whatever its letters: Windows reads "winxpsp3" as WINXPSP3, and a hand edit can leave a word
        // twice. One change takes every copy off, so the record holds nothing it would not believe (final M5e F1).
        foreach (var word in Doctor.CompatibilityLayers.Tokens(current, GameFiles.IsCompatibilityMode).Distinct(StringComparer.OrdinalIgnoreCase).ToList())
        {
            if (!StateReader.HasToken(current, word))
            {
                continue;
            }

            var rest = current!.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(t => !string.Equals(t, word, StringComparison.OrdinalIgnoreCase)).ToList();
            var after = rest.All(t => t == "~") ? string.Empty : string.Join(' ', rest);
            ops.Add(new JournalOp(OpKind.RegistryTokenRemoved, name, current, after, null, word));
            text.Add(TakeOff(word));
            current = after.Length == 0 ? null : after;
        }

        return current;
        string TakeOff(string word) => $"Take the old compatibility mode {word} off {profiles.Profile.ExeName} (per user; uninstall puts it back)";
    }

    private void AddCompatibilityFlag(GameState state, string game, Journal? existing, List<JournalOp> ops, List<string> text, List<string> notes)
    {
        var current = RemoveCompatibilityModes(state, game, existing, ops, text, notes);
        if (registry.IsSimulated)
        {
            notes.Add("Not on Windows: the high-DPI compatibility flag is skipped.");
            return;
        }

        var name = reader.InGame(game, profiles.Profile.ExeName);
        var earlier = existing?.Ops.FirstOrDefault(o => o.Kind == OpKind.RegistryToken);
        // Windows offers three DPI overrides and they exclude each other. One the user chose
        // themselves is theirs: adding ours next to it would leave the value contradicting itself.
        var own = (current ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(t => t.Equals("DPIUNAWARE", StringComparison.OrdinalIgnoreCase) || t.Equals("GDIDPISCALING", StringComparison.OrdinalIgnoreCase));
        // Also after an install of ours: a choice made later in the exe's properties replaced our word (H-C35).
        if (own is not null && !StateReader.HasToken(current, GameFiles.DpiToken))
        {
            notes.Add($"Windows already has a high-DPI setting of yours for {profiles.Profile.ExeName} ({own}); it is left as it is. If the game looks zoomed or blurred, choose 'Application' under Properties > Compatibility > Change high DPI settings.");
            return;
        }

        var before = earlier is not null ? earlier.Before : current;
        var after = StateReader.HasToken(current, GameFiles.DpiToken) ? current! : string.IsNullOrWhiteSpace(current) ? "~ " + GameFiles.DpiToken : current.TrimEnd() + " " + GameFiles.DpiToken;
        ops.Add(new JournalOp(OpKind.RegistryToken, name, before, after, null, GameFiles.DpiToken));
        text.Add($"Add the per-user compatibility flag {GameFiles.DpiToken} for {profiles.Profile.ExeName}");
    }
}
