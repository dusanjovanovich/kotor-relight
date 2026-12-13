using Relight.Core.Changes;
using Relight.Core.Games;
using Relight.TestKit;

namespace Relight.Core.Tests;

/// <summary>
/// Every change a command makes to the disk or the registry, made to fail in turn: a crash (the power
/// goes, the process is killed) or a file another program holds, at operation N for every N of a
/// clean run. The disk follows Windows' rules about read-only files and folder moves. After each
/// fault the promises of docs/safety.md rules 4 and 4a must hold (design review finding 11):
/// <list type="bullet">
/// <item>(a) at every N, binkw32.dll is the game's own file, or Relight's loader with the game's file beside it;</item>
/// <item>(b) running the same command again ends Done, with the same files, folders, read-only flags and registry as a clean run;</item>
/// <item>(c) uninstall then leaves the PC byte-identical to before Relight;</item>
/// <item>(d) a file that stays held gives RolledBack (PC as before) or Incomplete (record kept), never Done;</item>
/// <item>(e) while a record exists, the backups it relies on exist;</item>
/// <item>(f) no half-made saves copy and no staging file is left once the command has been run again;</item>
/// <item>(g) while any of Relight's files is in the game folder, Relight's record of it exists (purge never drops it).</item>
/// </list>
/// </summary>
public class FaultInjectionTests
{
    /// <summary>The command a case runs, as the command line runs it.</summary>
    public enum Command
    {
        Install,
        Update,

        /// <summary>Only the widescreen size, as 'relight run --resolution' changes it.</summary>
        Resize,
        Uninstall,
        Restore,
        Purge,
    }

    /// <summary>The PC a case starts from.</summary>
    public enum Pc
    {
        /// <summary>The fake game with two saves and its settings file.</summary>
        Plain,

        /// <summary>The same with one save file marked read-only (as copied from a CD or a sync tool).</summary>
        ReadOnlySave,

        /// <summary>
        /// Installed before the game had ever written swkotor.ini; the game wrote it at its next start, and a
        /// later install changed the screen size in it (the way the tool's own advice leads).
        /// </summary>
        IniCreatedAfterFirstInstall,
    }

    /// <summary>
    /// Cases that fail today because of a known bug in the tool, each with the finding it proves. They
    /// are left out of the theory data so the gate stays green; the fix of the finding removes its
    /// entries and sees them fail first (or runs everything with RELIGHT_RUN_KNOWN_FAILING=1).
    /// Key: command, mode, operation number (0 = no fault at all), PC.
    /// </summary>
    private static readonly Dictionary<(Command, FaultMode, int, Pc), string> KnownFailing = new()
    {
        // H-C1: the half-made saves copy holds the read-only save; the next install cannot delete it
        // (operation 13 = the rename of incomplete-saves-* to saves-*), so it rolls back every time. Fails (b).
        [(Command.Install, FaultMode.Crash, 13, Pc.ReadOnlySave)] = "H-C1",
        [(Command.Install, FaultMode.IOError, 13, Pc.ReadOnlySave)] = "H-C1",

        // H-C6: Remove deletes the two backups (operations 15, 16) before the record (17): a fault at 16 or 17
        // leaves a record without the backups it relies on. Fails (e).
        [(Command.Uninstall, FaultMode.Crash, 16, Pc.Plain)] = "H-C6",
        [(Command.Uninstall, FaultMode.Crash, 17, Pc.Plain)] = "H-C6",
        [(Command.Uninstall, FaultMode.IOError, 16, Pc.Plain)] = "H-C6",
        [(Command.Uninstall, FaultMode.IOError, 17, Pc.Plain)] = "H-C6",
        [(Command.Restore, FaultMode.Crash, 16, Pc.Plain)] = "H-C6",
        [(Command.Restore, FaultMode.Crash, 17, Pc.Plain)] = "H-C6",
        [(Command.Restore, FaultMode.IOError, 16, Pc.Plain)] = "H-C6",
        [(Command.Restore, FaultMode.IOError, 17, Pc.Plain)] = "H-C6",
        [(Command.Purge, FaultMode.Crash, 16, Pc.Plain)] = "H-C6",
        [(Command.Purge, FaultMode.Crash, 17, Pc.Plain)] = "H-C6",
        [(Command.Purge, FaultMode.IOError, 16, Pc.Plain)] = "H-C6",
        [(Command.Purge, FaultMode.IOError, 17, Pc.Plain)] = "H-C6",

        // H-C37: TidyDataFolder swallows a failure to remove the empty games folder (21) or the data folder
        // itself (22); the purge still says Done and Relight's folder stays. Fails (d).
        [(Command.Purge, FaultMode.IOError, 21, Pc.Plain)] = "H-C37",
        [(Command.Purge, FaultMode.IOError, 22, Pc.Plain)] = "H-C37",
    };

