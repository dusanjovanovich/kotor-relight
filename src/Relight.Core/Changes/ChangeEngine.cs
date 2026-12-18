using System.Globalization;
using System.IO.Abstractions;
using Relight.Core.Games;
using Relight.Core.Ports;

namespace Relight.Core.Changes;

/// <summary>How a change ended.</summary>
public enum ChangeOutcome
{
    /// <summary>Everything was done.</summary>
    Done,

    /// <summary>The install failed and every change it had made was undone.</summary>
    RolledBack,

    /// <summary>Something could not be put back. The problems say what; the journal is kept so it can be retried.</summary>
    Incomplete,

    /// <summary>Stopped by the user before anything in the game folder was changed.</summary>
    Cancelled,
}

/// <summary>What a change did.</summary>
/// <param name="Outcome">How it ended.</param>
/// <param name="Done">What was done, in words.</param>
/// <param name="Problems">What went wrong or was left alone on purpose.</param>
public sealed record ChangeResult(ChangeOutcome Outcome, IReadOnlyList<string> Done, IReadOnlyList<string> Problems);

/// <summary>
/// Makes and undoes Relight's changes. The rules it keeps:
/// the journal is on disk before the first change; every file is written to a temporary name,
/// checked, and swapped in; the game's video library is replaced last on install and put back first
/// on removal, so at every moment the game can start; undo steps do not depend on each other, and
/// whatever cannot be put back is reported, never guessed at.
/// </summary>
public sealed partial class ChangeEngine(IFileSystem files, IRegistryStore registry, IPayloadStore payload, JournalStore journals, StateReader reader, IGameProfileProvider profiles, TimeProvider clock)
{
    /// <summary>Called after each step with its name. Tests throw from here to imitate a crash or power cut.</summary>
    public Action<string>? Checkpoint { get; set; }

    /// <summary>Told how far the copy of the saves has come (files copied, files in all). May be null.</summary>
    public Action<int, int>? CopyProgress { get; set; }

    /// <summary>
    /// The user's "stop". Observed only while the saves are being copied, which is before anything
    /// in the game folder is touched and the one step that can take long. Once the game folder is
    /// being changed, the change is carried through: stopping half-way would be the worse outcome.
    /// </summary>
    public CancellationToken Cancellation { get; set; }

    /// <summary>How the first problem of an update that failed part-way begins: the command line words its last line by it.</summary>
    public const string UpdateFailed = "The update failed: ";

    /// <summary>Carries out an install plan.</summary>
    public ChangeResult Install(InstallPlan plan)
    {
        var cancellation = Cancellation;
        var journal = plan.Journal ?? throw new InvalidOperationException("A refused plan cannot be applied.");
        var done = new List<string>();
        try
        {
            RemoveUnfinishedCopies(journal.GamePath);
            RemoveStagingLeftovers(journal.GamePath);
            if (plan.Fresh)
            {
                try
                {
                    var (saves, ini) = BackUp(journal, done, cancellation);
                    journal = journal with { SavesBackup = saves, IniBackupSha256 = ini };
                }
                catch (OperationCanceledException)
                {
                    // Nothing in the game folder has been touched yet: take our own copies away again.
                    RemoveUnfinishedCopies(journal.GamePath);
                    AtomicFile.Delete(files, journals.BackupPath(journal.GamePath, GameFiles.Proxy));
                    AtomicFile.Delete(files, journals.BackupPath(journal.GamePath, profiles.Profile.IniName));
                    return new ChangeResult(ChangeOutcome.Cancelled, [], []);
                }
            }

            if (plan.CopySavesAs is not null)
            {
                try
                {
                    CopySaves(journal.GamePath, "-" + plan.CopySavesAs, done, cancellation);
                }
                catch (OperationCanceledException)
                {
                    RemoveUnfinishedCopies(journal.GamePath);
                    return new ChangeResult(ChangeOutcome.Cancelled, [], []);
                }
            }

            if (plan.BackUpSettingsFile)
            {
                // Before the journal that names the first change to the settings file: restore relies on it.
                var name = profiles.Profile.IniName;
                journal = journal with { IniBackupSha256 = AtomicFile.Write(files, journals.BackupPath(journal.GamePath, name), files.File.ReadAllBytes(reader.InGame(journal.GamePath, name))) };
                done.Add($"Backed up {name}");
                Checkpoint?.Invoke("settings backup");
            }

            // Changes of the earlier install that are no longer wanted are undone while the earlier
            // journal still describes them: a crash here leaves a state that journal explains.
            var notUndone = new List<string>();
            foreach (var op in plan.Retired ?? [])
            {
                Undo(journal, op, done, notUndone);
                Checkpoint?.Invoke("retire " + op.Key);
            }

            if (notUndone.Count > 0)
            {
                return new ChangeResult(ChangeOutcome.Incomplete, done, notUndone);
            }

            if (plan.ClearGuard)
            {
                // The crash guard reads relight.log. Moving it aside resets the guard and keeps
                // the evidence for a report; the log kept at the last reset moves one further back (M5f).
                var log = reader.InGame(journal.GamePath, GameFiles.LoaderLog);
                var previous = reader.InGame(journal.GamePath, GameFiles.PreviousLog);
                var older = files.File.Exists(log) && files.File.Exists(previous);
                if (older)
                {
                    // The in-game rotation stays as it is; only the log this move would overwrite goes to the data
                    // folder first (M13 LOG-KEEP), so a third reset no longer loses the oldest evidence.
                    var oldest = reader.InGame(journal.GamePath, GameFiles.PreviousLog2);
                    if (files.File.Exists(oldest))
                    {
                        string? set = null;
                        done.Add(KeepLog(journal.GamePath, GameFiles.PreviousLog2, oldest, ref set));
                        PruneKeptLogs(journal.GamePath, set, done);
                    }

                    AtomicFile.Move(files, previous, oldest);
                }

                if (files.File.Exists(log))
                {
                    AtomicFile.Move(files, log, previous); // the game or a scanner may hold it a moment
                }

                done.Add($"Reset the crash guard (the log of the start that went wrong is kept as {GameFiles.PreviousLog.Replace('/', '\\')}"
                    + (older ? $", the one kept before it as {GameFiles.PreviousLog2.Replace('/', '\\')})" : ")"));
            }

            journal = journal with { Phase = JournalPhase.Installing };
            journals.Write(journal);
            Checkpoint?.Invoke("journal");
            foreach (var op in journal.Ops)
            {
                if (reader.StateOf(journal, op) != OpState.After && Apply(journal, op, plan.Content))
                {
                    done.Add(Describe(op)); // a setting that could not be written is not said to be set (H-C8)
                }

                Checkpoint?.Invoke(op.Target + (op.Key is null ? string.Empty : ":" + op.Key));
            }

            journals.Write(journal with { Phase = JournalPhase.Installed });
            Checkpoint?.Invoke("installed");
            return new ChangeResult(ChangeOutcome.Done, done, []);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            if (!plan.Fresh)
            {
                // An update or repair of an existing install failed part-way. Tearing a working
                // install down for that would be worse than the failure: leave it, and say so. Unless
                // the loader is left without the game's own file beside it (a repair of that file
                // failed): then the game could not start, so the game's own file goes back (H-C2).
                return new ChangeResult(ChangeOutcome.Incomplete, done, [UpdateFailed + e.Message, AfterFailedUpdate(journal)]);
            }

            var undo = Remove(journal, restoreSettingsFile: false);
            var problems = new List<string> { "The install failed: " + e.Message };
            problems.AddRange(undo.Problems);
            if (journal.SavesBackup is { } copy && files.Directory.Exists(copy))
            {
                // A copy of the saves is never deleted unasked, and after the undo no record points at this one:
                // say where it is and what removes it.
                problems.Add($"The copy of your saves made for this install is kept: {copy}. No record points at it now; 'relight uninstall --purge --delete-saves-backup' removes it (each failed try leaves one).");
            }

            return new ChangeResult(undo.Outcome == ChangeOutcome.Done ? ChangeOutcome.RolledBack : ChangeOutcome.Incomplete, [], problems);
        }
    }

