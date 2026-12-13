using System.IO.Abstractions;
using Relight.Core.Games;
using Relight.Core.Ports;

namespace Relight.Core.Changes;

/// <summary>What the user asked of uninstall or restore.</summary>
/// <param name="RestoreSettingsFile">Also put the game's settings file back byte for byte (restore).</param>
/// <param name="Purge">Also remove Relight's data folder for this game: its record and logs.</param>
/// <param name="DeleteSavesBackup">With purge: also delete the copy of the saves made before install.</param>
public sealed record RemovalOptions(bool RestoreSettingsFile, bool Purge = false, bool DeleteSavesBackup = false);

/// <summary>Everything a removal would do, worked out before anything is touched.</summary>
/// <param name="Journal">The record to undo; null when nothing is installed.</param>
/// <param name="Steps">The steps, in order.</param>
/// <param name="Notes">Things the user should know.</param>
/// <param name="Refusals">Why it cannot be done; empty when it can.</param>
/// <param name="Orphan">True when Relight's files were found without a record.</param>
/// <param name="DataOnly">True when nothing is installed but data is left to remove (purge).</param>
/// <param name="GamePath">The game folder.</param>
/// <param name="LeavesNothing">True when, after this, nothing of Relight is left for this game: purge, and no saves copy kept.</param>
public sealed record RemovalPlan(Journal? Journal, IReadOnlyList<PlanStep> Steps, IReadOnlyList<string> Notes, IReadOnlyList<string> Refusals, bool Orphan, bool DataOnly, string? GamePath, bool LeavesNothing = false)
{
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
        var game = state.Location.Path;
        if (!state.Location.Found || game is null)
        {
            refusals.Add(state.Location.Detail + " Point at the game with --game-dir.");
            return new RemovalPlan(null, [], notes, refusals, false, false, game);
        }

        try
        {
            journal = journals.Read(game);
        }
        catch (InvalidDataException)
        {
            refusals.Add($"Relight's record of this install cannot be read. Move {journals.FolderFor(game)} away and run this again: the files can still be removed without it.");
        }

        if (journal is null && refusals.Count == 0)
        {
            journal = engine.ForOrphan(state, toolVersion);
            if (journal is not null)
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

        // A setting that already had Relight's value before install is not Relight's to undo: leave it out.
        var steps = journal is null ? [] : journal.Ops.Reverse()
            .Where(op => op.Kind == OpKind.File || (op.Kind == OpKind.IniKey && op.Before != op.After) || (op.Kind == OpKind.RegistryToken && !StateReader.HasToken(op.Before, op.Key!)))
            .Select(op => new PlanStep(ChangeEngine.DescribeUndo(op), false)).ToList();
        if (journal is not null)
        {
            steps.Add(new PlanStep("Remove the log and settings files that were written while the game ran", false));
            if (options.RestoreSettingsFile)
            {
                steps.Add(new PlanStep($"Put {profiles.Profile.IniName} back exactly as it was before install (settings changed since are lost)", false));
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
                    steps.Add(new PlanStep($"Delete the copy of your saves made before install ({copy})", false));
                }
                else
                {
                    notes.Add($"The copy of your saves made before install is kept: {copy}. Add --delete-saves-backup to remove it too.");
                }
            }

            if (journal is not null || hasData)
            {
                steps.Add(new PlanStep("Remove Relight's own daily logs (relight-*.log in its data folder), unless another game is still set up", false));
                notes.Add("Your saves in the game folder are not touched.");
            }
        }
        else if (journal is not null)
        {
            foreach (var copy in saves.DefaultIfEmpty(journal.SavesBackup).Where(c => c is not null).Distinct())
            {
                notes.Add($"Your saves in the game folder are not touched. The copy made before install stays at {copy}");
            }

            notes.Add("Relight's own logs stay in its data folder. 'relight uninstall --purge' removes them as well.");
        }

        return new RemovalPlan(journal, steps, notes, refusals, orphan, dataOnly, game, options.Purge && (options.DeleteSavesBackup || saves.Count == 0));
    }

    /// <summary>The copies of the saves folder kept for a game, oldest first.</summary>
    public IReadOnlyList<string> SavesBackups(string gamePath)
    {
        var backups = files.Path.GetDirectoryName(journals.BackupPath(gamePath, "x"))!;
        return files.Directory.Exists(backups) ? [.. files.Directory.EnumerateDirectories(backups, "saves-*").Order(StringComparer.Ordinal)] : [];
    }
}
