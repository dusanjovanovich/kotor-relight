using System.IO.Abstractions;
using Relight.Core.Games;
using Relight.Core.Ports;

namespace Relight.Core.Changes;

/// <summary>What the user asked of uninstall or restore.</summary>
/// <param name="RestoreSettingsFile">Also put the game's settings file back byte for byte (restore).</param>
/// <param name="Purge">Also remove Relight's data folder for this game: its record and logs.</param>
/// <param name="DeleteSavesBackup">With purge: also delete the copy of the saves made before install.</param>
/// <param name="ForgetRecord">Remove Relight's files even though its record cannot be read; the record is set aside, not deleted.</param>
public sealed record RemovalOptions(bool RestoreSettingsFile, bool Purge = false, bool DeleteSavesBackup = false, bool ForgetRecord = false);

/// <summary>Everything a removal would do, worked out before anything is touched.</summary>
/// <param name="Journal">The record to undo; null when nothing is installed.</param>
/// <param name="Steps">The steps, in order.</param>
/// <param name="Notes">Things the user should know.</param>
/// <param name="Refusals">Why it cannot be done; empty when it can.</param>
/// <param name="Orphan">True when Relight's files were found without a record.</param>
/// <param name="DataOnly">True when nothing is installed but data is left to remove (purge).</param>
/// <param name="GamePath">The game folder.</param>
/// <param name="RecordSetAside">True when an unreadable record must be set aside before the removal.</param>
/// <param name="LeavesNothing">True when, after this, nothing of Relight is left for this game: purge, and no saves copy kept.</param>
public sealed record RemovalPlan(Journal? Journal, IReadOnlyList<PlanStep> Steps, IReadOnlyList<string> Notes, IReadOnlyList<string> Refusals, bool Orphan, bool DataOnly, string? GamePath, bool LeavesNothing = false, bool RecordSetAside = false)
{
    /// <summary>With purge: what of Relight's stays for this game ("the copy of your saves", "the record set aside").</summary>
    public IReadOnlyList<string> Kept { get; init; } = [];

    /// <summary>True when there is nothing installed and nothing to clean up.</summary>
    public bool NothingToDo => Journal is null && !DataOnly && Refusals.Count == 0;
}