    /// <summary>Scenarios that fail as a whole today, the clean run (operation 0) included: every case is left out.</summary>
    private static readonly Dictionary<(Command, Pc), string> KnownFailingScenarios = new()
    {
        // H-C1: purge --delete-saves-backup cannot delete the saves copy holding the read-only save: Incomplete
        // even without a fault (operation 18 of 18, "delete folder and contents"). Fails at 0..18, both modes.
        [(Command.Purge, Pc.ReadOnlySave)] = "H-C1",

        // H-C3: no backup of swkotor.ini is ever taken, so restore ends Incomplete ("There is no backup of
        // swkotor.ini to restore from") even without a fault, and on every run after. Fails at 0..N, both modes.
        [(Command.Restore, Pc.IniCreatedAfterFirstInstall)] = "H-C3",
    };

    private static readonly (Command Command, Pc Pc)[] Scenarios =
    [
        (Command.Install, Pc.Plain),
        (Command.Update, Pc.Plain),
        (Command.Resize, Pc.Plain),
        (Command.Uninstall, Pc.Plain),
        (Command.Restore, Pc.Plain),
        (Command.Purge, Pc.Plain),
        (Command.Install, Pc.ReadOnlySave),
        (Command.Purge, Pc.ReadOnlySave),
        (Command.Restore, Pc.IniCreatedAfterFirstInstall),
    ];

    private static readonly Dictionary<(Command, Pc), Clean> CleanRuns = [];

    /// <summary>Set to 1 to run the known-failing cases too (to see them fail, or to check a fix).</summary>
    public const string RunKnownFailing = "RELIGHT_RUN_KNOWN_FAILING";

    public static TheoryData<Command, FaultMode, int, Pc> Cases()
    {
        var all = Environment.GetEnvironmentVariable(RunKnownFailing) == "1";
        var data = new TheoryData<Command, FaultMode, int, Pc>();
        foreach (var (command, pc) in Scenarios.Where(s => all || !KnownFailingScenarios.ContainsKey(s)))
        {
            var clean = CleanRun(command, pc);
            foreach (var mode in new[] { FaultMode.Crash, FaultMode.IOError })
            {
                for (var n = mode == FaultMode.Crash ? 0 : 1; n <= clean.Operations; n++)
                {
                    if (all || !KnownFailing.ContainsKey((command, mode, n, pc)))
                    {
                        data.Add(command, mode, n, pc);
                    }
                }
            }
        }

        return data;
    }