    /// <summary>
    /// After a failed update: if binkw32.dll is missing, or Relight's loader without the game's own file
    /// beside it, puts the game's own file back. Returns what the user is told to do next.
    /// </summary>
    private string AfterFailedUpdate(Journal journal)
    {
        var proxy = reader.InGame(journal.GamePath, GameFiles.Proxy);
        var bink = reader.Describe(proxy);
        var kept = reader.Describe(reader.InGame(journal.GamePath, GameFiles.Original));
        var stranded = bink.Kind == BinkKind.Missing
            || (bink.Kind == BinkKind.RelightProxy && !(kept.HasOwnCode() && kept.Sha256 == journal.OriginalBinkSha256));
        if (!stranded)
        {
            return "The earlier install was left in place. Run 'relight install' again to finish, or 'relight uninstall' to remove it.";
        }

        try
        {
            AtomicFile.Write(files, proxy, OriginalBink(journal));
            return $"Relight's loader was left without the game's own {GameFiles.Original}, so the game's own {GameFiles.Proxy} was put back: the game starts, without Relight. Run 'relight uninstall' to remove the rest, or 'relight install' again once the cause is gone.";
        }
        catch (Exception again) when (again is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return $"{GameFiles.Proxy} is Relight's loader without the game's own file beside it, and the game's own could not be put back ({again.Message}). Run 'relight uninstall', or use Steam's \"Verify integrity of game files\".";
        }
    }

