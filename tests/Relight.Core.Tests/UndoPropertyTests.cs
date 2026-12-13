using Relight.Core.Changes;
using Relight.Core.Games;
using Relight.TestKit;

namespace Relight.Core.Tests;

/// <summary>
/// The central promise, tried on many made-up PCs: whatever the game's settings file looks like,
/// whatever was installed in whatever order, and wherever an install was cut off, "restore" (with
/// Relight's own data removed) leaves every file and the registry exactly as they were.
/// The cases come from fixed seeds, so a failure names a seed and can be run again.
/// </summary>
#pragma warning disable CA5394 // Random with a fixed seed is the point here: the cases must be the same on every run. Nothing about security.
public class UndoPropertyTests
{
    private const int Cases = 150;

    private static string RandomIni(Random random)
    {
        var newline = random.Next(3) == 0 ? "\n" : "\r\n";
        string Key(string name) => random.Next(4) switch { 0 => name.ToUpperInvariant(), 1 => name.ToLowerInvariant(), _ => name };
        string Assign(string name, string value) => Key(name) + (random.Next(5) == 0 ? " = " : "=") + value + (random.Next(8) == 0 ? "  " : string.Empty);
        var lines = new List<string>();
        if (random.Next(6) == 0)
        {
            lines.Add("; saved by something else");
        }

        lines.Add("[Sound Options]");
        lines.Add(Assign("Music Volume", random.Next(100).ToString(System.Globalization.CultureInfo.InvariantCulture)));
        if (random.Next(10) != 0)
        {
            lines.Add(random.Next(5) == 0 ? "[graphics options]" : "[Graphics Options]");
            foreach (var (name, values) in new[] { ("Width", new[] { "640", "800", "1024", "1280", "1920" }), ("Height", ["480", "600", "768", "960", "1200"]), ("RefreshRate", ["60", "75", "85"]), ("V-Sync", ["0", "1"]), ("Frame Buffer", ["0", "1"]) })
            {
                if (random.Next(6) != 0)
                {
                    lines.Add(Assign(name, values[random.Next(values.Length)]));
                }

                if (random.Next(25) == 0)
                {
                    lines.Add(Assign(name, values[random.Next(values.Length)])); // the same key twice
                }
            }
        }

        if (random.Next(4) == 0)
        {
            lines.Add(string.Empty);
            lines.Add("[Game Options]");
            lines.Add(Assign("Difficulty Level", "1"));
        }

        var text = string.Join(newline, lines) + (random.Next(5) == 0 ? string.Empty : newline);
        return (random.Next(8) == 0 ? "\uFEFF" : string.Empty) + text;
    }

    private static InstallOptions RandomOptions(Random random)
    {
        bool? Part() => random.Next(3) switch { 0 => null, 1 => true, _ => false };
        var (resolution, size) = random.Next(5) switch
        {
            0 => (ResolutionChoice.Keep, (ScreenSize?)null),
            1 => (ResolutionChoice.Off, null),
            2 => (ResolutionChoice.Native, null),
            3 => (ResolutionChoice.Exact, new ScreenSize(1920, 1080)),
            _ => (ResolutionChoice.Exact, new ScreenSize(1920, 1200)),
        };
        var ui = random.Next(3) switch { 0 => InterfaceChoice.Keep, 1 => InterfaceChoice.Off, _ => InterfaceChoice.Auto };
        var save = random.Next(4) switch { 0 => SaveFixChoice.Keep, 1 => SaveFixChoice.Off, 2 => SaveFixChoice.Observe, _ => SaveFixChoice.On };
        return new InstallOptions(Part(), Part(), resolution, size, ui, save);
    }

    private static FakeGame RandomPc(Random random)
    {
        var flags = random.Next(5) switch { 0 => "~ WINXPSP3", 1 => string.Empty, 2 => "~ HIGHDPIAWARE", 3 => "~ DPIUNAWARE", _ => null };
        var game = FakeGame.Create(new FakeGameOptions { CompatibilityFlags = flags, Ini = random.Next(12) != 0 });
        var ini = game.InGame("swkotor.ini");
        if (game.Files.File.Exists(ini))
        {
            game.Files.File.WriteAllText(ini, RandomIni(random), new System.Text.UTF8Encoding(false));
            if (random.Next(10) == 0)
            {
                game.Files.File.SetAttributes(ini, FileAttributes.ReadOnly);
            }
        }

        for (var i = random.Next(3); i > 0; i--)
        {
            game.Add($"saves/00000{i} - Game{i}/savenfo.res", "a save " + i);
        }

        if (random.Next(6) == 0)
        {
            game.Add("logs/K1DriverCompat.log", "left by something earlier");
        }

        return game;
    }

