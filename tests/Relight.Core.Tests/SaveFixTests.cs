using Relight.Core.Changes;
using Relight.Core.Doctor;
using Relight.Core.Games;
using Relight.TestKit;

namespace Relight.Core.Tests;

/// <summary>The save fix (docs/adr/0016): off unless asked for, observed before trusted, and never switched on without a copy of the saves and a plain warning.</summary>
public class SaveFixTests
{


    private static FakeGame WithSaves()
    {
        var game = FakeGame.Create();
        game.Add("saves/000001 - Game1/savenfo.res", "a save");
        return game;
    }

    private static InstallPlan Plan(Rig rig, SaveFixChoice choice) =>
        rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(SaveFix: choice), "t");

    private static string Config(FakeGame game) => game.Files.File.ReadAllText(game.InGame("relight/relight.cfg"));

    /// <summary>relight.cfg after a plain install: everything on, no save-fix line.</summary>
    private const string Plain = "enabled=1\r\nk1dc=1\r\nmemfix=1\r\n";

    /// <summary>The loader's log of an observe run that saw nothing wrong over two saves: what 'on' needs first.</summary>
    /// <summary>A start of this old loader up to where the save fix's lines begin; a test's row goes on from there in the loader's exact words.</summary>
    private static string HeadOf(int version) => LoaderLogBuilder.For(version).Text().Split("savefix off")[0];

    private static string Head => HeadOf(4);

    /// <summary>A start written by the log builder from where <see cref="HeadOf"/> ends: a theory's row, in the loader's own words.</summary>
    private static string RestOf(int version, Func<LoaderLogBuilder, LoaderLogBuilder> start)
    {
        var text = start(LoaderLogBuilder.For(version)).Text();
        return text.StartsWith(HeadOf(version), StringComparison.Ordinal) ? text[HeadOf(version).Length..] : throw new InvalidOperationException("The start does not begin with the head of its loader.");
    }

    /// <summary>An observe run whose log reached its size limit and whose game did not exit.</summary>
    public static TheoryData<string?, string?, string> CutOffObserveRun => new()
    {
        { RestOf(5, l => l.SaveFix("observe").Healthy().SaveFixObserved(3, 60, 60).SaveFixLogLimit()), null, "the log reached its size limit and the game did not exit normally, so the newest counts are missing" },
    };

    /// <summary>The save fix on (freed, disarmed, no exit), and an observe run cut off by the size limit.</summary>
    public static TheoryData<string, int, CheckStatus, string> SaveFixOnAndCutOff => new()
    {
        { RestOf(4, l => l.SaveFix("on").Healthy().SaveFixFreed(42, 2, 42).Exit(0)), 1, CheckStatus.Pass, "save fix ON: 42 buffer(s) given back" },
        { RestOf(4, l => l.SaveFix("on").Healthy().SaveFixFreed(0, 1, 3, disarmed: true).Exit(0)), 1, CheckStatus.Warn, "stopped itself" },
        { RestOf(4, l => l.SaveFix("on").Healthy().SaveFixFreed(42, 2, 42)), 1, CheckStatus.Warn, "did not end normally with the save fix on" },
        { RestOf(4, l => l.SaveFix("observe").Healthy().SaveFixObserved(3, 60, 60).SaveFixLogLimit()), 2, CheckStatus.Warn, "judge nothing from this session" },
    };

    /// <summary>Loader 5 (the first with the save fix's evidence in the normal log): two saves watched, nothing handed out again.</summary>
    private static string Observed => LoaderLogBuilder.For(5).SaveFix("observe").Healthy().SaveFixObserved(2, 42, 42).Exit(0);

    /// <summary>The game was played with the save fix observing, and the log says nothing was wrong.</summary>
    private static void Observe(FakeGame game) => game.Add("relight/relight.log", Observed);

    [Theory]
    [InlineData(null, null, "the last start of the game has no observe run in its log")]
    [InlineData("savefix applied mode=observe\r\ndone\r\nhealthy\r\n\r\nexit\r\n", null, "the observe run saw 0 save(s); at least 2 are needed")]
    [InlineData("savefix applied mode=observe\r\ndone\r\nhealthy\r\nsavefix observed saves=1 hits=21 distinct=21 repeats=0 changed=0 refused=0\r\n\r\nexit\r\n", null, "the observe run saw 1 save(s); at least 2 are needed")]
    [InlineData("savefix applied mode=observe\r\ndone\r\nhealthy\r\nsavefix observed saves=3 hits=60 distinct=0 repeats=0 changed=0 refused=60\r\n\r\nexit\r\n", null, "the observe run could look at none of the save buffers")]
    [InlineData("savefix applied mode=observe\r\ndone\r\nhealthy\r\nsavefix observed saves=2 hits=42 distinct=30 repeats=12 changed=0 refused=0\r\n\r\nexit\r\n", null, "the game handed 12 buffer(s) out again")]
    [InlineData("savefix applied mode=observe\r\ndone\r\nhealthy\r\nsavefix observed saves=2 hits=42 distinct=42 repeats=0 changed=3 refused=0\r\n\r\nexit\r\n", null, "3 buffer(s) changed after the game let go of them")]
    [InlineData("savefix applied mode=observe\r\ndone\r\nhealthy\r\nsavefix observed saves=2 hits=42 distinct=42 repeats=0 changed=0 refused=0\r\n\r\nexit\r\n", "~ FaultTolerantHeap", "Windows' Fault Tolerant Heap is on for swkotor.exe")]
    [InlineData("savefix applied mode=observe\r\ndone\r\nhealthy\r\nsavefix observed saves=2 hits=42 distinct=42 repeats=0 changed=0 refused=0\r\n", null, "the observe session did not end with a normal exit")]
    [MemberData(nameof(CutOffObserveRun))]
    public void Switching_it_on_needs_an_observe_run_over_two_saves_that_saw_nothing_wrong(string? rest, string? flags, string missing)
    {
        // The maintainer's rule (M5c): on only after observe showed two or more saves, nothing handed out again,
        // nothing changed, and no Fault Tolerant Heap on the exe. The refusal names what is missing.
        var game = WithSaves();
        var rig = game.Rig();
        rig.Install();
        if (rest is not null)
        {
            game.Add("relight/relight.log", HeadOf(5) + rest);
        }

        if (flags is not null)
        {
            game.Registry.Set(GameFiles.LayersKey, game.InGame("swkotor.exe"), flags);
        }

        var before = game.Snapshot();

        var refused = Plan(rig, SaveFixChoice.On);

        var refusal = Assert.Single(refused.Refusals);
        Assert.Contains(missing, refusal, StringComparison.Ordinal);
        Assert.Contains("--save-fix observe", refusal, StringComparison.Ordinal);
        Assert.Null(refused.Journal);
        Assert.Equal(before, game.Snapshot());
        Assert.Empty(Plan(rig, SaveFixChoice.Observe).Refusals); // observing is always allowed
    }

    [Fact]
    public void A_clean_observe_run_over_two_saves_lets_it_be_switched_on()
    {
        var game = WithSaves();
        var rig = game.Rig();
        rig.Install();
        Observe(game);

        Assert.Empty(Plan(rig, SaveFixChoice.On).Refusals);
    }

    [Fact]
    public void Wherever_switching_it_on_is_cut_off_the_setting_is_never_on_disk_before_its_copy_of_the_saves()
    {
        var count = 0;
        var probe = WithSaves();
        var probeRig = probe.Rig();
        probeRig.Install();
        Observe(probe);
        probeRig.Engine.Checkpoint = _ => count++;
        Assert.Equal(ChangeOutcome.Done, probeRig.Engine.Install(Plan(probeRig, SaveFixChoice.On)).Outcome);
        Assert.True(count >= 4, $"expected at least 4 checkpoints, saw {count}");

        for (var crashAt = 0; crashAt < count; crashAt++)
        {
            var game = WithSaves();
            var rig = game.Rig();
            rig.Install();
            Observe(game);
            var seen = 0;
            rig.Engine.Checkpoint = name => { if (seen++ == crashAt) { throw new SimulatedCrash(name); } };
            var crash = Assert.Throws<SimulatedCrash>(() => rig.Engine.Install(Plan(rig, SaveFixChoice.On)));

            // savefix=1 in the file means the loader may free memory at the next save: the copy must be there, whole.
            var fresh = game.Rig();
            var copies = fresh.Removal.SavesBackups(game.GameFolder);
            if (Config(game).Contains("savefix=1", StringComparison.Ordinal))
            {
                var copy = Assert.Single(copies, c => c.EndsWith("-before-save-fix", StringComparison.Ordinal));
                Assert.Equal("a save", game.Files.File.ReadAllText(game.Files.Path.Combine(copy, "000001 - Game1", "savenfo.res")));
            }

            // Running the command again finishes it, with the copy.
            Assert.True(fresh.Engine.Install(Plan(fresh, SaveFixChoice.On)).Outcome == ChangeOutcome.Done, $"crash at '{crash.Message}'");
            Assert.Equal(Plain + "savefix=1\r\n", Config(game));
            Assert.Contains(fresh.Removal.SavesBackups(game.GameFolder), c => c.EndsWith("-before-save-fix", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void A_plain_install_leaves_the_save_fix_off()
    {
        var game = WithSaves();
        var rig = game.Rig();

        rig.Install();

        Assert.Equal(Plain, Config(game));
        Assert.Equal(0, rig.Inspector.Inspect(null).Relight.SaveFix);
    }

    [Fact]
    public void Switching_it_on_with_a_first_install_is_refused_but_observing_is_not()
    {
        var game = WithSaves();
        var rig = game.Rig();

        var on = Plan(rig, SaveFixChoice.On);
        Assert.Contains(on.Refusals, r => r.Contains("first install", StringComparison.Ordinal) && r.Contains("--save-fix observe", StringComparison.Ordinal));
        Assert.Null(on.Journal);

        var observe = Plan(rig, SaveFixChoice.Observe);
        Assert.Empty(observe.Refusals);
        Assert.Contains(observe.Notes, n => n.Contains("only observes", StringComparison.Ordinal));
        rig.Engine.Install(observe);
        Assert.Equal(Plain + "savefix=2\r\n", Config(game));
        Assert.Equal(2, rig.Inspector.Inspect(null).Relight.SaveFix);
        Assert.Single(rig.Removal.SavesBackups(game.GameFolder)); // observing needs no second copy
    }

    [Fact]
    public void Switching_it_on_warns_in_plain_words_and_copies_the_saves_as_they_are_now()
    {
        var game = WithSaves();
        var before = game.Snapshot();
        var rig = game.Rig();
        rig.Install();
        Observe(game);
        game.Add("saves/000002 - Game2/savenfo.res", "a newer save"); // made after install: only the new copy has it

        var plan = Plan(rig, SaveFixChoice.On);

        Assert.Empty(plan.Refusals);
        Assert.Contains(plan.Notes, n => n.Contains("EXPERIMENTAL", StringComparison.Ordinal) && n.Contains("damage the save being written", StringComparison.Ordinal) && n.Contains("older save", StringComparison.Ordinal) && n.Contains("--save-fix off", StringComparison.Ordinal));
        Assert.Contains(plan.Notes, n => n.Contains("saves made later", StringComparison.Ordinal) && n.Contains("Steam Cloud", StringComparison.Ordinal));
        Assert.Contains(plan.Steps, s => s.Text.Contains("Copy your saves as they are now", StringComparison.Ordinal) && !s.AlreadyDone);
        Assert.Contains(plan.Steps, s => s.Text.Contains("save fix ON (experimental)", StringComparison.Ordinal));
        Assert.False(plan.NothingToDo);

        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(plan).Outcome);

        Assert.Equal(Plain + "savefix=1\r\n", Config(game));
        var copies = rig.Removal.SavesBackups(game.GameFolder);
        Assert.Equal(2, copies.Count);
        var fresh = Assert.Single(copies, c => c.EndsWith("-before-save-fix", StringComparison.Ordinal));
        Assert.Equal("a newer save", game.Files.File.ReadAllText(game.Files.Path.Combine(fresh, "000002 - Game2", "savenfo.res")));
        Assert.Equal("a save", game.Files.File.ReadAllText(game.Files.Path.Combine(fresh, "000001 - Game1", "savenfo.res")));
        Assert.Equal(1, rig.Inspector.Inspect(null).Relight.SaveFix);

        // Staying on makes no further copy; a plain install keeps it; off takes the line away.
        Assert.True(Plan(rig, SaveFixChoice.Keep).NothingToDo);
        Assert.Equal(2, rig.Removal.SavesBackups(game.GameFolder).Count);
        rig.Engine.Install(Plan(rig, SaveFixChoice.Off));
        Assert.Equal(Plain, Config(game));

        // And all of it comes out again.
        game.Files.Directory.Delete(game.InGame("saves/000002 - Game2"), recursive: true);
        var removal = rig.Removal.Plan(rig.Inspector.Inspect(null), new RemovalOptions(true, true, true), "t");
        Assert.Equal(2, removal.Steps.Count(s => s.Text.Contains("Delete the copy of your saves", StringComparison.Ordinal)));
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Remove(removal.Journal!, true).Outcome);
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Purge(game.GameFolder, true).Outcome);
        Assert.Equal(before, game.Snapshot());
    }

    [Fact]
    public void Cancelling_the_copy_made_for_the_save_fix_changes_nothing()
    {
        var game = WithSaves();
        var rig = game.Rig();
        rig.Install();
        Observe(game);
        var installed = game.Snapshot();
        var config = Config(game);
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        rig.Engine.Cancellation = stop.Token;

        var result = rig.Engine.Install(Plan(rig, SaveFixChoice.On));

        Assert.Equal(ChangeOutcome.Cancelled, result.Outcome);
        Assert.Equal(config, Config(game));
        Assert.Equal(installed, game.Snapshot());
        Assert.Single(rig.Removal.SavesBackups(game.GameFolder));
    }

    [Fact]
    public void Switching_on_the_official_way_after_a_hand_set_save_fix_still_makes_the_copy()
    {
        var game = WithSaves();
        var rig = game.Rig();
        rig.Install();
        Observe(game);
        game.Files.File.WriteAllText(game.InGame("relight/relight.cfg"), "enabled=1\r\nk1dc=1\r\nmemfix=1\r\nsavefix=1\r\n");

        var plan = Plan(rig, SaveFixChoice.On);
        Assert.Contains(plan.Steps, s => s.Text.Contains("Copy your saves as they are now", StringComparison.Ordinal));
        rig.Engine.Install(plan);
        Assert.Single(rig.Removal.SavesBackups(game.GameFolder), c => c.EndsWith("-before-save-fix", StringComparison.Ordinal));

        Assert.DoesNotContain(Plan(rig, SaveFixChoice.On).Steps, s => s.Text.Contains("Copy your saves", StringComparison.Ordinal)); // only once
    }

    [Fact]
    public void Switching_it_on_again_after_it_was_off_makes_a_fresh_copy_and_staying_on_names_the_copy()
    {
        // H-C19 (rule 8b): every switch from not-on to on makes a fresh copy; an old one does not count.
        var game = WithSaves();
        game.Clock = new SteppingClock();
        var rig = game.Rig();
        rig.Install();
        Observe(game);
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(Plan(rig, SaveFixChoice.On)).Outcome);
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(Plan(rig, SaveFixChoice.Off)).Outcome);
        game.Add("saves/000002 - Game2/savenfo.res", "weeks of play later");

        var again = Plan(rig, SaveFixChoice.On);
        Assert.Contains(again.Steps, s => s.Text.Contains("Copy your saves as they are now", StringComparison.Ordinal));
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(again).Outcome);

        var copies = rig.Removal.SavesBackups(game.GameFolder).Where(c => c.EndsWith("-before-save-fix", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, copies.Count);
        Assert.Equal("weeks of play later", game.Files.File.ReadAllText(game.Files.Path.Combine(copies[^1], "000002 - Game2", "savenfo.res")));

        // Already on: no new copy, and the plan says which copy protects the saves, and from when.
        var stay = Plan(rig, SaveFixChoice.On);
        Assert.DoesNotContain(stay.Steps, s => s.Text.Contains("Copy your saves", StringComparison.Ordinal));
        var stamp = game.Files.Path.GetFileName(copies[^1])["saves-".Length..][..15];
        var when = DateTime.ParseExact(stamp, "yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture).ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        Assert.Contains(stay.Notes, n => n.Contains(copies[^1], StringComparison.Ordinal) && n.Contains(when + " UTC", StringComparison.Ordinal) && n.Contains("already on", StringComparison.Ordinal));
    }

    [Fact]
    public void Staying_on_names_the_newest_copy_by_its_time_and_number_not_by_its_spelling()
    {
        // Name clashes give saves-<t>-before-save-fix, then -2-, ... -10-: as text, "-10" and "-2" sort before
        // "-b", so the oldest of them looked newest (final differential review F4).
        var game = WithSaves();
        var rig = game.Rig();
        rig.Install();
        Observe(game);
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(Plan(rig, SaveFixChoice.On)).Outcome);
        var backups = rig.Journals.BackupsFolder(game.GameFolder);
        foreach (var name in new[] { "saves-20991231-235959-before-save-fix", "saves-20991231-235959-2-before-save-fix", "saves-20991231-235959-10-before-save-fix", "saves-20991231-235958-11-before-save-fix" })
        {
            game.Files.Directory.CreateDirectory(game.Files.Path.Combine(backups, name));
        }

        var stay = Plan(rig, SaveFixChoice.On);

        var note = Assert.Single(stay.Notes, n => n.Contains("already on", StringComparison.Ordinal));
        Assert.Contains($"The copy made before it was switched on is {game.Files.Path.Combine(backups, "saves-20991231-235959-10-before-save-fix")}, made 2099-12-31 23:59 UTC;", note, StringComparison.Ordinal);
    }

    [Fact]
    public void A_save_fix_written_into_the_settings_by_hand_is_said_so()
    {
        var game = WithSaves();
        var rig = game.Rig();
        rig.Install();
        game.Files.File.WriteAllText(game.InGame("relight/relight.cfg"), "enabled=1\r\nk1dc=1\r\nmemfix=1\r\nsavefix=1\r\n");

        var info = rig.Inspector.Inspect(null).Relight;

        Assert.Equal(RelightStatus.Installed, info.Status);
        Assert.Equal(1, info.SaveFix);
        Assert.Contains(info.Notes, n => n.Contains("edited by hand", StringComparison.Ordinal) && n.Contains("save fix ON", StringComparison.Ordinal));
        Assert.Single(rig.Removal.SavesBackups(game.GameFolder)); // no copy was made for it: the note is all the warning there is
    }

    [Fact]
    public void Status_says_install_keeps_a_hand_edit_only_where_install_keeps_it()
    {
        // IMP-03: for a hand-edited relight.cfg the note ended "'relight install' keeps that." also for enabled=0 and
        // for another size, where the very next note says what install does instead.
        const string Edited = "relight\\relight.cfg was edited by hand. In effect: ";
        var off = FakeGame.Create();
        off.Rig().Install();
        off.Files.File.WriteAllText(off.InGame("relight/relight.cfg"), "enabled=0\r\nk1dc=1\r\nmemfix=1\r\n");
        var notes = off.Rig().Inspector.Inspect(null).Relight.Notes;
        Assert.Contains(Edited + "switched off (enabled is not 1).", notes);
        Assert.Contains(notes, n => n.EndsWith("'relight install' switches it back on.", StringComparison.Ordinal));
        Assert.DoesNotContain(notes, n => n.Contains("keeps that", StringComparison.Ordinal));

        var size = FakeGame.Create();
        size.Display.Connect(new Relight.Core.Ports.DisplayMode(1920, 1200, 32, 60), new Relight.Core.Ports.DisplayMode(1920, 1080, 32, 60));
        size.Rig().Install(new InstallOptions(Resolution: ResolutionChoice.Native));
        size.Files.File.WriteAllText(size.InGame("relight/relight.cfg"), "enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=1920\r\nheight=1080\r\nhud=1\r\n");
        notes = size.Rig().Inspector.Inspect(null).Relight.Notes;
        Assert.Contains(Edited + "graphics fix on, crash fixes on, widescreen 1920x1080, HUD pinned to the screen edges.", notes);
        Assert.Contains(notes, n => n.EndsWith("'relight install --resolution 1920x1200' puts the two in step.", StringComparison.Ordinal));
        Assert.DoesNotContain(notes, n => n.Contains("keeps that", StringComparison.Ordinal));

        var noSize = FakeGame.Create();
        noSize.Rig().Install(new InstallOptions(Resolution: ResolutionChoice.Native));
        noSize.Files.File.WriteAllText(noSize.InGame("relight/relight.cfg"), "enabled=1\r\nk1dc=1\r\nmemfix=1\r\n");
        Assert.DoesNotContain(noSize.Rig().Inspector.Inspect(null).Relight.Notes, n => n.Contains("keeps that", StringComparison.Ordinal));

        // A switch set by hand is kept by install, and the note still says so.
        var kept = FakeGame.Create();
        kept.Rig().Install();
        kept.Files.File.WriteAllText(kept.InGame("relight/relight.cfg"), "enabled=1\r\nk1dc=0\r\nmemfix=1\r\n");
        Assert.Contains(Edited + "graphics fix off, crash fixes on, widescreen off. 'relight install' keeps that.", kept.Rig().Inspector.Inspect(null).Relight.Notes);
        Assert.Equal(ChangeOutcome.Done, kept.Rig().Install().Outcome);
        Assert.Equal("enabled=1\r\nk1dc=0\r\nmemfix=1\r\n", kept.Files.File.ReadAllText(kept.InGame("relight/relight.cfg")));
    }

    [Theory]
    [InlineData("savefix applied mode=observe\r\ndone\r\nhealthy\r\nsavefix observed saves=2 hits=42 distinct=42 repeats=0 changed=0 refused=0\r\n\r\nexit\r\n", 2, CheckStatus.Pass, "42 save buffer(s) looked at over 2 saves; no free was seen (none handed out again, none changed)")]
    [InlineData("savefix applied mode=observe\r\ndone\r\nhealthy\r\nsavefix observed saves=1 hits=21 distinct=21 repeats=0 changed=0 refused=0\r\n\r\nexit\r\n", 2, CheckStatus.Warn, "not enough to judge")]
    [InlineData("savefix applied mode=observe\r\ndone\r\nhealthy\r\nsavefix observed saves=3 hits=60 distinct=0 repeats=0 changed=0 refused=60\r\n\r\nexit\r\n", 2, CheckStatus.Warn, "none of the pointers looked like a buffer")]
    [InlineData("savefix applied mode=observe\r\ndone\r\nhealthy\r\nsavefix observed saves=2 hits=40 distinct=30 repeats=0 changed=0 refused=10\r\n\r\nexit\r\n", 2, CheckStatus.Pass, "30 save buffer(s) looked at over 2 saves")]
    [InlineData("savefix applied mode=observe\r\ndone\r\nhealthy\r\n\r\nexit\r\n", 2, CheckStatus.Pass, "has not saved in that session")]
    [InlineData("savefix applied mode=observe\r\ndone\r\nhealthy\r\nsavefix observed saves=1 hits=10 distinct=10 repeats=0 changed=0 refused=0\r\nsavefix observed saves=2 hits=42 distinct=30 repeats=12 changed=3 refused=0\r\n\r\nexit\r\n", 2, CheckStatus.Warn, "do NOT switch the save fix on")]
    [InlineData("savefix not applied: 0x006FB7B2 does not look like the game's free()\r\ndone\r\nhealthy\r\n\r\nexit\r\n", 1, CheckStatus.Warn, "does not look like the game's free()")]
    [InlineData("savefix off\r\ndone\r\nhealthy\r\n\r\nexit\r\n", 1, CheckStatus.Pass, "the save fix was set up after that start: it goes in at the next start")]   // off at that start: set up since (IMP-01)
    [InlineData("done\r\nhealthy\r\n\r\nexit\r\n", 1, CheckStatus.Warn, "the save fix was set up but the loader did not report it")]                      // no line at all about it
    [MemberData(nameof(SaveFixOnAndCutOff))]
    public void What_the_loader_wrote_about_the_save_fix_is_read_and_judged(string rest, int mode, CheckStatus status, string says)
    {
        var game = WithSaves();
        var rig = game.Rig();
        rig.Install();
        game.Files.File.WriteAllText(game.InGame("relight/relight.cfg"), $"enabled=1\r\nk1dc=1\r\nmemfix=1\r\nsavefix={mode}\r\n");
        game.Played(Head + rest);

        var check = LastRun.Check(rig.Inspector.Inspect(null));

        Assert.Equal(status, check.Status);
        Assert.Contains(says, check.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void The_tool_and_the_loader_agree_on_the_loaders_format_number()
    {
        var header = File.ReadAllText(Path.Combine(RepoPaths.Root, "native", "loader", "loader.h"));
        var inLoader = System.Text.RegularExpressions.Regex.Match(header, "#define RELIGHT_LOADER_VERSION \"(\\d+)\"").Groups[1].Value;

        Assert.Equal(Relight.Infrastructure.EmbeddedPayloadStore.LoaderFormat, inLoader);
    }
}
