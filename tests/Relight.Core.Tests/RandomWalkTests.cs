using Relight.Core.Changes;
using Relight.Core.Games;
using Relight.TestKit;

namespace Relight.Core.Tests;

/// <summary>
/// Random walks through the commands that change something: install, a change of the setup (install again with
/// other options), uninstall and purge, in any order, on the made-up PCs of <see cref="UndoPropertyTests"/>. After
/// every step the rules of docs/safety.md hold: binkw32.dll is the game's own file or Relight's loader with the
/// game's file beside it (rule 4a); with nothing on record the PC is exactly as it was; with a record, the record
/// reads back and every file, setting and registry value that differs from the start is one it names, in the state
/// it says Relight left. The walks come from fixed seeds, so a failure names its seed and step and can be run again.
/// </summary>
#pragma warning disable CA5394 // Random with a fixed seed is the point here: the walks must be the same on every run. Nothing about security.
public class RandomWalkTests
{
    private const int Steps = 10;

    private static readonly int[] Seeds = [.. Enumerable.Range(1, 30)];

    [Fact]
    public void Any_order_of_install_change_uninstall_and_purge_keeps_the_safety_rules_after_every_step()
    {
        var done = new Dictionary<string, int>();
        foreach (var seed in Seeds)
        {
            Walk(seed, done);
        }

        // Every kind of step really changed something, many times over: the walks are not all refusals and no-ops.
        Assert.All(new[] { "install", "change", "uninstall", "purge" }, step => Assert.True(done.GetValueOrDefault(step) >= Seeds.Length / 2, $"{step} changed something only {done.GetValueOrDefault(step)} times"));
    }

    private static void Walk(int seed, Dictionary<string, int> done)
    {
        var random = new Random(seed);
        var game = UndoPropertyTests.RandomPc(random);
        var start = game.Snapshot();
        for (var step = 1; step <= Steps; step++)
        {
            var rig = game.Rig();
            var state = rig.Inspector.Inspect(null);
            var installed = state.Relight.Status != RelightStatus.NotInstalled;
            var kind = random.Next(3) switch
            {
                0 => installed ? "change" : "install",
                1 => "uninstall",
                _ => "purge",
            };
            var at = $"seed {seed}, step {step} ({kind})";
            var changed = kind switch
            {
                "install" or "change" => Install(game, rig, state, UndoPropertyTests.RandomOptions(random), at),
                _ => Remove(game, rig, state, restore: random.Next(2) == 0, purge: kind == "purge", at),
            };
            done[kind] = done.GetValueOrDefault(kind) + (changed ? 1 : 0);
            AssertSafe(game, start, at);
        }
    }

    /// <summary>An install (or a change of an install) as the command makes it: refused, nothing to do, or done.</summary>
    private static bool Install(FakeGame game, Rig rig, GameState state, InstallOptions options, string at)
    {
        var before = game.Snapshot();
        var plan = rig.Planner.Plan(state, options, "t");
        if (plan.Refusals.Count > 0 || plan.NothingToDo)
        {
            Assert.True(Same(before, game.Snapshot()), $"{at}: a refused or empty plan changed the PC");
            return false;
        }

        var result = rig.Engine.Install(plan);
        Assert.True(result.Outcome == ChangeOutcome.Done, $"{at}: install ended {result.Outcome}: {string.Join(" | ", result.Problems)}");
        return true;
    }

    /// <summary>An uninstall, or an uninstall and purge, as the command makes it. True when something was taken out.</summary>
    private static bool Remove(FakeGame game, Rig rig, GameState state, bool restore, bool purge, string at)
    {
        var plan = rig.Removal.Plan(state, new RemovalOptions(restore, Purge: purge, DeleteSavesBackup: purge), "t");
        Assert.True(plan.Refusals.Count == 0, $"{at}: refused: {string.Join(" | ", plan.Refusals)}");
        var hadData = game.Files.Directory.Exists(game.Environment.DataFolder);
        if (plan.Journal is not null)
        {
            var result = rig.Engine.Remove(plan.Journal, restoreSettingsFile: restore);
            Assert.True(result.Outcome == ChangeOutcome.Done, $"{at}: removal ended {result.Outcome}: {string.Join(" | ", result.Problems)}");
            AssertWayOut(game, at);
        }

        if (purge)
        {
            Assert.Equal(ChangeOutcome.Done, rig.Engine.Purge(plan.GamePath!, deleteSavesBackup: true).Outcome);
            ChangeEngine.TidyDataFolder(game.Files, game.Environment.DataFolder);
            Assert.False(game.Files.Directory.Exists(game.Environment.DataFolder), $"{at}: Relight's data folder is still there after purge");
        }

        return plan.Journal is not null || (purge && hadData);
    }