    private static void TakeEverythingOut(FakeGame game)
    {
        var rig = game.Rig();
        var options = new RemovalOptions(RestoreSettingsFile: true, Purge: true, DeleteSavesBackup: true);
        var plan = rig.Removal.Plan(rig.Inspector.Inspect(null), options, "t");
        Assert.Empty(plan.Refusals);
        var result = plan.Journal is null ? new ChangeResult(ChangeOutcome.Done, [], []) : rig.Engine.Remove(plan.Journal, restoreSettingsFile: true);
        Assert.True(result.Outcome == ChangeOutcome.Done, string.Join(" | ", result.Problems));
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Purge(plan.GamePath!, deleteSavesBackup: true).Outcome);
        ChangeEngine.TidyDataFolder(game.Files, game.Environment.DataFolder);
    }

    [Fact]
    public void Whatever_was_installed_in_whatever_order_restore_gives_the_starting_pc_back()
    {
        for (var seed = 1; seed <= Cases; seed++)
        {
            var random = new Random(seed);
            var game = RandomPc(random);
            var files = game.Snapshot();
            var registry = game.Registry.All.ToDictionary();
            var installed = 0;
            for (var i = 1 + random.Next(3); i > 0; i--)
            {
                var rig = game.Rig();
                var plan = rig.Planner.Plan(rig.Inspector.Inspect(null), RandomOptions(random), "t");
                if (plan.Refusals.Count == 0)
                {
                    var outcome = rig.Engine.Install(plan).Outcome;
                    Assert.True(outcome == ChangeOutcome.Done, $"seed {seed}: install ended {outcome}");
                    installed++;
                }
            }

            TakeEverythingOut(game);

            Assert.True(files.SequenceEqual(game.Snapshot()), $"seed {seed}: files differ after {installed} install(s)");
            Assert.True(registry.OrderBy(p => p.Key).SequenceEqual(game.Registry.All.OrderBy(p => p.Key)), $"seed {seed}: the registry differs");
            Assert.False(game.Files.Directory.Exists(game.Environment.DataFolder), $"seed {seed}: Relight's data folder is still there");
        }
    }

    [Fact]
    public void Wherever_an_install_is_cut_off_the_starting_pc_can_still_be_had_back()
    {
        for (var seed = 1; seed <= Cases; seed++)
        {
            var random = new Random(seed * 7919);
            var game = RandomPc(random);
            var files = game.Snapshot();
            var registry = game.Registry.All.ToDictionary();

            // Sometimes a good install first, then one that is cut off at a random step.
            if (random.Next(2) == 0)
            {
                var first = game.Rig();
                var plan = first.Planner.Plan(first.Inspector.Inspect(null), RandomOptions(random), "t");
                if (plan.Refusals.Count == 0)
                {
                    first.Engine.Install(plan);
                }
            }

            var rig = game.Rig();
            var cutAt = 1 + random.Next(14);
            var step = 0;
            rig.Engine.Checkpoint = _ =>
            {
                if (++step == cutAt)
                {
                    throw new InvalidOperationException("the power went");
                }
            };
            var doomed = rig.Planner.Plan(rig.Inspector.Inspect(null), RandomOptions(random), "t");
            if (doomed.Refusals.Count == 0)
            {
                try
                {
                    rig.Engine.Install(doomed);
                }
                catch (InvalidOperationException)
                {
                    // cut off
                }
            }

            // The way back that the tool itself offers: finish the install if it asks for that, then take everything out.
            var after = game.Rig();
            if (after.Inspector.Inspect(null).Relight.Status == RelightStatus.Interrupted)
            {
                var finish = after.Planner.Plan(after.Inspector.Inspect(null), new InstallOptions(), "t");
                if (finish.Refusals.Count == 0)
                {
                    after.Engine.Install(finish);
                }
            }

            TakeEverythingOut(game);

            Assert.True(files.SequenceEqual(game.Snapshot()), $"seed {seed} (cut at step {cutAt}): files differ");
            Assert.True(registry.OrderBy(p => p.Key).SequenceEqual(game.Registry.All.OrderBy(p => p.Key)), $"seed {seed} (cut at step {cutAt}): the registry differs");
        }
    }
}