    /// <summary>
    /// Undoes a journal, newest change first. With restoreSettingsFile the game's ini is also put back
    /// byte for byte from the backup taken at install. With keepLogs (every removal but a purge) the loader's and the
    /// graphics fix's logs go to Relight's data folder (<see cref="GameFiles.KeptLogsFolder"/>) instead of being deleted.
    /// </summary>
    public ChangeResult Remove(Journal journal, bool restoreSettingsFile, bool keepLogs = false)
    {
        var done = new List<string>();
        var problems = new List<string>();
        if (restoreSettingsFile && SettingsBackupProblem(journal) is { } untrusted)
        {
            return new ChangeResult(ChangeOutcome.Incomplete, done, [untrusted]); // before anything is changed
        }

        var recorded = TryRead(journal.GamePath) is not null;
        if (recorded)
        {
            journals.Write(journal with { Phase = JournalPhase.Removing });
        }

        Checkpoint?.Invoke("removing");
        // The settings file may go back whole (PutSettingsBackWhole). That is decided and done where the first of its
        // values would be undone, never before the loop: the video library is the newest change and goes back FIRST
        // (rule 4), and what is done follows the plan that was shown (M6 end-to-end bug 6).
        var settingsBack = restoreSettingsFile;
        foreach (var (op, settingsSlot) in UndoOrder(journal))
        {
            if (settingsSlot && !restoreSettingsFile)
            {
                settingsBack = PutSettingsBackWhole(journal, done, problems);
            }

            if (op.Kind == OpKind.IniKey && settingsBack)
            {
                continue; // the whole settings file is put back (with restore: at the end, from the backup)
            }

            try
            {
                Undo(journal, op, done, problems);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                problems.Add($"{op.Target}: {e.Message}");
            }

            Checkpoint?.Invoke("undo " + op.Target + (op.Key is null ? string.Empty : ":" + op.Key));
        }

        try
        {
            if (restoreSettingsFile)
            {
                RestoreSettingsFile(journal, done, problems);
            }

            if (problems.Count == 0)
            {
                RemoveRuntimeFiles(journal, done, keepLogs);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            problems.Add(e.Message);
        }

        // Whatever path was taken: Relight's loader must not stay behind without the file it passes
        // every call on to. If it is still there, say so and say what puts the game right.
        if (problems.Count == 0 && reader.Describe(reader.InGame(journal.GamePath, GameFiles.Proxy)).Kind == BinkKind.RelightProxy)
        {
            problems.Add($"{GameFiles.Proxy} is still Relight's loader, and no copy of the game's own file was found to put back. Use Steam's \"Verify integrity of game files\" (it restores that one file), then run this again.");
        }

        if (problems.Count > 0)
        {
            return new ChangeResult(ChangeOutcome.Incomplete, done, problems);
        }

        // Only now, with everything back, do the record and the two file backups go, the record first: a
        // record never stays without the backups it relies on (H-C6). Leftover backups without a record
        // harm nothing; the next install replaces them and purge removes them. Saves stay.
        journals.Delete(journal.GamePath);
        if (!AtomicFile.IsLink(files, journals.BackupsFolder(journal.GamePath)))
        {
            // Never through a junction: what it points to is not Relight's (the planners refuse one; audit M1).
            AtomicFile.Delete(files, journals.BackupPath(journal.GamePath, GameFiles.Proxy));
            AtomicFile.Delete(files, journals.BackupPath(journal.GamePath, profiles.Profile.IniName));
        }

        Checkpoint?.Invoke("removed");
        return new ChangeResult(ChangeOutcome.Done, done, []);
    }

    /// <summary>The names of records set aside by --forget-record (journal.set-aside-time.json).</summary>
    public const string SetAsidePattern = "journal.set-aside-*.json";

    /// <summary>
    /// Removes Relight's data for one game: the record, the two file backups and anything else in
    /// its folder. The copies of the saves are kept unless <paramref name="deleteSavesBackup"/> is set.
    /// Call it only after a removal has finished, or when nothing is installed.
    /// </summary>
    public ChangeResult Purge(string gamePath, bool deleteSavesBackup, ChangeResult? before = null)
    {
        var done = new List<string>(before?.Done ?? []);
        var problems = new List<string>();
        var folder = journals.FolderFor(gamePath);
        var backups = journals.BackupsFolder(gamePath);
        try
        {
            if (TryRead(gamePath) is not null)
            {
                return new ChangeResult(ChangeOutcome.Incomplete, done, ["Relight is still installed in this game; its record was kept."]);
            }

            if (files.Directory.Exists(folder))
            {
                foreach (var entry in files.Directory.EnumerateFileSystemEntries(folder).ToList())
                {
                    if ((string.Equals(entry, backups, StringComparison.OrdinalIgnoreCase) && !AtomicFile.IsLink(files, backups))
                        || System.IO.Enumeration.FileSystemName.MatchesSimpleExpression(SetAsidePattern, files.Path.GetFileName(entry)))
                    {
                        continue; // the backups below; a record set aside is never deleted (rule 4a, H-C21)
                    }

                    DeleteEntry(entry); // a linked backups folder goes as a link, never looked into (audit M1)
                }

                if (files.Directory.Exists(backups))
                {
                    foreach (var entry in files.Directory.EnumerateFileSystemEntries(backups).ToList())
                    {
                        var saves = files.Directory.Exists(entry) && SavesCopies.IsCopy(files.Path.GetFileName(entry));
                        if (saves && !deleteSavesBackup)
                        {
                            continue;
                        }

                        DeleteEntry(entry);
                        if (saves)
                        {
                            done.Add($"Deleted the copy of your saves that Relight made ({entry})");
                        }
                    }
                }

                foreach (var empty in new[] { backups, folder })
                {
                    if (files.Directory.Exists(empty) && !files.Directory.EnumerateFileSystemEntries(empty).Any())
                    {
                        AtomicFile.DeleteEmptyFolder(files, empty);
                    }
                }

                done.Add(!files.Directory.Exists(folder) ? "Removed Relight's data folder for this game"
                    : files.Directory.Exists(backups) ? $"Removed Relight's record and logs for this game; the copy of your saves stays in {backups}"
                    : $"Removed Relight's record and logs for this game; the record set aside stays in {folder}");
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            problems.Add(e.Message);
        }

        Checkpoint?.Invoke("purged");
        return new ChangeResult(problems.Count == 0 ? ChangeOutcome.Done : ChangeOutcome.Incomplete, done, problems);
    }

    /// <summary>
    /// After a purge, when no game is on record any more: removes the tool's own daily logs and
    /// crash files (relight-*.log and crash-*.txt in its logs folder, nothing else) and then each of its folders
    /// that is empty; the data folder itself only with <paramref name="removeDataFolder"/> (the command line
    /// runs this under its lock, whose file is in the data folder, and removes that folder after the lock is
    /// let go: <see cref="RemoveEmptyDataFolder"/>). A folder with anything else in it is left exactly as it is.
    /// Returns what could not be removed (empty when all went): a purge that leaves Relight's folder is not done (H-C37).
    /// </summary>
    public static IReadOnlyList<string> TidyDataFolder(IFileSystem files, string dataFolder, bool removeDataFolder = true)
    {
        try
        {
            var games = files.Path.Combine(dataFolder, "games");
            if (files.Directory.Exists(games) && files.Directory.EnumerateFiles(games, "journal.json", SearchOption.AllDirectories).Any())
            {
                return []; // another game is still installed: its record and the logs are needed
            }

            var logs = files.Path.Combine(dataFolder, "logs");
            if (AtomicFile.IsLink(files, logs))
            {
                AtomicFile.DeleteFolder(files, logs); // the link itself, never what it points to (audit M1)
            }
            else if (files.Directory.Exists(logs))
            {
                foreach (var log in files.Directory.EnumerateFiles(logs, "relight-*.log").Concat(files.Directory.EnumerateFiles(logs, "crash-*.txt")).ToList())
                {
                    AtomicFile.Delete(files, log);
                }
            }

            RemoveEmptyFolders(files, games);
            foreach (var folder in new[] { games, logs })
            {
                if (files.Directory.Exists(folder) && !files.Directory.EnumerateFileSystemEntries(folder).Any())
                {
                    AtomicFile.DeleteEmptyFolder(files, folder);
                }
            }

            return removeDataFolder && RemoveEmptyDataFolder(files, dataFolder) is { } problem ? [problem] : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [$"Relight's own logs or folders in {dataFolder} could not all be removed: {e.Message}"];
        }
    }

    /// <summary>
    /// The last step of a purge: removes Relight's data folder if it is empty, or holds nothing but Relight's mark (a
    /// folder named by RELIGHT_HOME, <see cref="GameFiles.DataFolderMarker"/>). Returns why it could not, or null.
    /// </summary>
    public static string? RemoveEmptyDataFolder(IFileSystem files, string dataFolder)
    {
        try
        {
            var marker = files.Path.Combine(dataFolder, GameFiles.DataFolderMarker);
            if (files.Directory.Exists(dataFolder) && files.Directory.EnumerateFileSystemEntries(dataFolder).All(e => string.Equals(e, marker, StringComparison.OrdinalIgnoreCase)))
            {
                AtomicFile.Delete(files, marker);
                AtomicFile.DeleteEmptyFolder(files, dataFolder);
            }

            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return $"Relight's data folder {dataFolder} is empty but could not be removed ({e.Message}). It holds nothing of Relight's any more; delete it by hand if you like.";
        }
    }

    private static void RemoveEmptyFolders(IFileSystem files, string folder)
    {
        if (!files.Directory.Exists(folder) || AtomicFile.IsLink(files, folder))
        {
            return; // a linked games folder is never looked into either (final M5e safety L2)
        }

        foreach (var child in files.Directory.EnumerateDirectories(folder).ToList())
        {
            if (AtomicFile.IsLink(files, child))
            {
                continue; // a junction or link is not Relight's: never looked into (M5e A3)
            }

            RemoveEmptyFolders(files, child);
            if (!files.Directory.EnumerateFileSystemEntries(child).Any())
            {
                AtomicFile.DeleteEmptyFolder(files, child);
            }
        }
    }

    private void DeleteEntry(string path)
    {
        if (files.Directory.Exists(path))
        {
            AtomicFile.DeleteFolder(files, path);
        }
        else
        {
            AtomicFile.Delete(files, path);
        }
    }

    /// <summary>
    /// A journal for files that are in the game folder without a record (the data folder was lost,
    /// or the game folder was moved). It covers only what can be recognised with certainty: files
    /// whose fingerprints are Relight's own. Settings cannot be put back from it.
    /// </summary>
    /// <param name="state">The game as inspected.</param>
    /// <param name="toolVersion">This tool's version.</param>
    /// <param name="recordSetAside">True when an unreadable record is being ignored on purpose.</param>
    public Journal? ForOrphan(GameState state, string toolVersion, bool recordSetAside = false)
    {
        var game = state.Location.Path;
        if (game is null || (state.Relight.Status != RelightStatus.Orphaned && !recordSetAside))
        {
            return null;
        }

        var kept = reader.Describe(reader.InGame(game, GameFiles.Original));
        var ops = new List<JournalOp>();
        // Relight's own folder holds the graphics fix under this name: without a record it is recognised by where
        // it is, as the two text files below are. It may be another build than this one bundles (an older or
        // newer Relight): the fingerprint on disk is recorded (H-C30). A recorded install keeps the rule that
        // a changed fix is reported.
        foreach (var item in payload.Items.Where(i => i.Id == "k1dc"))
        {
            ops.Add(new JournalOp(OpKind.File, GameFiles.Fix, null, reader.Fingerprint(reader.InGame(game, GameFiles.Fix)) ?? item.Sha256));
        }

        foreach (var target in new[] { GameFiles.Config, GameFiles.Licences })
        {
            // Small text files inside Relight's own folder: recognised by where they are.
            ops.Add(new JournalOp(OpKind.File, target, null, reader.Fingerprint(reader.InGame(game, target))));
        }

        // An unreadable record that still parses (a junction deleted since its install, PR #13 note b): the high-DPI flag
        // it names is undone only where the value holds exactly what that install left, so nothing of the player's is
        // taken; any other value, and every mode the install took off, is left, and the plan says so (RemovalPlanner).
        // Its Before is dropped: undo then only deletes the value or takes the word out, and no text of an unbelieved
        // record ever reaches the registry (safety review of M13, part D, finding 2).
        if (recordSetAside)
        {
            ops.AddRange(StrandedFlagsToUndo(game));
        }

        // The game's own video library: the kept copy in the game folder, or failing that the
        // backup taken at install, if that folder still exists.
        var original = kept.HasOwnCode() ? kept : reader.Describe(journals.BackupPath(game, GameFiles.Proxy));
        if (original.HasOwnCode())
        {
            if (kept.HasOwnCode())
            {
                ops.Add(new JournalOp(OpKind.File, GameFiles.Original, null, kept.Sha256));
            }

            if (state.Bink.Kind is BinkKind.RelightProxy or BinkKind.Missing)
            {
                ops.Add(new JournalOp(OpKind.File, GameFiles.Proxy, original.Sha256, state.Bink.Sha256));
            }
        }

        // Without a record there is no telling which run-time files were the player's own: only the
        // loader's logs, inside Relight's own folder, are removed (kept in the data folder), every one of them, so that
        // folder is emptied and goes too (M13 design review, finding 3).
        string[] keep = [.. GameFiles.RuntimeFiles.Where(f => !f.StartsWith(GameFiles.Folder + "/", StringComparison.Ordinal)), "logs"];
        return new Journal(Journal.SchemaFor(ops), toolVersion, game, state.Exe.Sha256 ?? string.Empty, JournalPhase.Installed, original.Sha256 ?? string.Empty, null, keep, ops);
    }

    /// <summary>The high-DPI flags an unreadable record names that hold exactly what its install left, without the record's Before.</summary>
    public IReadOnlyList<JournalOp> StrandedFlagsToUndo(string game) =>
        [.. journals.StrandedFlags(game)
            .Where(o => o.Kind == OpKind.RegistryToken && registry.ReadValue(GameFiles.LayersKey, o.Target) is { Text: { } now } && now == o.After)
            .Select(o => o with { Before = null })];

    /// <summary>Whether the per-user value of this name holds the given word now (plain text only).</summary>
    public bool FlagHolds(string target, string word) => registry.ReadValue(GameFiles.LayersKey, target) is { Text: { } now } && StateReader.HasToken(now, word);

    /// <summary>
    /// The order a removal goes through a record: newest change first. <c>SettingsSlot</c> marks the one place where
    /// the settings file may go back whole (<see cref="SettingsBackWhole"/>): the newest setting of the record,
    /// whether or not that setting alone has anything to undo. The removal plan (<see cref="RemovalPlanner"/>) and
    /// <see cref="Remove"/> both walk this, so the plan shows the step where it is done (M6/RV-UNINST).
    /// </summary>
    public static IEnumerable<(JournalOp Op, bool SettingsSlot)> UndoOrder(Journal journal)
    {
        ArgumentNullException.ThrowIfNull(journal);
        var seen = false;
        foreach (var op in journal.Ops.Reverse())
        {
            var slot = op.Kind == OpKind.IniKey && !seen;
            seen |= slot;
            yield return (op, slot);
        }
    }

    /// <summary>
    /// Whether undo has anything of Relight's to take back for this change: every file, but not a setting or
    /// compatibility flag that already had Relight's value before install. The one rule the removal plan
    /// (<see cref="RemovalPlanner"/>) and <see cref="Undo"/> share; what Undo then finds on the disk decides the rest.
    /// </summary>
    public static bool Undoable(JournalOp op) => op.Kind switch
    {
        OpKind.File => true,
        OpKind.IniKey => op.Before != op.After,
        OpKind.RegistryToken => !StateReader.HasToken(op.Before, op.Key!),
        OpKind.RegistryTokenRemoved => true,
        _ => false,
    };

    /// <summary>
    /// Whether undo leaves this compatibility-flags change alone: its value, under the exe's name the change records, is
    /// of another kind than plain text (rule 1). Decided from that recorded name, never from the exe's current path: a
    /// record made through another name of the folder (H-C36, a junction) names the exe by that name. The removal plan
    /// asks this; <see cref="Undo"/> makes the same test on the same state (its "left as they are" case), so on this
    /// point the plan shows a step exactly when undo does it.
    /// </summary>
    public bool LeavesFlagsAlone(Journal journal, JournalOp op)
    {
        ArgumentNullException.ThrowIfNull(op);
        return op.Kind is OpKind.RegistryToken or OpKind.RegistryTokenRemoved && reader.StateOf(journal, op) == OpState.Other;
    }

    /// <summary>What undoing one change means, in words.</summary>
    public static string DescribeUndo(JournalOp op) => op.Kind switch
    {
        OpKind.File when op.Target == GameFiles.Proxy => $"Put the game's own {GameFiles.Proxy} back (first, in one step)",
        OpKind.File => $"Remove {op.Target.Replace('/', '\\')}",
        OpKind.IniKey => op.Before is null ? $"Remove {op.Key} from {op.Target} (if it is still {op.After})" : $"Set {op.Key} back to {op.Before} in {op.Target} (if it is still {op.After})",
        OpKind.RegistryTokenRemoved when GameFiles.IsWindowsVersionMode(op.Key!) => $"Put the compatibility mode {op.Key} back (unless another Windows version was chosen for the game since)",
        OpKind.RegistryTokenRemoved => $"Put the compatibility mode {op.Key} back",
        _ => $"Remove the compatibility flag {op.Key}",
    };

    private static string Describe(JournalOp op) => op.Kind switch
    {
        OpKind.File when op.Target == GameFiles.Proxy => $"Replaced {GameFiles.Proxy} with Relight's loader",
        OpKind.File => $"Wrote {op.Target.Replace('/', '\\')}",
        OpKind.IniKey => $"Set {op.Key}={op.After} in {op.Target}",
        OpKind.RegistryTokenRemoved => $"Took the old compatibility mode {op.Key} off",
        _ => $"Added the compatibility flag {op.Key}",
    };

    private Journal? TryRead(string gamePath)
    {
        try
        {
            return journals.Read(gamePath);
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>Removes copies of the saves that an interrupted install left half-made.</summary>
    private void RemoveUnfinishedCopies(string gamePath)
    {
        var backups = journals.BackupsFolder(gamePath);
        if (!files.Directory.Exists(backups) || AtomicFile.IsLink(files, backups))
        {
            return; // a junction is not Relight's: never looked into (audit M1)
        }

        foreach (var left in files.Directory.EnumerateDirectories(backups, SavesCopies.UnfinishedPattern).ToList())
        {
            AtomicFile.DeleteFolder(files, left);
        }
    }

    /// <summary>
    /// Removes the temporary files (name + <see cref="AtomicFile.StagingSuffix"/>) that writes of an earlier run left
    /// when they were cut short: in the game folder, Relight's folder there, and Relight's data for this game. This
    /// run has written none yet. The suffix is Relight's own, so nothing else is matched.
    /// </summary>
    private void RemoveStagingLeftovers(string gamePath)
    {
        string[] folders = [gamePath, reader.InGame(gamePath, GameFiles.Folder), journals.FolderFor(gamePath), journals.BackupsFolder(gamePath)];
        foreach (var folder in folders.Where(f => files.Directory.Exists(f) && !AtomicFile.IsLink(files, f)))
        {
            foreach (var left in files.Directory.EnumerateFiles(folder, "*" + AtomicFile.StagingSuffix).ToList())
            {
                AtomicFile.Delete(files, left);
            }
        }
    }

    /// <summary>Copies the video library, the ini file and the saves out of the game folder. Returns where the saves went.</summary>
    private (string? Saves, string? Ini) BackUp(Journal journal, List<string> done, CancellationToken cancellation)
    {
        var game = journal.GamePath;
        var bink = files.File.ReadAllBytes(reader.InGame(game, GameFiles.Proxy));
        if (GameFiles.Fingerprint(bink) != journal.OriginalBinkSha256)
        {
            throw new InvalidDataException($"{GameFiles.Proxy} changed while the plan was on screen.");
        }

        AtomicFile.Write(files, journals.BackupPath(game, GameFiles.Proxy), bink);
        var ini = reader.InGame(game, profiles.Profile.IniName);
        string? iniBackup = null;
        if (files.File.Exists(ini))
        {
            iniBackup = AtomicFile.Write(files, journals.BackupPath(game, profiles.Profile.IniName), files.File.ReadAllBytes(ini));
        }
        else
        {
            // A backup left by an earlier install whose removal was cut short belongs to no record now.
            AtomicFile.Delete(files, journals.BackupPath(game, profiles.Profile.IniName));
        }

        done.Add($"Backed up {GameFiles.Proxy} and {profiles.Profile.IniName}");
        Checkpoint?.Invoke("backups");

        return (CopySaves(game, string.Empty, done, cancellation), iniBackup);
    }

    /// <summary>
    /// Copies the game's saves folder into Relight's data folder as saves-(time)(suffix). The copy
    /// is made under another name and renamed when complete. Returns where it is, or null when
    /// the game has no saves folder.
    /// </summary>
    private string? CopySaves(string game, string suffix, List<string> done, CancellationToken cancellation)
    {
        var saves = reader.InGame(game, "saves");
        if (!files.Directory.Exists(saves))
        {
            return null;
        }

        var stamp = SavesCopies.Stamp(clock.GetUtcNow());
        var target = journals.BackupPath(game, SavesCopies.Name(stamp, 1, suffix));
        for (var n = 2; files.Directory.Exists(target); n++)
        {
            // A finished copy is never replaced (the clock was set back, or two copies came in one second): H-C13.
            target = journals.BackupPath(game, SavesCopies.Name(stamp, n, suffix));
        }

        var all = files.Directory.EnumerateFiles(saves, "*", SearchOption.AllDirectories).ToList();
        CheckRoom(all, target);

        // Copied under another name and renamed when complete: a copy that was cut short can
        // never be mistaken for a backup.
        var unfinished = journals.BackupPath(game, SavesCopies.UnfinishedName(stamp));
        for (var i = 0; i < all.Count; i++)
        {
            cancellation.ThrowIfCancellationRequested();
            var copy = files.Path.Combine(unfinished, files.Path.GetRelativePath(saves, all[i]));
            files.Directory.CreateDirectory(files.Path.GetDirectoryName(copy)!);
            files.File.Copy(all[i], copy, overwrite: true);
            CopyProgress?.Invoke(i + 1, all.Count);
            Checkpoint?.Invoke("saves file");
        }

        if (all.Count == 0)
        {
            files.Directory.CreateDirectory(unfinished);
        }

        files.Directory.Move(unfinished, target);
        done.Add($"Copied your saves to {target}");
        Checkpoint?.Invoke("saves");
        return target;
    }

    /// <summary>Stops before copying when the drive plainly has no room. A drive that cannot be asked is not a reason to stop.</summary>
    private void CheckRoom(List<string> sources, string target)
    {
        long needed = 0;
        long free;
        try
        {
            foreach (var source in sources)
            {
                needed += files.FileInfo.New(source).Length;
            }

            var root = files.Path.GetPathRoot(files.Path.GetFullPath(target));
            if (string.IsNullOrEmpty(root))
            {
                return;
            }

            var drive = files.DriveInfo.New(root);
            if (drive.TotalSize <= 0)
            {
                return; // a drive that does not know its own size cannot be asked about room
            }

            free = drive.AvailableFreeSpace;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return; // a network share or an unusual mount: go on, the copy itself will say if it fails
        }

        const long Margin = 50L * 1024 * 1024;
        if (free < needed + Margin)
        {
            throw new IOException($"There is not enough room for a copy of your saves: {needed / (1024 * 1024)} MB are needed where Relight keeps its data, {free / (1024 * 1024)} MB are free.");
        }
    }

    /// <summary>Makes one change. Returns false when it was skipped on purpose (a settings file that cannot be edited now).</summary>
    private bool Apply(Journal journal, JournalOp op, IReadOnlyDictionary<string, byte[]> content)
    {
        var game = journal.GamePath;
        switch (op.Kind)
        {
            case OpKind.File:
                var bytes = op.Target switch
                {
                    GameFiles.Proxy => payload.Read("loader"),
                    GameFiles.Fix => payload.Read("k1dc"),
                    GameFiles.Original => OriginalBink(journal),
                    _ => content[op.Target],
                };
                if (GameFiles.Fingerprint(bytes) != op.After)
                {
                    throw new InvalidDataException($"{op.Target}: the bytes to install are not the ones in the plan.");
                }

                if (op.Target == GameFiles.Proxy && reader.Fingerprint(reader.InGame(game, GameFiles.Original)) != journal.OriginalBinkSha256)
                {
                    // The loader forwards to the kept original. Without it the game would not start.
                    throw new InvalidDataException($"{GameFiles.Original} is not in place; {GameFiles.Proxy} is left alone.");
                }

                AtomicFile.Write(files, reader.InGame(game, op.Target), bytes);
                return true;

            case OpKind.IniKey:
                var path = reader.InGame(game, op.Target);
                if (!files.File.Exists(path) || files.File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly))
                {
                    return false; // a record carried over from an earlier install; the file cannot be edited now
                }

                var ini = IniEditor.Parse(files.File.ReadAllBytes(path));
                if (ini.Set(op.Section!, op.Key!, op.After!))
                {
                    AtomicFile.Write(files, path, ini.ToBytes());
                }

                return true;

            case OpKind.RegistryToken or OpKind.RegistryTokenRemoved when registry.ReadValue(GameFiles.LayersKey, op.Target).IsOtherKind:
                // Turned into another kind since the plan was made: never written over (rule 1).
                throw new IOException(GameFiles.FlagsOfOtherKind(profiles.Profile.ExeName) + " They were left as they are. " + GameFiles.FlagsOfOtherKindAdvice(profiles.Profile.ExeName));

            case OpKind.RegistryTokenRemoved when op.After!.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(t => t == "~"):
                registry.DeleteValue(GameFiles.LayersKey, op.Target); // nothing of the value is left
                if (registry.ReadString(GameFiles.LayersKey, op.Target) is not null)
                {
                    throw new IOException($"The compatibility mode {op.Key} could not be taken off in the registry.");
                }

                return true;

            default:
                registry.WriteString(GameFiles.LayersKey, op.Target, op.After!);
                if (registry.ReadString(GameFiles.LayersKey, op.Target) != op.After)
                {
                    throw new IOException("The compatibility flag could not be written to the registry.");
                }

                return true;
        }
    }

    /// <summary>The game's own video library: from the game folder if it is still there, else from the kept copy, else from the backup.</summary>
    private byte[] OriginalBink(Journal journal)
    {
        string[] sources =
        [
            reader.InGame(journal.GamePath, GameFiles.Proxy),
            reader.InGame(journal.GamePath, GameFiles.Original),
            journals.BackupPath(journal.GamePath, GameFiles.Proxy),
        ];
        foreach (var source in sources)
        {
            // The recorded fingerprint and a library with its own code: a record that names Relight's loader
            // (or any proxy) as the game's own file is never believed here (H-C20).
            var found = reader.Describe(source);
            if (found.Sha256 == journal.OriginalBinkSha256 && found.HasOwnCode())
            {
                return files.File.ReadAllBytes(source);
            }
        }

        throw new InvalidDataException($"No copy of the game's own {GameFiles.Proxy} with the recorded fingerprint was found.");
    }

    /// <summary>
    /// True when a file is the game's own video library: a library with its own code that is the recorded one,
    /// or a newer version a game update brought. A library that only looks like one is another mod's when
    /// Relight's loader sits in the game folder under another name: a proxy that resolves its calls by hand
    /// (no forwarders) and renamed the loader as the "original" it loads (H-C23).
    /// </summary>
    private bool IsGamesOwn(Journal journal, string path)
    {
        var found = reader.Describe(path);
        if (!found.HasOwnCode())
        {
            return false; // removal judges by shape, as it always did: the export table is status', doctor's and install's (M5c/X3)
        }

        if (found.Sha256 == journal.OriginalBinkSha256)
        {
            return true;
        }

        var full = files.Path.GetFullPath(path);
        return !files.Directory.EnumerateFiles(journal.GamePath, "*.dll")
            .Any(f => !string.Equals(files.Path.GetFullPath(f), full, StringComparison.OrdinalIgnoreCase) && reader.Describe(f).Kind == BinkKind.RelightProxy);
    }

    private void Undo(Journal journal, JournalOp op, List<string> done, List<string> problems)
    {
        var game = journal.GamePath;
        var state = reader.StateOf(journal, op);
        switch (op.Kind)
        {
            case OpKind.File when op.Target == GameFiles.Proxy:
                var proxy = reader.InGame(game, GameFiles.Proxy);
                if (state == OpState.Before)
                {
                    break; // already the game's own file (Steam put it back)
                }

                if (state == OpState.Other && files.File.Exists(proxy) && IsGamesOwn(journal, proxy))
                {
                    // A genuine video library, but not the one recorded: the game was updated and
                    // brought its own new file. That file is the game's; there is nothing to put back.
                    done.Add($"{GameFiles.Proxy} is the game's own file in a newer version: left as it is");
                    break;
                }

                // Anything else that is not a usable library (cut short, emptied by an antivirus) is
                // simply replaced by the game's own file below.
                if (state == OpState.Other && files.File.Exists(proxy) && reader.Describe(proxy).Kind is BinkKind.ForeignProxy or BinkKind.Original or BinkKind.Other)
                {
                    problems.Add($"{GameFiles.Proxy} now belongs to another mod (it is neither Relight's loader nor the game's own file). It was left alone. Remove that mod, or use Steam's \"Verify integrity of game files\", then run this again.");
                    break;
                }

                AtomicFile.Write(files, proxy, OriginalBink(journal));
                done.Add($"Put the game's own {GameFiles.Proxy} back");
                break;

            case OpKind.File:
                var path = reader.InGame(game, op.Target);
                if (!files.File.Exists(path))
                {
                    break;
                }

                if (state == OpState.Other && !reader.IsOurs(journal, op) && op.Target != GameFiles.Config)
                {
                    problems.Add($"{op.Target} was changed after install. It was left in place.");
                    break;
                }

                if (op.Target == GameFiles.Original && !IsGamesOwn(journal, reader.InGame(game, GameFiles.Proxy)))
                {
                    problems.Add($"{GameFiles.Original} was kept, because {GameFiles.Proxy} is not the game's own file yet.");
                    break;
                }

                AtomicFile.Delete(files, path);
                done.Add($"Removed {op.Target.Replace('/', '\\')}");
                break;

            // An earlier install's value still counts as ours only while an update is unfinished.
            // Once the install is complete, a setting that differs from ours is the player's.
            case OpKind.IniKey when (state == OpState.After || (journal.Phase != JournalPhase.Installed && reader.IsOurs(journal, op))) && state != OpState.Before && Undoable(op):
                var iniPath = reader.InGame(game, op.Target);
                if (files.File.GetAttributes(iniPath).HasFlag(FileAttributes.ReadOnly))
                {
                    problems.Add($"{op.Target} is read-only, so {op.Key} was not put back to {op.Before ?? "(not set)"}.");
                    break;
                }

                var ini = IniEditor.Parse(files.File.ReadAllBytes(iniPath));
                _ = op.Before is null ? ini.Remove(op.Section!, op.Key!) : ini.Set(op.Section!, op.Key!, op.Before);
                AtomicFile.Write(files, iniPath, ini.ToBytes());
                done.Add(op.Before is null ? $"Removed {op.Key} from {op.Target}" : $"Set {op.Key} back to {op.Before} in {op.Target}");
                break;

            case OpKind.RegistryToken or OpKind.RegistryTokenRemoved when state == OpState.Other:
                // Another kind of value than plain text: never deleted or rewritten, as Relight cannot tell what it says (rule 1).
                var left = $"Left the compatibility settings for {profiles.Profile.ExeName} as they are: they are stored as another kind of registry value than plain text, so Relight cannot tell what they say";
                if (!done.Contains(left))
                {
                    done.Add(left);
                }

                break;

            case OpKind.RegistryToken when state == OpState.After && Undoable(op):
                var now = registry.ReadString(GameFiles.LayersKey, op.Target) ?? string.Empty;
                var rest = now.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(t => !string.Equals(t, op.Key, StringComparison.OrdinalIgnoreCase)).ToList();
                if (op.Before is null && rest.All(t => t == "~"))
                {
                    registry.DeleteValue(GameFiles.LayersKey, op.Target);
                }
                else if (op.Before is not null && rest.All(t => t == "~") && !op.Before.Contains('~', StringComparison.Ordinal))
                {
                    registry.WriteString(GameFiles.LayersKey, op.Target, op.Before); // it was there, and empty: empty again
                }
                else
                {
                    registry.WriteString(GameFiles.LayersKey, op.Target, string.Join(' ', rest));
                }

                if (StateReader.HasToken(registry.ReadString(GameFiles.LayersKey, op.Target), op.Key!))
                {
                    problems.Add($"The compatibility flag {op.Key} could not be removed from the registry.");
                    break;
                }

                done.Add($"Removed the compatibility flag {op.Key}");
                break;

            case OpKind.RegistryTokenRemoved when state == OpState.After:
                // The value as Relight left it gets back exactly what it was; one changed since keeps its words and
                // gets the mode back where it stood.
                var value = registry.ReadString(GameFiles.LayersKey, op.Target);
                if ((value ?? string.Empty) != op.After && OtherWindowsVersion(journal, value, op) is { } chosen)
                {
                    // Undo never guesses (rule 4): a Windows version chosen since is the player's, and two at once
                    // contradict each other. Not a problem to report: the player's choice is what stays (safety L1).
                    done.Add($"Left the compatibility mode {op.Key} off: {chosen} was chosen for the game since install, and two Windows versions at once contradict each other");
                    break;
                }

                registry.WriteString(GameFiles.LayersKey, op.Target, (value ?? string.Empty) == op.After ? op.Before! : WithWordBack(value, op));
                if (!StateReader.HasToken(registry.ReadString(GameFiles.LayersKey, op.Target), op.Key!))
                {
                    problems.Add($"The compatibility mode {op.Key} could not be put back in the registry.");
                    break;
                }

                done.Add($"Put the compatibility mode {op.Key} back");
                break;

            default:
                break; // a setting someone changed since install is theirs now
        }
    }

    /// <summary>
    /// For a removed Windows-version mode: another Windows-version mode in the value now that this record did not take off
    /// itself (one it did is Relight's to put back, too), or null.
    /// </summary>
    private static string? OtherWindowsVersion(Journal journal, string? value, JournalOp op)
    {
        if (!GameFiles.IsWindowsVersionMode(op.Key!))
        {
            return null;
        }

        // Relight's only at the value it took the mode from: a record can hold steps at two names of the folder (H-C36),
        // two values, and a mode taken off the other one is the player's choice here (safety review M11).
        var ours = journal.Ops.Where(o => o.Kind == OpKind.RegistryTokenRemoved && string.Equals(o.Target, op.Target, StringComparison.OrdinalIgnoreCase)).Select(o => o.Key!).ToList();
        return (value ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault(w => GameFiles.IsWindowsVersionMode(w) && !ours.Contains(w, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>A compatibility-flags value with a removed word put back at the place it had in the value it was taken from.</summary>
    private static string WithWordBack(string? value, JournalOp op)
    {
        var words = (value ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        var was = op.Before!.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (words.Count == 0 && was.FirstOrDefault() == "~")
        {
            words.Add("~");
        }

        words.Insert(Math.Clamp(was.FindIndex(w => string.Equals(w, op.Key, StringComparison.OrdinalIgnoreCase)), 0, words.Count), op.Key!);
        return string.Join(' ', words);
    }

    /// <summary>
    /// For a plain uninstall: when the settings file is exactly the backup with Relight's values set in it (the
    /// game and the player changed nothing else since), the backup goes back whole. That is what undoing each
    /// value would give, byte for byte, including a section or a line end Relight added (H-C38). Returns true when
    /// the file needs no undo of single values any more.
    /// </summary>
    private bool PutSettingsBackWhole(Journal journal, List<string> done, List<string> problems)
    {
        var name = profiles.Profile.IniName;
        try
        {
            if (WholeSettingsBackup(journal) is not var (original, changed))
            {
                return false; // something else changed in it: each value of Relight's is put back on its own
            }

            if (changed)
            {
                AtomicFile.Write(files, reader.InGame(journal.GamePath, name), original);
                done.Add(SettingsBackWhole(name));
            }

            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            problems.Add($"{name}: {e.Message}");
            return true;
        }
    }

    /// <summary>The step of a plain uninstall that puts the settings file back whole, as the plan shows it and the result reports it.</summary>
    public static string SettingsBackWhole(string iniName) => $"Put {iniName} back as it was before Relight changed it (nothing else in it has changed)";

    /// <summary>
    /// True when a plain uninstall will write the settings file back whole (<see cref="SettingsBackWhole"/>) instead of
    /// setting Relight's values back one by one. For the removal plan: it only reads, and a file that cannot be read
    /// is no "whole" (the engine then reports the trouble when it comes to it).
    /// </summary>
    public bool SettingsGoBackWhole(Journal journal)
    {
        ArgumentNullException.ThrowIfNull(journal);
        try
        {
            return WholeSettingsBackup(journal) is (_, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// The backup of the settings file, when the file now is exactly that backup with Relight's values set in it; and
    /// whether the two differ at all. Null when the file must be undone value by value.
    /// </summary>
    private (byte[] Original, bool Changed)? WholeSettingsBackup(Journal journal)
    {
        var name = profiles.Profile.IniName;
        var ini = journal.Ops.Where(o => o.Kind == OpKind.IniKey).ToList();
        var target = reader.InGame(journal.GamePath, name);
        var backup = journals.BackupPath(journal.GamePath, name);
        if (ini.Count == 0 || !files.File.Exists(backup) || !files.File.Exists(target) || SettingsBackupProblem(journal) is not null
            || files.File.GetAttributes(target).HasFlag(FileAttributes.ReadOnly))
        {
            return null;
        }

        var original = files.File.ReadAllBytes(backup);
        var current = files.File.ReadAllBytes(target);
        if (!IniEditor.IsPlainText(original))
        {
            return null;
        }

        var expected = IniEditor.Parse(original);
        foreach (var op in ini)
        {
            expected.Set(op.Section!, op.Key!, op.After!);
        }

        return expected.ToBytes().AsSpan().SequenceEqual(current) ? (original, !current.AsSpan().SequenceEqual(original)) : null;
    }

    /// <summary>
    /// Why the backup of the settings file must not be put back, or null when it may (or there is none, which
    /// <see cref="RestoreSettingsFile"/> handles). Only a backup with the fingerprint the record holds is
    /// Relight's own (H-C17).
    /// </summary>
    public string? SettingsBackupProblem(Journal journal)
    {
        var name = profiles.Profile.IniName;
        var backup = journals.BackupPath(journal.GamePath, name);
        if (!files.File.Exists(backup))
        {
            return null;
        }

        var advice = $"'relight uninstall' takes Relight's settings out of {name} one by one instead.";
        return journal.IniBackupSha256 is null ? $"The record holds no fingerprint of the backup of {name} (an older Relight made it), so the backup cannot be checked and is not put back. {advice}"
            : reader.Fingerprint(backup) != journal.IniBackupSha256 ? $"The backup of {name} is not the one Relight made (it has been changed since), so it is not put back. {advice}"
            : null;
    }

    private void RestoreSettingsFile(Journal journal, List<string> done, List<string> problems)
    {
        var name = profiles.Profile.IniName;
        var backup = journals.BackupPath(journal.GamePath, name);
        if (!files.File.Exists(backup) && !journal.Ops.Any(o => o.Kind == OpKind.IniKey))
        {
            // The game had not written its settings file yet when Relight was installed, so
            // Relight never changed it and there is nothing of ours in it to take back.
            done.Add($"{name} did not exist at install: nothing to put back");
            return;
        }

        if (!files.File.Exists(backup))
        {
            problems.Add($"There is no backup of {name} to restore from.");
            return;
        }

        var target = reader.InGame(journal.GamePath, name);
        var bytes = files.File.ReadAllBytes(backup);
        if (reader.Fingerprint(target) != GameFiles.Fingerprint(bytes))
        {
            // A read-only flag the player set (to stop the game resetting the file) stays set (H-C17).
            var readOnly = files.File.Exists(target) && files.File.GetAttributes(target).HasFlag(FileAttributes.ReadOnly);
            AtomicFile.Write(files, target, bytes);
            if (readOnly)
            {
                files.File.SetAttributes(target, files.File.GetAttributes(target) | FileAttributes.ReadOnly);
            }

            done.Add($"Put {name} back exactly as it was before Relight changed it");
        }
    }

    private void RemoveRuntimeFiles(Journal journal, List<string> done, bool keepLogs)
    {
        var game = journal.GamePath;
        string? set = null;
        foreach (var name in GameFiles.RuntimeFiles.Where(f => !journal.Preexisting.Contains(f)))
        {
            var path = reader.InGame(game, name);
            if (!files.File.Exists(path))
            {
                continue;
            }

            if (keepLogs && GameFiles.KeptLogs.Contains(name))
            {
                done.Add(KeepLog(game, name, path, ref set));
                continue;
            }

            AtomicFile.Delete(files, path);
            done.Add($"Removed {name.Replace('/', '\\')} (written while the game ran)");
        }

        PruneKeptLogs(game, set, done);

        // A temporary file left by a write that was cut short.
        foreach (var op in journal.Ops.Where(o => o.Kind is OpKind.File or OpKind.IniKey))
        {
            AtomicFile.Delete(files, reader.InGame(game, op.Target) + AtomicFile.StagingSuffix);
        }

        foreach (var folder in new[] { GameFiles.Folder, "logs" })
        {
            var path = reader.InGame(game, folder);
            if ((folder == GameFiles.Folder || !journal.Preexisting.Contains(folder)) && files.Directory.Exists(path) && !files.Directory.EnumerateFileSystemEntries(path).Any())
            {
                AtomicFile.DeleteEmptyFolder(files, path);
            }
        }
    }
    /// <summary>The name of one set of kept logs: its UTC time, and -2, -3, ... for a second set in the same second.</summary>
    [System.Text.RegularExpressions.GeneratedRegex(@"^([0-9]{8}-[0-9]{6})(?:-([0-9]{1,9}))?$")]
    private static partial System.Text.RegularExpressions.Regex KeptSetName();

    /// <summary>
    /// Of the given folders, those named as a set of kept logs, oldest first: by time, then "-2" before "-10". What the
    /// prune keeps and what a report takes are chosen by the same order; any other folder is never either's.
    /// </summary>
    internal static List<string> KeptSetsOldestFirst(IFileSystem files, IEnumerable<string> folders) =>
    [
        .. folders
            .Select(d => (Folder: d, Name: KeptSetName().Match(files.Path.GetFileName(d))))
            .Where(s => s.Name.Success)
            .OrderBy(s => s.Name.Groups[1].Value, StringComparer.Ordinal)
            .ThenBy(s => s.Name.Groups[2].Success ? int.Parse(s.Name.Groups[2].Value, CultureInfo.InvariantCulture) : 1)
            .Select(s => s.Folder),
    ];

    /// <summary>
    /// Moves one of the game's logs into a set of kept logs in Relight's data folder (M13 LOG-KEEP, design review finding
    /// 4), then deletes it from the game folder; returns what was done, in words. The copy is written as every file is
    /// (staged, flushed, read back and checked against the bytes read), and only then is the log deleted. A log longer
    /// than <see cref="GameFiles.MaxKeptLogBytes"/> is kept by its end. A log that is a link (a junction or symbolic link)
    /// is deleted as a link and never read: what it points to is not Relight's. When the copy fails, the log is deleted
    /// as before and that is said: keeping is a help, never a reason for a removal to stay unfinished. A delete that
    /// fails throws, as it always did. <paramref name="set"/> is the set folder, made on the first copy.
    /// </summary>
    private string KeepLog(string gamePath, string name, string path, ref string? set)
    {
        var shown = name.Replace('/', '\\');
        if (AtomicFile.IsLink(files, path))
        {
            files.File.Delete(path); // the link itself; its flags may be its target's, so they are left alone
            return $"Removed {shown} (a link to another file: deleted as a link, not kept)";
        }

        string? copy = null;
        string kept;
        try
        {
            var (bytes, size) = ReadEnd(path, GameFiles.MaxKeptLogBytes);
            set ??= NewKeptSet(gamePath);
            copy = files.Path.Combine(set, files.Path.GetFileName(path));
            if (AtomicFile.Write(files, copy, bytes) != GameFiles.Fingerprint(bytes))
            {
                throw new IOException($"{files.Path.GetFileName(path)}: the copy is not what was read.");
            }

            kept = $"Kept {shown} in Relight's data folder ({copy})"
                + (size > bytes.Length ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $": its last {bytes.Length / 1024} KB of {size / 1024} KB") : string.Empty);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ForgetCopy(copy);
            kept = $"Removed {shown} (written while the game ran); it could not be kept in Relight's data folder ({e.Message}), so that log is lost. Check that the drive of Relight's data folder has room and that no antivirus program holds files there; the next uninstall keeps the logs again.";
        }

        // Only a copy that failed leads to the fallback: a delete that fails throws, as it always did, and a copy already
        // made and checked stays (safety review of M13 LOG-KEEP, finding 2).
        AtomicFile.Delete(files, path);
        return kept;
    }

    /// <summary>The end of a file, at most <paramref name="most"/> bytes of it, and its whole length. Read while others may write it.</summary>
    private (byte[] Bytes, long Size) ReadEnd(string path, int most)
    {
        using var stream = files.FileStream.New(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var size = stream.Length;
        var take = (int)Math.Min(size, most);
        stream.Seek(size - take, SeekOrigin.Begin);
        var bytes = new byte[take];
        stream.ReadExactly(bytes);
        return (bytes, size);
    }

    /// <summary>After a copy that failed: its staged file and a copy that was swapped in but not confirmed go; a failure here changes nothing.</summary>
    private void ForgetCopy(string? copy)
    {
        if (copy is null)
        {
            return;
        }

        foreach (var left in new[] { copy + AtomicFile.StagingSuffix, copy })
        {
            try
            {
                AtomicFile.Delete(files, left);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // A leftover in Relight's own data folder harms nothing; the pruning of older sets removes it later.
            }
        }
    }

    /// <summary>A new, empty set folder for kept logs, named by the UTC time; a name already taken (by anything) is never reused.</summary>
    private string NewKeptSet(string gamePath)
    {
        var root = journals.KeptLogsFolder(gamePath);
        var stamp = clock.GetUtcNow().UtcDateTime.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var set = files.Path.Combine(root, stamp);
        for (var n = 2; files.Directory.Exists(set) || files.File.Exists(set); n++)
        {
            set = files.Path.Combine(root, string.Create(CultureInfo.InvariantCulture, $"{stamp}-{n}"));
        }

        files.Directory.CreateDirectory(set);
        return set;
    }

    /// <summary>
    /// After a set of kept logs was made: an empty one (every copy failed) goes, and of the sets only the newest
    /// <see cref="GameFiles.KeptLogSets"/> stay. Only folders named as sets, inside the kept-logs folder, are deleted; a
    /// link among them goes as a link. A failure here is said and changes nothing else.
    /// </summary>
    private void PruneKeptLogs(string gamePath, string? set, List<string> done)
    {
        if (set is null)
        {
            return;
        }

        var root = journals.KeptLogsFolder(gamePath);
        try
        {
            if (files.Directory.Exists(set) && !files.Directory.EnumerateFileSystemEntries(set).Any())
            {
                AtomicFile.DeleteEmptyFolder(files, set);
            }

            if (!files.Directory.Exists(root) || AtomicFile.IsLink(files, root))
            {
                return;
            }

            // The set just made always stays, whatever the names of the others (a clock that was ahead, a folder someone
            // named so): of the others the newest by name stay, a "-10" after a "-2" (safety review of M13, finding 1).
            var made = files.Directory.Exists(set) ? set : null;
            var others = KeptSetsOldestFirst(files, files.Directory.EnumerateDirectories(root).Where(d => !string.Equals(d, made, StringComparison.Ordinal)));
            var stay = GameFiles.KeptLogSets - (made is null ? 0 : 1);
            foreach (var old in others.Take(Math.Max(0, others.Count - stay)))
            {
                AtomicFile.DeleteFolder(files, old);
            }

            if (!files.Directory.EnumerateFileSystemEntries(root).Any())
            {
                AtomicFile.DeleteEmptyFolder(files, root);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            done.Add($"Older logs kept in {root} could not all be removed ({e.Message}); they stay there, and 'relight uninstall --purge' removes them.");
        }
    }
}