    /// <summary>Rule 4a after a removal: the game's own binkw32.dll, and nothing of Relight's left beside it.</summary>
    private static void AssertWayOut(FakeGame game, string at)
    {
        Assert.True(game.Files.File.Exists(game.InGame(GameFiles.Proxy)), $"{at}: binkw32.dll is missing after a removal");
        Assert.True(FakeDll.Original().AsSpan().SequenceEqual(game.Files.File.ReadAllBytes(game.InGame(GameFiles.Proxy))), $"{at}: binkw32.dll is not the game's own after a removal");
        Assert.False(game.Files.File.Exists(game.InGame(GameFiles.Original)), $"{at}: relight_bink.dll is still there after a removal");
    }

    private static void AssertSafe(FakeGame game, Dictionary<string, string> start, string at)
    {
        var rig = game.Rig();
        var state = rig.Inspector.Inspect(null);
        var journal = rig.Journals.Read(game.GameFolder);

        // binkw32.dll is never missing, and Relight's loader never stands there without the game's own file beside it.
        var proxy = game.InGame(GameFiles.Proxy);
        Assert.True(game.Files.File.Exists(proxy), $"{at}: binkw32.dll is missing");
        var original = state.Bink.Kind == BinkKind.RelightProxy ? game.InGame(GameFiles.Original) : proxy;
        Assert.True(game.Files.File.Exists(original) && FakeDll.Original().AsSpan().SequenceEqual(game.Files.File.ReadAllBytes(original)), $"{at}: binkw32.dll is {state.Bink.Kind} without the game's own file");

        var now = game.Snapshot();
        if (journal is null)
        {
            Assert.True(state.Relight.Status == RelightStatus.NotInstalled, $"{at}: no record, yet the state is {state.Relight.Status}");
            Assert.True(Same(start, now), $"{at}: nothing is on record, yet the PC differs:\n{Diff(start, now)}");
            return;
        }

        Assert.True(journal.Phase == JournalPhase.Installed, $"{at}: the record is left at {journal.Phase}");
        Assert.True(rig.Journals.Problem(journal) is null, $"{at}: the record would not read back: {rig.Journals.Problem(journal)}");
        Assert.Equal(game.GameFolder, journal.GamePath);
        Assert.True(state.Relight is { Status: RelightStatus.Installed, Problems.Count: 0 }, $"{at}: {state.Relight.Status}: {string.Join(" | ", state.Relight.Problems)}");
        foreach (var key in start.Keys.Union(now.Keys).Where(k => start.GetValueOrDefault(k) != now.GetValueOrDefault(k) && !k.StartsWith("dir:", StringComparison.Ordinal)))
        {
            if (key.StartsWith("registry:", StringComparison.Ordinal))
            {
                var tokens = journal.Ops.Where(o => o.Kind is OpKind.RegistryToken or OpKind.RegistryTokenRemoved && key.EndsWith("|" + o.Target, StringComparison.Ordinal)).ToList();
                Assert.True(tokens.Count > 0, $"{at}: {key} changed and the record does not name it");
                Assert.All(tokens, o => Assert.True(rig.Reader.StateOf(journal, o) == OpState.After, $"{at}: {o.Target} ({o.Key}) is not what the record says Relight left"));
                continue;
            }

            var file = journal.Ops.FirstOrDefault(o => o.Kind == OpKind.File && game.InGame(o.Target) == key);
            if (file is null)
            {
                // A settings file: each key the record names holds the value it says Relight set.
                var keys = journal.Ops.Where(o => o.Kind == OpKind.IniKey && game.InGame(o.Target) == key).ToList();
                Assert.True(keys.Count > 0, $"{at}: {key} changed and the record does not name it");
                Assert.All(keys, o => Assert.True(rig.Reader.StateOf(journal, o) == OpState.After, $"{at}: {o.Key} in {o.Target} is not what the record says Relight set"));
                continue;
            }

            Assert.True(file.After == now.GetValueOrDefault(key)?.Split(' ')[0], $"{at}: {file.Target} is not what the record says Relight left");
        }
    }

    private static bool Same(Dictionary<string, string> expected, Dictionary<string, string> actual) =>
        expected.Count == actual.Count && expected.All(e => actual.GetValueOrDefault(e.Key) == e.Value);

    private static string Diff(Dictionary<string, string> expected, Dictionary<string, string> actual) => string.Join("\n",
        expected.Where(e => actual.GetValueOrDefault(e.Key) != e.Value).Select(e => $"- {e.Key} {e.Value}")
            .Concat(actual.Where(a => expected.GetValueOrDefault(a.Key) != a.Value).Select(a => $"+ {a.Key} {a.Value}")));
}