/// <summary>
/// Works out what uninstall and restore will do. Like <see cref="InstallPlanner"/>, it only reads.
/// </summary>
public sealed class RemovalPlanner(IFileSystem files, JournalStore journals, ChangeEngine engine, IGameProfileProvider profiles)
{
    /// <summary>The plan for removing Relight from the game in <paramref name="state"/>.</summary>
    public RemovalPlan Plan(GameState state, RemovalOptions options, string toolVersion)
    {
        var refusals = new List<string>();
        var notes = new List<string>();
        Journal? journal = null;
        var orphan = false;
        var recordSetAside = false;
        var game = state.Location.Path;
        if (state.Elevated)
        {
            // Its data folder may be another profile's: the record would not be found, and nothing would be
            // put back that the install changed (M5e A1).
            return new RemovalPlan(null, [], notes, [GameFiles.ElevatedRefusal], false, false, game);
        }

        if (!state.Location.Found || game is null)
        {
            refusals.Add(state.Location.Detail + " Point at the game with --game-dir.");
            return new RemovalPlan(null, [], notes, refusals, false, false, game);
        }

        if (state.Location.Ambiguous)
        {
            // Never guess which of two copies of the game to take Relight out of.
            refusals.Add("The game is in more than one Steam library. Say which one with --game-dir <folder>.");
            return new RemovalPlan(null, [], notes, refusals, false, false, game);
        }

        // A junction where Relight's own folder should be would send its deletes somewhere else (M5e A3).
        var links = new[] { files.Path.Combine(game, GameFiles.Folder) }.Concat(journals.DeletedIn(game)).Where(f => AtomicFile.IsLink(files, f)).ToList();
        if (links.Count > 0)
        {
            return new RemovalPlan(null, [], notes, [.. links.Select(GameFiles.LinkRefusal)], false, false, game);
        }

        try
        {
            journal = journals.Read(game);
        }
        catch (InvalidDataException e) when (JournalStore.IsNewer(e) && !options.ForgetRecord)
        {
            refusals.Add("This game was set up by a newer Relight. Use that version to remove it. (As a last resort, 'relight uninstall --forget-record' removes the files this version recognises.)");
        }
        catch (InvalidDataException) when (!options.ForgetRecord)
        {
            refusals.Add("Relight's record of this install cannot be read. Run 'relight uninstall --forget-record': it removes Relight's files by recognising them and sets the record aside. Settings changed at install cannot be put back that way; the copy of your saves is kept.");
        }
        catch (InvalidDataException)
        {
            recordSetAside = true;
        }

        if (journal is null && refusals.Count == 0)
        {
            journal = engine.ForOrphan(state, toolVersion, recordSetAside);
            if (recordSetAside)
            {
                notes.Add($"Relight's record cannot be read. It will be set aside in {journals.FolderFor(game)} and the files removed by recognising them; settings changed at install cannot be put back from here.");
                if (options.RestoreSettingsFile)
                {
                    refusals.Add("Without a readable record the settings file cannot be restored. Use 'relight uninstall --forget-record'.");
                }
            }

            if (journal is not null && recordSetAside)
            {
                orphan = true;
                var undone = engine.StrandedFlagsToUndo(game);
                foreach (var flag in undone)
                {
                    notes.Add($"The per-user compatibility flag {flag.Key} that the record names for {flag.Target} holds exactly what the install left there, so it is taken off.");
                }

                foreach (var left in journals.StrandedFlags(game).Where(o => !undone.Any(u => u.Target == o.Target && u.Key == o.Key)))
                {
                    if (left.Kind == OpKind.RegistryToken && engine.FlagHolds(left.Target, left.Key!))
                    {
                        notes.Add($"The per-user compatibility flag {left.Key} that the record names for {left.Target} is left as it is: that value no longer holds exactly what the install left, so it may be someone's own now. Remove it in the Registry Editor (HKEY_CURRENT_USER\\{GameFiles.LayersKey}) if you no longer want it.");
                    }
                    else if (left.Kind == OpKind.RegistryTokenRemoved)
                    {
                        notes.Add($"The compatibility mode {left.Key} that the install took off for {left.Target} is not put back without a readable record. Set it again in the exe's Properties > Compatibility if you want it.");
                    }
                }
            }
            else if (journal is not null && options.RestoreSettingsFile)
            {
                // No record, and with it no backup: nothing to restore the settings file from. Refused, as restore
                // is for a record set aside; it used to go ahead, promise the file back and leave it (M6 end-to-end bug 5).
                orphan = true;
                refusals.Add($"No record of this install was found, so the settings file cannot be restored: what it held before Relight is not known. 'relight uninstall' removes Relight's files and puts the game's own video library back; the size install set in {profiles.Profile.IniName} stays (set another in the game's options).");
            }
            else if (journal is not null)
            {
                orphan = true;
                notes.Add("No record of this install was found. The files will be removed; settings changed at install cannot be put back from here.");
            }
        }

        if (state.GameRunning && (journal is not null || options.Purge))
        {
            refusals.Add("The game is running. Close it first.");
        }

        if (journal is { Schema: > Journal.CurrentSchema })
        {
            refusals.Add("This game was set up by a newer Relight. Use that version to remove it.");
        }

        if (journal is not null && options.RestoreSettingsFile && engine.SettingsBackupProblem(journal) is { } untrusted)
        {
            refusals.Add(untrusted);
        }

        // A setting that already had Relight's value before install is not Relight's to undo: leave it out.
        // With restore the whole settings file comes back instead.
        // A plain uninstall puts the settings file back whole when nothing but Relight's values changed in it: the
        // plan then shows that one step in the place the engine does it (ChangeEngine.UndoOrder, the one rule both use).
        var whole = journal is not null && !options.RestoreSettingsFile && refusals.Count == 0 && engine.SettingsGoBackWhole(journal);
        var steps = new List<PlanStep>();
        foreach (var (op, settingsSlot) in journal is null ? [] : ChangeEngine.UndoOrder(journal))
        {
            if (settingsSlot && whole)
            {
                steps.Add(new PlanStep(ChangeEngine.SettingsBackWhole(profiles.Profile.IniName), false));
            }

            var settingsElsewhere = op.Kind == OpKind.IniKey && (whole || options.RestoreSettingsFile);
            var flagsUnknown = engine.LeavesFlagsAlone(journal!, op);
            if (!settingsElsewhere && !flagsUnknown && ChangeEngine.Undoable(op))
            {
                steps.Add(new PlanStep(ChangeEngine.DescribeUndo(op), false));
            }
        }

        var leftAlone = journal is null ? [] : journal.Ops.Where(o => engine.LeavesFlagsAlone(journal, o)).Select(o => o.Target).ToList();
        if (leftAlone.Count > 0)
        {
            // Rule 1: a value Relight cannot read is never deleted or rewritten, so what install changed in it stays.
            // Judged per change from the value it names, as undo judges it (H-C36: not the exe's current path).
            notes.Add($"{GameFiles.FlagsOfOtherKind(profiles.Profile.ExeName)} Uninstall leaves that value as it is, with what install changed in it. {GameFiles.FlagsOfOtherKindAdvice(profiles.Profile.ExeName)}{GameFiles.FlagsNamedElsewhere(leftAlone, files.Path.Combine(game, profiles.Profile.ExeName))}");
        }

        if (journal is not null)
        {
            steps.Add(new PlanStep(options.Purge
                ? "Remove the log and settings files that were written while the game ran"
                : $"Keep the game's logs of its last starts in Relight's data folder ({journals.KeptLogsFolder(game)}; the newest {GameFiles.KeptLogSets} sets stay, older ones are deleted), and remove them and the other files that were written while the game ran", false));
            if (options.RestoreSettingsFile)
            {
                steps.Add(new PlanStep($"Put {profiles.Profile.IniName} back as it was before Relight changed it (settings changed since are lost)", false));
            }
        }

        var folder = journals.FolderFor(game);
        var saves = SavesBackups(game);
        var dataOnly = false;
        if (options.Purge)
        {
            var hasData = files.Directory.Exists(folder);
            dataOnly = journal is null && hasData && refusals.Count == 0;
            if (journal is not null || hasData)
            {
                steps.Add(new PlanStep($"Remove Relight's record and logs for this game ({folder})", false));
            }

            foreach (var copy in saves)
            {
                if (options.DeleteSavesBackup)
                {
                    steps.Add(new PlanStep($"Delete the copy of your saves that Relight made ({copy})", false));
                }
                else
                {
                    notes.Add($"The copy of your saves that Relight made is kept: {copy}. Add --delete-saves-backup to remove it too.");
                }
            }

            if (journal is not null || hasData)
            {
                steps.Add(new PlanStep("Remove Relight's own daily logs and crash files (relight-*.log, crash-*.txt in its data folder), unless another game is still set up", false));
                notes.Add("Your saves in the game folder are not touched.");
            }
        }
        else if (journal is not null)
        {
            foreach (var copy in saves.DefaultIfEmpty(journal.SavesBackup).Where(c => c is not null).Distinct())
            {
                notes.Add($"Your saves in the game folder are not touched. The copy Relight made stays at {copy}");
            }

            notes.Add("Relight's own logs, and the game's logs it keeps, stay in its data folder. 'relight uninstall --purge' removes them as well.");
        }

        // A record set aside by --forget-record is never deleted, not even by purge (rule 4a, H-C21).
        var asides = files.Directory.Exists(folder) ? files.Directory.EnumerateFiles(folder, ChangeEngine.SetAsidePattern).ToList() : [];
        List<string> kept = [];
        if (options.Purge)
        {
            if (saves.Count > 0 && !options.DeleteSavesBackup)
            {
                kept.Add("the copy of your saves");
            }

            if (asides.Count > 0 || recordSetAside)
            {
                kept.Add("the record set aside");
                notes.Add($"A record set aside by --forget-record is kept: Relight never deletes one. It is in {folder}; delete it yourself once you no longer need it.");
            }
        }

        return new RemovalPlan(journal, steps, notes, refusals, orphan, dataOnly, game, options.Purge && kept.Count == 0, recordSetAside) { Kept = kept };
    }

    /// <summary>The copies of the saves folder kept for a game, oldest first.</summary>
    public IReadOnlyList<string> SavesBackups(string gamePath)
    {
        var backups = journals.BackupsFolder(gamePath);
        return files.Directory.Exists(backups) ? [.. files.Directory.EnumerateDirectories(backups, SavesCopies.Pattern).Order(StringComparer.Ordinal)] : [];
    }
}