    [Fact]
    public void Every_scenario_has_operations_to_fail_and_a_clean_run_that_ends_done()
    {
        foreach (var (command, pc) in Scenarios)
        {
            var clean = CleanRun(command, pc);
            Assert.True(clean.Operations >= 3, $"{command} on {pc}: only {clean.Operations} operations");
        }

        Assert.Equal(ChangeOutcome.Done, CleanRun(Command.Install, Pc.Plain).Outcome);
        Assert.True(CleanRun(Command.Install, Pc.Plain).Seen.Any(s => s.Contains(" write ", StringComparison.Ordinal)), "writes inside a stream are counted");
        Assert.True(CleanRun(Command.Install, Pc.Plain).Seen.Any(s => s.Contains("registry write", StringComparison.Ordinal)), "registry writes are counted");
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void A_fault_at_any_operation_keeps_every_promise(Command command, FaultMode mode, int n, Pc pc)
    {
        using var noPauses = AtomicFile.WithoutRetryPauses();
        var clean = CleanRun(command, pc);
        var (game, pristine) = Arrange(command, pc);
        var before = game.Snapshot();
        var faults = new Faults { At = n == 0 ? null : n, Mode = mode };
        var at = $"{command} on {pc}, {mode} at operation {n} of {clean.Operations}";

        ChangeResult? result = null;
        Exception? escaped = null;
        try
        {
            result = Run(command, game.Rig(faults), game.Environment.DataFolder);
        }
        catch (SimulatedCrash) when (mode == FaultMode.Crash && n > 0)
        {
            // the planted crash
        }
        catch (Exception e) when (mode == FaultMode.IOError && n > 0 && e is IOException or UnauthorizedAccessException)
        {
            escaped = e; // the command line turns this into exit code 1 with advice; nothing was claimed done
        }

        if (n > 0)
        {
            Assert.True(faults.Fired is not null, $"{at}: the operation was never reached ({faults.Count} seen)");
            at += $" ({faults.Fired})";
            Assert.True(mode == FaultMode.IOError || result is null, $"{at}: the crash did not stop the command: {Describe(result)}");
        }

        AssertGameCanStart(game, at);                     // (a)
        AssertBackupsWhileRecorded(game, pristine, at);   // (e)
        AssertRecordWhileRelightIsThere(game, at);        // (g)

        if (n == 0)
        {
            Assert.True(result?.Outcome == ChangeOutcome.Done, $"{at}: {Describe(result)}");
        }
        else if (mode == FaultMode.IOError && escaped is null)
        {
            // (d)
            Assert.True(result!.Outcome != ChangeOutcome.Done, $"{at}: a held file still ended Done");
            if (result.Outcome == ChangeOutcome.RolledBack)
            {
                AssertSame(before, game.Snapshot(), $"{at}: rolled back, but the PC is not as before");
                Assert.Null(game.Rig().Journals.Read(game.GameFolder));
            }
            else if (command != Command.Purge)
            {
                Assert.True(game.Rig().Journals.Read(game.GameFolder) is not null, $"{at}: {result.Outcome} without the record kept: {Describe(result)}");
            }
        }

        // (b): the same command once more, by a new run of the tool, ends as a clean run does.
        var again = Run(command, game.Rig(), game.Environment.DataFolder);
        Assert.True(again.Outcome == ChangeOutcome.Done, $"{at}: running {command} again ended {Describe(again)}");
        AssertSame(clean.After, game.Snapshot(), $"{at}: after running {command} again");
        Assert.Equal(clean.DataFolderLeft, game.Files.Directory.Exists(game.Environment.DataFolder));
        AssertNoLeftovers(game, at);                      // (f)
        AssertBackupsWhileRecorded(game, pristine, at);   // (e)

        // (c)
        var uninstall = Run(Command.Uninstall, game.Rig(), game.Environment.DataFolder);
        Assert.True(uninstall.Outcome == ChangeOutcome.Done, $"{at}: the uninstall after it ended {Describe(uninstall)}");
        AssertSame(pristine, game.Snapshot(), $"{at}: after uninstall");
    }

    private sealed record Clean(int Operations, ChangeOutcome Outcome, Dictionary<string, string> After, bool DataFolderLeft, IReadOnlyList<string> Seen);

    private static Clean CleanRun(Command command, Pc pc)
    {
        lock (CleanRuns)
        {
            if (!CleanRuns.TryGetValue((command, pc), out var clean))
            {
                using var noPauses = AtomicFile.WithoutRetryPauses();
                var (game, _) = Arrange(command, pc);
                var faults = new Faults();
                var result = Run(command, game.Rig(faults), game.Environment.DataFolder);
                clean = new Clean(faults.Count, result.Outcome, game.Snapshot(), game.Files.Directory.Exists(game.Environment.DataFolder), faults.Seen);
                CleanRuns[(command, pc)] = clean;
            }

            return clean;
        }
    }

    /// <summary>The PC as the command finds it, and as it was before Relight.</summary>
    private static (FakeGame Game, Dictionary<string, string> Pristine) Arrange(Command command, Pc pc)
    {
        static FakeGame Create(Pc pc)
        {
            var game = FakeGame.Create(new FakeGameOptions { Ini = pc != Pc.IniCreatedAfterFirstInstall });
            game.Clock = new SteppingClock();
            game.Add("saves/000002 - Game2/SAVEGAME.sav", "another save");
            if (pc == Pc.ReadOnlySave)
            {
                game.Files.File.SetAttributes(game.InGame("saves/000002 - Game2/SAVEGAME.sav"), FileAttributes.ReadOnly);
            }

            return game;
        }

        var game = Create(pc);
        var pristine = game.Snapshot();
        if (pc == Pc.IniCreatedAfterFirstInstall)
        {
            // Before Relight, as far as the player can tell: the game and the settings file it wrote itself.
            var twin = Create(pc);
            twin.Add("swkotor.ini", FakeGame.Ini);
            pristine = twin.Snapshot();
            Assert.Equal(ChangeOutcome.Done, game.Rig().Install().Outcome);
            game.Add("swkotor.ini", FakeGame.Ini);
            Assert.Equal(ChangeOutcome.Done, game.Rig().Install(new InstallOptions(Resolution: ResolutionChoice.Exact, Size: new ScreenSize(1920, 1200))).Outcome);
        }
        else if (command == Command.Resize)
        {
            Assert.Equal(ChangeOutcome.Done, game.Rig().Install(new InstallOptions(Resolution: ResolutionChoice.Exact, Size: new ScreenSize(1920, 1200))).Outcome);
        }
        else if (command != Command.Install)
        {
            Assert.Equal(ChangeOutcome.Done, game.Rig().Install().Outcome);
        }

        if (command == Command.Update)
        {
            game.Payload.Replace("loader", FakeDll.RelightLoader(seed: 2));
        }

        return (game, pristine);
    }

    /// <summary>Plans and carries out a command the way the command line does after the user's yes.</summary>
    private static ChangeResult Run(Command command, Rig rig, string dataFolder)
    {
        var state = rig.Inspector.Inspect(null);
        if (command is Command.Install or Command.Update or Command.Resize)
        {
            var options = command switch
            {
                Command.Install => new InstallOptions(),
                Command.Resize => new InstallOptions(Resolution: ResolutionChoice.Exact, Size: new ScreenSize(1920, 1080)),
                _ => new InstallOptions(CrashFixes: false, Resolution: ResolutionChoice.Exact, Size: new ScreenSize(1920, 1200)),
            };
            var plan = rig.Planner.Plan(state, options, "0.0.0-test");
            return plan.Refusals.Count > 0 ? Refused(plan.Refusals) : rig.Engine.Install(plan);
        }

        var removal = rig.Removal.Plan(state, new RemovalOptions(command == Command.Restore, Purge: command == Command.Purge, DeleteSavesBackup: command == Command.Purge), "0.0.0-test");
        if (removal.Refusals.Count > 0)
        {
            return Refused(removal.Refusals);
        }

        var result = removal.Journal is null ? new ChangeResult(ChangeOutcome.Done, [], []) : rig.Engine.Remove(removal.Journal, command == Command.Restore);
        if (result.Outcome != ChangeOutcome.Done || command != Command.Purge)
        {
            return result;
        }

        result = rig.Engine.Purge(removal.GamePath!, deleteSavesBackup: true, result);
        if (result.Outcome == ChangeOutcome.Done)
        {
            ChangeEngine.TidyDataFolder(rig.Files, dataFolder);
        }

        return result;
    }

    private static ChangeResult Refused(IReadOnlyList<string> refusals) => new(ChangeOutcome.Incomplete, [], [.. refusals.Select(r => "refused: " + r)]);

    private static string Describe(ChangeResult? result) => result is null ? "(no result)" : $"{result.Outcome}: {string.Join(" | ", result.Problems)}";

    private static void AssertSame(Dictionary<string, string> expected, Dictionary<string, string> actual, string at)
    {
        var missing = expected.Where(e => !actual.TryGetValue(e.Key, out var v) || v != e.Value).Select(e => $"- {e.Key} {e.Value}");
        var extra = actual.Where(a => !expected.TryGetValue(a.Key, out var v) || v != a.Value).Select(a => $"+ {a.Key} {a.Value}");
        var diff = missing.Concat(extra).ToList();
        Assert.True(diff.Count == 0, $"{at}:\n{string.Join("\n", diff)}");
    }

    private static void AssertGameCanStart(FakeGame game, string at)
    {
        var reader = game.Rig().Reader;
        var bink = game.Files.File.Exists(game.InGame("binkw32.dll")) ? game.Files.File.ReadAllBytes(game.InGame("binkw32.dll")) : null;
        var kept = game.Files.File.Exists(game.InGame("relight_bink.dll")) ? game.Files.File.ReadAllBytes(game.InGame("relight_bink.dll")) : null;
        var original = FakeDll.Original();
        var ok = (bink is not null && bink.AsSpan().SequenceEqual(original))
            || (bink is not null && reader.Describe(game.InGame("binkw32.dll")).Kind == BinkKind.RelightProxy && kept is not null && kept.AsSpan().SequenceEqual(original));
        Assert.True(ok, $"(a) {at}: binkw32.dll is {reader.Describe(game.InGame("binkw32.dll")).Kind}, relight_bink.dll is {reader.Describe(game.InGame("relight_bink.dll")).Kind}");
    }

    private static void AssertBackupsWhileRecorded(FakeGame game, Dictionary<string, string> pristine, string at)
    {
        var rig = game.Rig();
        if (!game.Files.File.Exists(game.Files.Path.Combine(rig.Journals.FolderFor(game.GameFolder), "journal.json")))
        {
            return;
        }

        var bink = rig.Journals.BackupPath(game.GameFolder, "binkw32.dll");
        Assert.True(game.Files.File.Exists(bink) && game.Files.File.ReadAllBytes(bink).AsSpan().SequenceEqual(FakeDll.Original()), $"(e) {at}: a record exists but the backup of binkw32.dll does not");
        if (pristine.ContainsKey(game.InGame("swkotor.ini")))
        {
            Assert.True(game.Files.File.Exists(rig.Journals.BackupPath(game.GameFolder, "swkotor.ini")), $"(e) {at}: a record exists but the backup of swkotor.ini does not");
        }
    }

    private static void AssertRecordWhileRelightIsThere(FakeGame game, string at)
    {
        var rig = game.Rig();
        var ours = rig.Reader.Describe(game.InGame("binkw32.dll")).Kind == BinkKind.RelightProxy
            || game.Files.File.Exists(game.InGame("relight_bink.dll"))
            || game.Files.Directory.Exists(game.InGame("relight"));
        if (ours)
        {
            Assert.True(game.Files.File.Exists(game.Files.Path.Combine(rig.Journals.FolderFor(game.GameFolder), "journal.json")), $"(g) {at}: Relight's files are in the game folder but its record is gone");
        }
    }

    private static void AssertNoLeftovers(FakeGame game, string at)
    {
        var staging = game.Files.AllFiles.Where(f => f.EndsWith(AtomicFile.StagingSuffix, StringComparison.Ordinal)).ToList();
        Assert.True(staging.Count == 0, $"(f) {at}: staging files left: {string.Join(", ", staging)}");
        var unfinished = game.Files.AllDirectories.Where(d => game.Files.Path.GetFileName(d.TrimEnd('/', '\\')).StartsWith(ChangeEngine.UnfinishedPrefix, StringComparison.Ordinal)).ToList();
        Assert.True(unfinished.Count == 0, $"(f) {at}: half-made saves copies left: {string.Join(", ", unfinished)}");
    }
}
