using Relight.Core.Changes;
using Relight.Core.Games;
using Relight.TestKit;

namespace Relight.Core.Tests;

/// <summary>The promises of docs/safety.md about changing and undoing, proven on a fake PC.</summary>
public class ChangeTests
{
    private const string LayersKey = @"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers";

    [Fact]
    public void Install_puts_every_file_and_setting_in_place()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();

        var result = rig.Install();

        Assert.Equal(ChangeOutcome.Done, result.Outcome);
        var state = rig.Inspector.Inspect(null);
        Assert.Equal(RelightStatus.Installed, state.Relight.Status);
        Assert.True(state.RelightInstalled);
        Assert.Equal(BinkKind.RelightProxy, state.Bink.Kind);
        Assert.Equal(FakeDll.Original(), game.Files.File.ReadAllBytes(game.InGame("relight_bink.dll")));
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\n", game.Files.File.ReadAllText(game.InGame("relight/relight.cfg")));
        Assert.True(game.Files.File.Exists(game.InGame("relight/k1-modern-driver-compatibility.asi")));
        Assert.True(game.Files.File.Exists(game.InGame("relight/LICENSES.txt")));
        Assert.Equal("~ HIGHDPIAWARE", game.Registry.ReadString(LayersKey, game.InGame("swkotor.exe")));
        Assert.DoesNotContain(game.Files.AllFiles, f => f.EndsWith(AtomicFile.StagingSuffix, StringComparison.Ordinal));
    }

    [Fact]
    public void Install_then_uninstall_leaves_the_pc_byte_identical()
    {
        var game = FakeGame.Create();
        game.Files.File.WriteAllText(game.InGame("swkotor.ini"), FakeGame.Ini.Replace("V-Sync=1", "V-Sync=0", StringComparison.Ordinal).Replace("RefreshRate=60", "RefreshRate=75", StringComparison.Ordinal));
        var before = game.Snapshot();
        var rig = game.Rig();

        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        Assert.NotEqual(before, game.Snapshot());
        var result = rig.Uninstall();

        Assert.Equal(ChangeOutcome.Done, result.Outcome);
        Assert.Equal(before, game.Snapshot());
        Assert.Equal(RelightStatus.NotInstalled, rig.Inspector.Inspect(null).Relight.Status);
    }

    [Fact]
    public void The_exe_is_never_written()
    {
        var game = FakeGame.Create();
        var exe = game.InGame("swkotor.exe");
        var before = game.Files.File.ReadAllBytes(exe);
        var written = game.Files.File.GetLastWriteTimeUtc(exe);
        var rig = game.Rig();

        rig.Install();
        game.SteamVerify();
        rig.Install();
        rig.Uninstall();

        Assert.Equal(before, game.Files.File.ReadAllBytes(exe));
        Assert.Equal(written, game.Files.File.GetLastWriteTimeUtc(exe));
    }

    [Fact]
    public void Installing_twice_changes_nothing_the_second_time()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install();
        var after = game.Snapshot();

        var plan = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "0.0.0-test");

        Assert.True(plan.NothingToDo);
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(plan).Outcome);
        Assert.Equal(after, game.Snapshot());
    }

    [Theory]
    [InlineData("", "enabled=1\r\nk1dc=1\r\nmemfix=1\r\n")]
    [InlineData("\0\0garbage\xFF", "enabled=1\r\nk1dc=1\r\nmemfix=1\r\n")]
    [InlineData("enabled=1\r\nk1dc=0\r\n", "enabled=1\r\nk1dc=0\r\nmemfix=1\r\n")]
    [InlineData("memfix=0", "enabled=1\r\nk1dc=1\r\nmemfix=0\r\n")]
    public void Repairing_the_settings_file_switches_on_only_what_it_does_not_mention(string cfg, string repaired)
    {
        // H-C5: an empty or unreadable relight.cfg is repaired to the defaults; a switch set by hand stays.
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install();
        game.Files.File.WriteAllBytes(game.InGame("relight/relight.cfg"), System.Text.Encoding.Latin1.GetBytes(cfg));

        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);

        Assert.Equal(repaired, game.Files.File.ReadAllText(game.InGame("relight/relight.cfg")));
    }

    [Fact]
    public void A_crash_at_any_moment_of_install_can_be_undone_exactly_and_the_game_can_always_start()
    {
        // Find out how many checkpoints an install has, then crash at each one in turn.
        var count = 0;
        var probe = FakeGame.Create().Rig();
        probe.Engine.Checkpoint = _ => count++;
        probe.Install();
        Assert.True(count >= 8, $"expected at least 8 checkpoints, saw {count}");

        for (var crashAt = 0; crashAt < count; crashAt++)
        {
            var game = FakeGame.Create();
            var before = game.Snapshot();
            var rig = game.Rig();
            var seen = 0;
            rig.Engine.Checkpoint = name => { if (seen++ == crashAt) { throw new SimulatedCrash(name); } };

            var crash = Assert.Throws<SimulatedCrash>(() => rig.Install());
            AssertGameCanStart(game, crash.Message);

            // A new run of the tool (nothing in memory survives a crash) undoes it.
            var fresh = game.Rig();
            var state = fresh.Inspector.Inspect(null);
            var journal = fresh.Journals.Read(game.GameFolder);
            if (journal is null)
            {
                Assert.Equal(RelightStatus.NotInstalled, state.Relight.Status);
            }
            else
            {
                Assert.Contains(state.Relight.Status, new[] { RelightStatus.Interrupted, RelightStatus.Installed });
                Assert.Equal(ChangeOutcome.Done, fresh.Engine.Remove(journal, false).Outcome);
            }

            Assert.Equal(before, game.Snapshot());
        }
    }

    [Fact]
    public void A_crash_at_any_moment_of_install_can_be_finished_by_installing_again()
    {
        var count = 0;
        var probe = FakeGame.Create().Rig();
        probe.Engine.Checkpoint = _ => count++;
        probe.Install();
        var finished = FakeGame.Create();
        finished.Rig().Install();

        for (var crashAt = 0; crashAt < count; crashAt++)
        {
            var game = FakeGame.Create();
            var before = game.Snapshot();
            var rig = game.Rig();
            var seen = 0;
            rig.Engine.Checkpoint = name => { if (seen++ == crashAt) { throw new SimulatedCrash(name); } };
            Assert.Throws<SimulatedCrash>(() => rig.Install());

            var fresh = game.Rig();
            Assert.Equal(ChangeOutcome.Done, fresh.Install().Outcome);

            Assert.Equal(finished.Snapshot(), game.Snapshot());
            Assert.Equal(RelightStatus.Installed, fresh.Inspector.Inspect(null).Relight.Status);
            Assert.Equal(ChangeOutcome.Done, fresh.Uninstall().Outcome);
            Assert.Equal(before, game.Snapshot());
        }
    }

    [Fact]
    public void A_crash_at_any_moment_of_uninstall_can_be_finished_by_uninstalling_again()
    {
        var count = 0;
        var probe = FakeGame.Create().Rig();
        probe.Install();
        probe.Engine.Checkpoint = _ => count++;
        probe.Uninstall();

        for (var crashAt = 0; crashAt < count; crashAt++)
        {
            var game = FakeGame.Create();
            var before = game.Snapshot();
            var rig = game.Rig();
            rig.Install();
            var seen = 0;
            rig.Engine.Checkpoint = name => { if (seen++ == crashAt) { throw new SimulatedCrash(name); } };
            var crash = Assert.Throws<SimulatedCrash>(() => rig.Uninstall());
            AssertGameCanStart(game, crash.Message);

            var fresh = game.Rig();
            var journal = fresh.Journals.Read(game.GameFolder);
            if (journal is not null)
            {
                Assert.Equal(ChangeOutcome.Done, fresh.Engine.Remove(journal, false).Outcome);
            }

            Assert.Equal(before, game.Snapshot());
        }
    }

    [Fact]
    public void Steam_verify_is_detected_and_install_repairs_it()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install();
        var installed = game.Snapshot();

        game.SteamVerify();

        Assert.Equal(RelightStatus.RevertedBySteam, rig.Inspector.Inspect(null).Relight.Status);
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        Assert.Equal(installed, game.Snapshot());
        Assert.Equal(RelightStatus.Installed, rig.Inspector.Inspect(null).Relight.Status);
    }

    [Fact]
    public void Uninstall_after_steam_verify_still_ends_byte_identical()
    {
        var game = FakeGame.Create();
        var before = game.Snapshot();
        var rig = game.Rig();
        rig.Install();
        game.SteamVerify();

        Assert.Equal(ChangeOutcome.Done, rig.Uninstall().Outcome);

        Assert.Equal(before, game.Snapshot());
    }

    [Fact]
    public void A_setting_the_user_changed_after_install_is_left_alone()
    {
        var game = FakeGame.Create();
        game.Files.File.WriteAllText(game.InGame("swkotor.ini"), FakeGame.Ini.Replace("V-Sync=1", "V-Sync=0", StringComparison.Ordinal));
        var rig = game.Rig();
        rig.Install();
        var ini = game.InGame("swkotor.ini");
        game.Files.File.WriteAllText(ini, game.Files.File.ReadAllText(ini).Replace("V-Sync=1", "V-Sync=2", StringComparison.Ordinal));
        game.Registry.Set(LayersKey, game.InGame("swkotor.exe"), "~ HIGHDPIAWARE WINXPSP3");

        Assert.Equal(ChangeOutcome.Done, rig.Uninstall().Outcome);

        Assert.Equal(FakeGame.Ini.Replace("V-Sync=1", "V-Sync=2", StringComparison.Ordinal), game.Files.File.ReadAllText(ini));
        Assert.Equal("~ WINXPSP3", game.Registry.ReadString(LayersKey, game.InGame("swkotor.exe")));
    }

    [Theory]
    [InlineData(null, "1")]
    [InlineData(null, "0")]
    [InlineData("~ HIGHDPIAWARE", "1")]
    [InlineData("~ HIGHDPIAWARE", "0")]
    public void Only_what_relight_changed_is_in_the_removal_plan_and_undone(string? flags, string vsync)
    {
        // Pins the "can this be undone" rule the removal plan and the undo share: a setting or flag that
        // already had Relight's value before install is neither planned nor undone.
        var game = FakeGame.Create(new FakeGameOptions { CompatibilityFlags = flags });
        game.Files.File.WriteAllText(game.InGame("swkotor.ini"), FakeGame.Ini.Replace("V-Sync=1", "V-Sync=" + vsync, StringComparison.Ordinal));
        var before = game.Snapshot();
        var rig = game.Rig();
        rig.Install();

        var plan = rig.Removal.Plan(rig.Inspector.Inspect(null), new RemovalOptions(false), "t");
        var settings = plan.Steps.Select(s => s.Text).Where(t => t.Contains("swkotor.ini", StringComparison.Ordinal) || t.Contains("compatibility flag", StringComparison.Ordinal)).ToList();
        var expected = new List<string>();
        if (flags is null)
        {
            expected.Add("Remove the compatibility flag HIGHDPIAWARE");
        }

        if (vsync == "0")
        {
            // Nothing else changed in the file since install: it goes back whole, and the plan says so (the engine
            // did that all along; the plan used to list the value on its own).
            expected.Add("Put swkotor.ini back as it was before Relight changed it (nothing else in it has changed)");
        }

        Assert.Equal(expected, settings);
        var result = rig.Engine.Remove(plan.Journal!, false);
        Assert.Equal(ChangeOutcome.Done, result.Outcome);
        Assert.Equal(flags is null, result.Done.Contains("Removed the compatibility flag HIGHDPIAWARE"));
        Assert.Equal(vsync == "0", result.Done.Contains("Put swkotor.ini back as it was before Relight changed it (nothing else in it has changed)"));
        Assert.Equal(before, game.Snapshot());
    }

    [Fact]
    public void The_whole_settings_step_sits_in_the_plan_where_the_engine_does_it()
    {
        // M6/RV-UNINST: the plan showed the step at the newest setting that can be undone, the engine did it at the
        // newest setting of any kind. With a setting that already had Relight's value recorded after the flag, the
        // two orders differed. One rule (ChangeEngine.UndoOrder) now places it for both.
        var game = FakeGame.Create();
        game.Files.File.WriteAllText(game.InGame("swkotor.ini"), FakeGame.Ini.Replace("V-Sync=1", "V-Sync=0", StringComparison.Ordinal));
        var before = game.Snapshot();
        var rig = game.Rig();
        rig.Install();
        var journal = rig.Journals.Read(game.GameFolder)!;
        var kept = journal.Ops.Single(o => o.Kind == OpKind.IniKey && o.Before == o.After);
        var flag = journal.Ops.Single(o => o.Kind == OpKind.RegistryToken);
        var ops = journal.Ops.Where(o => o != kept).ToList();
        ops.Insert(ops.IndexOf(flag) + 1, kept);
        rig.Journals.Write(journal with { Ops = ops });

        var plan = rig.Removal.Plan(rig.Inspector.Inspect(null), new RemovalOptions(false), "t");
        var result = rig.Engine.Remove(plan.Journal!, false);

        const string Whole = "Put swkotor.ini back as it was before Relight changed it (nothing else in it has changed)";
        var planned = plan.Steps.Select(s => s.Text).ToList();
        Assert.Equal(ChangeOutcome.Done, result.Outcome);
        Assert.Contains(Whole, planned);
        Assert.Contains(Whole, result.Done);
        Assert.Equal(
            planned.IndexOf(Whole) < planned.IndexOf("Remove the compatibility flag HIGHDPIAWARE"),
            result.Done.ToList().IndexOf(Whole) < result.Done.ToList().IndexOf("Removed the compatibility flag HIGHDPIAWARE"));
        Assert.Equal(before, game.Snapshot());
    }

    [Fact]
    public void A_compatibility_flag_that_was_already_there_stays()
    {
        var game = FakeGame.Create(new FakeGameOptions { CompatibilityFlags = "~ HIGHDPIAWARE" });
        var before = game.Snapshot();
        var rig = game.Rig();

        rig.Install();
        rig.Uninstall();

        Assert.Equal(before, game.Snapshot());
    }

    [Fact]
    public void Restore_puts_the_settings_file_back_byte_for_byte()
    {
        var game = FakeGame.Create();
        var ini = game.InGame("swkotor.ini");
        var original = game.Files.File.ReadAllBytes(ini);
        var rig = game.Rig();
        rig.Install();
        game.Files.File.WriteAllText(ini, "[Graphics Options]\r\nSoft Shadows=1\r\n"); // as the graphics fix or the game might

        Assert.Equal(ChangeOutcome.Done, rig.Uninstall(restoreSettingsFile: true).Outcome);

        Assert.Equal(original, game.Files.File.ReadAllBytes(ini));
    }

    [Fact]
    public void A_driver_switch_added_by_hand_survives_install_and_uninstall()
    {
        // H-K6: the troubleshooting advice for some drivers is a key added by hand to [Graphics Options].
        var game = FakeGame.Create();
        var ini = game.InGame("swkotor.ini");
        var withSwitch = FakeGame.Ini.Replace("V-Sync=1", "V-Sync=1\nDisable Vertex Buffer Objects=1", StringComparison.Ordinal);
        game.Files.File.WriteAllText(ini, withSwitch);
        var rig = game.Rig();

        Assert.Equal(ChangeOutcome.Done, rig.Install(new InstallOptions(Resolution: ResolutionChoice.Exact, Size: new ScreenSize(1920, 1200))).Outcome);
        Assert.Equal(withSwitch.Replace("Width=1280", "Width=1920", StringComparison.Ordinal).Replace("Height=960", "Height=1200", StringComparison.Ordinal), game.Files.File.ReadAllText(ini));
        Assert.Equal(ChangeOutcome.Done, rig.Uninstall().Outcome);
        Assert.Equal(withSwitch, game.Files.File.ReadAllText(ini));

        // Added while Relight is installed: kept by uninstall too, while Relight's own values go.
        rig.Install(new InstallOptions(Resolution: ResolutionChoice.Exact, Size: new ScreenSize(1920, 1200)));
        game.Files.File.WriteAllText(ini, game.Files.File.ReadAllText(ini).Replace("Grass=0", "Grass=0\nDisable Vertex Buffer Objects=0", StringComparison.Ordinal));
        Assert.Equal(ChangeOutcome.Done, rig.Uninstall().Outcome);
        Assert.Equal(withSwitch.Replace("Grass=0", "Grass=0\nDisable Vertex Buffer Objects=0", StringComparison.Ordinal), game.Files.File.ReadAllText(ini));
    }

    [Fact]
    public void Restore_keeps_a_read_only_flag_the_player_set_on_the_settings_file()
    {
        var game = FakeGame.Create();
        var ini = game.InGame("swkotor.ini");
        var original = game.Files.File.ReadAllBytes(ini);
        var rig = game.Rig();
        rig.Install(new InstallOptions(Resolution: ResolutionChoice.Exact, Size: new ScreenSize(1920, 1200)));
        game.Files.File.SetAttributes(ini, FileAttributes.ReadOnly); // the player's way to stop the game resetting it

        Assert.Equal(ChangeOutcome.Done, rig.Uninstall(restoreSettingsFile: true).Outcome);

        Assert.Equal(original, game.Files.File.ReadAllBytes(ini));
        Assert.True(game.Files.File.GetAttributes(ini).HasFlag(FileAttributes.ReadOnly));
    }

    [Theory]
    [InlineData("changed")]
    [InlineData("not recorded")]
    public void Restore_refuses_a_backup_of_the_settings_file_that_is_not_the_one_relight_recorded(string how)
    {
        // H-C17: the backup is checked against the fingerprint the record holds; a record without one (an
        // older Relight) cannot vouch for it either. Uninstall, key by key, still works.
        var game = FakeGame.Create();
        var ini = game.InGame("swkotor.ini");
        var original = game.Files.File.ReadAllBytes(ini);
        var rig = game.Rig();
        rig.Install(new InstallOptions(Resolution: ResolutionChoice.Exact, Size: new ScreenSize(1920, 1200)));
        var backup = rig.Journals.BackupPath(game.GameFolder, "swkotor.ini");
        var journal = rig.Journals.Read(game.GameFolder)!;
        Assert.Equal(GameFiles.Fingerprint(game.Files.File.ReadAllBytes(backup)), journal.IniBackupSha256);
        if (how == "changed")
        {
            game.Files.File.WriteAllText(backup, "[Graphics Options]\r\nWidth=640\r\n");
        }
        else
        {
            rig.Journals.Write(journal with { IniBackupSha256 = null });
        }

        var plan = rig.Removal.Plan(rig.Inspector.Inspect(null), new RemovalOptions(true), "t");
        Assert.Contains(plan.Refusals, r => r.Contains("relight uninstall", StringComparison.Ordinal) && r.Contains("swkotor.ini", StringComparison.Ordinal));
        var forced = rig.Engine.Remove(rig.Journals.Read(game.GameFolder)!, restoreSettingsFile: true);
        Assert.Equal(ChangeOutcome.Incomplete, forced.Outcome);
        Assert.Contains(forced.Problems, p => p.Contains("relight uninstall", StringComparison.Ordinal));
        Assert.Contains("Width=1920", game.Files.File.ReadAllText(ini), StringComparison.Ordinal); // not put back from that backup

        Assert.Equal(ChangeOutcome.Done, rig.Uninstall().Outcome);
        Assert.Equal(original, game.Files.File.ReadAllBytes(ini)); // Relight's values taken out key by key
    }

    [Fact]
    public void Restore_after_the_game_wrote_its_settings_later_puts_back_the_file_the_game_wrote()
    {
        // A first install before the game wrote swkotor.ini; a backup of it left from an older install whose
        // removal was cut short (H-C6 now deletes the record first); then the game writes the file and an
        // install changes the size in it (H-C3).
        var game = FakeGame.Create(new FakeGameOptions { Ini = false });
        var rig = game.Rig();
        var stale = rig.Journals.BackupPath(game.GameFolder, "swkotor.ini");
        game.Files.Directory.CreateDirectory(game.Files.Path.GetDirectoryName(stale)!);
        game.Files.File.WriteAllText(stale, "[Graphics Options]\r\nWidth=640\r\n");
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        Assert.False(game.Files.File.Exists(stale));
        game.Add("swkotor.ini", FakeGame.Ini);
        var written = game.Files.File.ReadAllBytes(game.InGame("swkotor.ini"));

        var plan = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(Resolution: ResolutionChoice.Exact, Size: new ScreenSize(1920, 1200)), "t");
        Assert.Contains(plan.Steps, s => s.Text == "Back up swkotor.ini to Relight's data folder (before Relight first changes it)");
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(plan).Outcome);
        Assert.Equal(ChangeOutcome.Done, rig.Uninstall(restoreSettingsFile: true).Outcome);

        Assert.Equal(written, game.Files.File.ReadAllBytes(game.InGame("swkotor.ini")));
    }

    [Fact]
    public void Files_written_while_the_game_ran_are_removed_unless_they_were_there_before()
    {
        var game = FakeGame.Create();
        game.Add("K1DriverCompat.ini", "the user's own, from an earlier setup");
        var before = game.Snapshot();
        var rig = game.Rig();
        rig.Install();
        game.Add("relight/relight.log", "relight-loader 1\r\nk1dc loaded\r\nmemfix applied 4/4 waited=345 ms\r\ndone\r\n");
        game.Add("logs/K1DriverCompat.log", "hooks installed=28/28 waited=0.345\ncapability ati_fragment_shader=accepted\n");

        var run = rig.Inspector.Inspect(null).Relight.LastRun;
        Assert.True(run.Found && run.FixLoaded && run.GuardsApplied && run.FixAccepted);
        Assert.Equal("hooks installed=28/28 waited=0.345", run.FixHooks);

        rig.Uninstall();

        Assert.Equal(before, game.Snapshot());
    }

    [Fact]
    public void A_file_changed_by_someone_else_is_left_and_reported()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install();
        game.Files.File.WriteAllText(game.InGame("relight/LICENSES.txt"), "someone's own notes");

        Assert.Equal(RelightStatus.Damaged, rig.Inspector.Inspect(null).Relight.Status);
        var result = rig.Uninstall();

        Assert.Equal(ChangeOutcome.Incomplete, result.Outcome);
        Assert.Contains(result.Problems, p => p.Contains("relight/LICENSES.txt", StringComparison.Ordinal));
        Assert.Equal(FakeDll.Original(), game.Files.File.ReadAllBytes(game.InGame("binkw32.dll")));
        Assert.NotNull(rig.Journals.Read(game.GameFolder)); // kept, so it can be retried
    }

    [Fact]
    public void The_loader_being_removed_by_antivirus_is_seen_and_both_install_and_uninstall_recover()
    {
        var game = FakeGame.Create();
        var before = game.Snapshot();
        var rig = game.Rig();
        rig.Install();
        var installed = game.Snapshot();
        game.Files.File.Delete(game.InGame("binkw32.dll"));

        Assert.Equal(RelightStatus.Damaged, rig.Inspector.Inspect(null).Relight.Status);
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        Assert.Equal(installed, game.Snapshot());

        game.Files.File.Delete(game.InGame("binkw32.dll"));
        Assert.Equal(ChangeOutcome.Done, rig.Uninstall().Outcome);
        Assert.Equal(before, game.Snapshot());
    }

    [Fact]
    public void A_failed_write_rolls_the_whole_install_back()
    {
        var game = FakeGame.Create();
        var before = game.Snapshot();
        var rig = game.Rig();
        var plan = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "0.0.0-test");
        game.Payload.Replace("loader", FakeDll.RelightLoader(seed: 2)); // the payload no longer matches the plan

        var result = rig.Engine.Install(plan);

        Assert.Equal(ChangeOutcome.RolledBack, result.Outcome);
        Assert.Contains(result.Problems, p => p.Contains("not the ones in the plan", StringComparison.Ordinal));
        Assert.Equal(before, game.Snapshot());
        Assert.Null(rig.Journals.Read(game.GameFolder));

        // The copy of the saves made for this try stays (a saves copy is never deleted unasked), and no record points
        // at it: the failure says where it is and what removes it (M6 end-to-end, item 35).
        var copy = Assert.Single(rig.Removal.SavesBackups(game.GameFolder));
        Assert.Equal($"The copy of your saves made for this install is kept: {copy}. No record points at it now; 'relight uninstall --purge --delete-saves-backup' removes it (each failed try leaves one).", result.Problems[^1]);
    }

    [Fact]
    public void A_newer_relight_upgrades_in_place_and_keeps_the_original_before_values()
    {
        var game = FakeGame.Create();
        game.Files.File.WriteAllText(game.InGame("swkotor.ini"), FakeGame.Ini.Replace("V-Sync=1", "V-Sync=0", StringComparison.Ordinal));
        var before = game.Snapshot();
        var rig = game.Rig();
        rig.Install();

        game.Payload.Replace("loader", FakeDll.RelightLoader(seed: 2));
        Assert.Equal(RelightStatus.Installed, rig.Inspector.Inspect(null).Relight.Status);
        Assert.Equal(ChangeOutcome.Done, rig.Install(new InstallOptions(CrashFixes: false)).Outcome);

        Assert.Equal(FakeDll.RelightLoader(seed: 2), game.Files.File.ReadAllBytes(game.InGame("binkw32.dll")));
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=0\r\n", game.Files.File.ReadAllText(game.InGame("relight/relight.cfg")));
        Assert.Equal("0", rig.Journals.Read(game.GameFolder)!.Ops.Single(o => o.Key == "V-Sync").Before);
        rig.Uninstall();
        Assert.Equal(before, game.Snapshot());
    }

    [Fact]
    public void Files_without_a_record_are_recognised_and_can_be_removed()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install();
        game.Files.Directory.Delete(game.Environment.DataFolder, recursive: true); // the data folder is lost

        var state = rig.Inspector.Inspect(null);
        Assert.Equal(RelightStatus.Orphaned, state.Relight.Status);
        Assert.NotEmpty(rig.Planner.Plan(state, new InstallOptions(), "t").Refusals);

        var journal = rig.Engine.ForOrphan(state, "t");
        Assert.NotNull(journal);
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Remove(journal, false).Outcome);

        Assert.Equal(FakeDll.Original(), game.Files.File.ReadAllBytes(game.InGame("binkw32.dll")));
        Assert.False(game.Files.Directory.Exists(game.InGame("relight")));
        Assert.False(game.Files.File.Exists(game.InGame("relight_bink.dll")));
        Assert.Equal(RelightStatus.NotInstalled, rig.Inspector.Inspect(null).Relight.Status);
    }

    [Fact]
    public void Files_without_a_record_are_removed_even_with_another_build_of_the_graphics_fix()
    {
        // H-C30: installed by another Relight build that bundled another build of the fix, then the data folder was lost.
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install();
        game.Add("relight/k1-modern-driver-compatibility.asi", "another build of the graphics fix");
        game.Files.Directory.Delete(game.Environment.DataFolder, recursive: true);

        var state = rig.Inspector.Inspect(null);
        Assert.Equal(RelightStatus.Orphaned, state.Relight.Status);

        var result = rig.Engine.Remove(rig.Engine.ForOrphan(state, "t")!, false);

        Assert.Equal(ChangeOutcome.Done, result.Outcome);
        Assert.Empty(result.Problems);
        Assert.False(game.Files.Directory.Exists(game.InGame("relight")));
        Assert.Equal(FakeDll.Original(), game.Files.File.ReadAllBytes(game.InGame("binkw32.dll")));
    }

    [Fact]
    public void Saves_are_copied_out_before_the_first_install_and_kept_after_uninstall()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();

        rig.Install();
        var backup = rig.Journals.Read(game.GameFolder)!.SavesBackup;
        rig.Uninstall();

        Assert.NotNull(backup);
        Assert.Equal("save", game.Files.File.ReadAllText(game.Files.Path.Combine(backup, "000001 - Game1", "SAVEGAME.sav")));
    }

    [Fact]
    public void A_finished_copy_of_the_saves_is_never_replaced_by_a_later_one_of_the_same_name()
    {
        // H-C13: the clock set back (or two copies in one second) gives the same name; the older copy stays.
        var game = FakeGame.Create();
        game.Clock = new FixedClock();
        var rig = game.Rig();
        rig.Install();
        var first = rig.Journals.Read(game.GameFolder)!.SavesBackup!;
        rig.Uninstall();
        game.Files.File.WriteAllText(game.InGame("saves/000001 - Game1/SAVEGAME.sav"), "played on");

        rig.Install();

        var second = rig.Journals.Read(game.GameFolder)!.SavesBackup!;
        Assert.NotEqual(first, second);
        Assert.Equal("save", game.Files.File.ReadAllText(game.Files.Path.Combine(first, "000001 - Game1", "SAVEGAME.sav")));
        Assert.Equal("played on", game.Files.File.ReadAllText(game.Files.Path.Combine(second, "000001 - Game1", "SAVEGAME.sav")));
        Assert.Equal([first, second], rig.Removal.SavesBackups(game.GameFolder));
    }

    [Fact]
    public void The_backups_folder_and_the_names_of_the_saves_copies_are_pinned()
    {
        // Pins what the M5c refactor (one place for these names) must keep: where backups live, a copy's
        // name with its time, the next free name on a clash, the save fix's copy, and what purge keeps.
        var game = FakeGame.Create();
        game.Clock = new FixedClock();
        var rig = game.Rig();
        rig.Install();
        var backups = game.Files.Path.Combine(rig.Journals.FolderFor(game.GameFolder), "backups");
        var first = rig.Journals.Read(game.GameFolder)!.SavesBackup!;
        Assert.Equal(game.Files.Path.Combine(backups, "saves-20261213-120000"), first);
        Assert.Equal(game.Files.Path.Combine(backups, "binkw32.dll"), rig.Journals.BackupPath(game.GameFolder, "binkw32.dll"));
        Assert.Equal("incomplete-saves-", SavesCopies.UnfinishedPrefix);

        game.Add("relight/relight.log", "relight-loader 5 strikes=0 ui=on\r\nk1dc loaded\r\napplying\r\nmemfix applied 4/4 waited=3 ms\r\nsavefix applied mode=observe\r\ndone\r\nhealthy\r\nsavefix observed saves=2 hits=42 distinct=42 repeats=0 changed=0 refused=0\r\n\r\nexit\r\n");
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(SaveFix: SaveFixChoice.On), "t")).Outcome);
        var fix = game.Files.Path.Combine(backups, "saves-20261213-120000-before-save-fix");
        Assert.Equal([first, fix], rig.Removal.SavesBackups(game.GameFolder));
        var stay = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(SaveFix: SaveFixChoice.On), "t");
        Assert.Contains(stay.Notes, n => n.Contains($"The copy made before it was switched on is {fix}, made 2026-12-13 12:00 UTC;", StringComparison.Ordinal));

        rig.Uninstall();
        rig.Install();
        Assert.Equal(game.Files.Path.Combine(backups, "saves-20261213-120000-2"), rig.Journals.Read(game.GameFolder)!.SavesBackup);
        game.Files.Directory.CreateDirectory(game.Files.Path.Combine(backups, "incomplete-saves-20200101-000000"));
        rig.Uninstall();

        Assert.Equal(ChangeOutcome.Done, rig.Engine.Purge(game.GameFolder, deleteSavesBackup: false).Outcome);
        Assert.Equal([first, game.Files.Path.Combine(backups, "saves-20261213-120000-2"), fix], game.Files.Directory.EnumerateDirectories(backups).Order(StringComparer.Ordinal));
    }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);
    }

    [Fact]
    public void A_crash_at_any_moment_of_an_update_can_still_be_undone_exactly()
    {
        void Update(Rig rig, FakeGame game)
        {
            game.Payload.Replace("loader", FakeDll.RelightLoader(seed: 2));
            rig.Install(new InstallOptions(CrashFixes: false));
        }

        var count = 0;
        var probeGame = FakeGame.Create();
        var probe = probeGame.Rig();
        probe.Install();
        probe.Engine.Checkpoint = _ => count++;
        Update(probe, probeGame);
        Assert.True(count >= 5);

        for (var crashAt = 0; crashAt < count; crashAt++)
        {
            var game = FakeGame.Create();
            var before = game.Snapshot();
            var rig = game.Rig();
            rig.Install();
            var seen = 0;
            rig.Engine.Checkpoint = name => { if (seen++ == crashAt) { throw new SimulatedCrash(name); } };
            var crash = Assert.Throws<SimulatedCrash>(() => Update(rig, game));
            AssertGameCanStart(game, crash.Message);

            var fresh = game.Rig();
            var result = fresh.Uninstall();

            Assert.True(result.Outcome == ChangeOutcome.Done, $"crash at '{crash.Message}': {string.Join("; ", result.Problems)}");
            Assert.Equal(before, game.Snapshot());
        }
    }

    [Fact]
    public void A_failed_update_leaves_the_working_install_in_place()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install();
        var installed = game.Snapshot();
        var plan = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(CrashFixes: false), "t");
        game.Payload.Replace("k1dc", "damaged"u8.ToArray());
        game.Files.File.Delete(game.InGame("relight/k1-modern-driver-compatibility.asi"));
        plan = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t") with { Journal = plan.Journal };

        var result = rig.Engine.Install(plan);

        Assert.Equal(ChangeOutcome.Incomplete, result.Outcome);
        Assert.Contains(result.Problems, p => p.Contains("left in place", StringComparison.Ordinal));
        Assert.Equal(FakeDll.RelightLoader(), game.Files.File.ReadAllBytes(game.InGame("binkw32.dll")));
        Assert.NotNull(rig.Journals.Read(game.GameFolder));
        var expected = new Dictionary<string, string>(installed); // everything as installed, but the file that was deleted
        expected.Remove(game.InGame("relight/k1-modern-driver-compatibility.asi"));
        Assert.Equal(expected, game.Snapshot());
    }

    [Fact]
    public void A_failed_repair_of_the_kept_original_puts_the_games_own_library_back()
    {
        // H-C2: relight_bink.dll is gone (an antivirus, a cleaner); the repair that writes it again fails. The
        // loader must not stay without the file it passes every call on to: the game could not start.
        using var noPauses = AtomicFile.WithoutRetryPauses();
        var game = FakeGame.Create();
        game.Rig().Install();
        game.Files.File.Delete(game.InGame("relight_bink.dll"));
        var faults = new Faults { Mode = FaultMode.IOError };
        faults.Watcher = (number, what) =>
        {
            if (faults.At is null && what.Contains("relight_bink.dll", StringComparison.Ordinal))
            {
                faults.At = number; // the file is held by another program from now on
            }
        };
        var rig = game.Rig(faults);
        var plan = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t");
        Assert.Empty(plan.Refusals);

        var result = rig.Engine.Install(plan);

        Assert.NotNull(faults.Fired);
        Assert.Equal(ChangeOutcome.Incomplete, result.Outcome);
        Assert.Equal(FakeDll.Original(), game.Files.File.ReadAllBytes(game.InGame("binkw32.dll")));
        Assert.Contains(result.Problems, p => p.Contains("relight uninstall", StringComparison.Ordinal) && p.Contains("game's own", StringComparison.Ordinal));
        Assert.DoesNotContain(result.Problems, p => p.Contains("left in place", StringComparison.Ordinal));
        Assert.NotNull(game.Rig().Journals.Read(game.GameFolder));

        faults.Heal();
        Assert.Equal(ChangeOutcome.Done, game.Rig().Uninstall().Outcome);
        Assert.Equal(FakeDll.Original(), game.Files.File.ReadAllBytes(game.InGame("binkw32.dll")));
        Assert.False(game.Files.File.Exists(game.InGame("relight_bink.dll")));
    }

    [Fact]
    public void A_repair_while_the_settings_file_is_locked_keeps_the_record_of_what_install_changed()
    {
        var game = FakeGame.Create();
        var ini = game.InGame("swkotor.ini");
        game.Files.File.WriteAllText(ini, FakeGame.Ini.Replace("V-Sync=1", "V-Sync=0", StringComparison.Ordinal));
        var before = game.Snapshot();
        var rig = game.Rig();
        rig.Install();
        game.Files.File.SetAttributes(ini, FileAttributes.ReadOnly);
        game.SteamVerify();

        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        Assert.Equal("0", rig.Journals.Read(game.GameFolder)!.Ops.Single(o => o.Key == "V-Sync").Before);

        // Kept records are shown as already in place, so a second install has nothing to do; also when the
        // file is gone and the record cannot be compared with it.
        var again = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t");
        Assert.Contains(again.Steps, s => s.Text == "Keep the record of V-Sync in swkotor.ini" && s.AlreadyDone);
        Assert.True(again.NothingToDo);
        var text = game.Files.File.ReadAllBytes(ini);
        game.Files.File.SetAttributes(ini, FileAttributes.Normal);
        game.Files.File.Delete(ini);
        var gone = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t");
        Assert.Contains(gone.Steps, s => s.Text == "Keep the record of V-Sync in swkotor.ini" && s.AlreadyDone);
        Assert.True(gone.NothingToDo);
        game.Files.File.WriteAllBytes(ini, text);

        game.Files.File.SetAttributes(ini, FileAttributes.Normal);
        Assert.Equal(ChangeOutcome.Done, rig.Uninstall().Outcome);
        Assert.Equal(before, game.Snapshot());
    }

    [Theory]
    [InlineData("\"target\": \"relight/relight.cfg\"", "\"target\": \"../../outside.txt\"")]
    [InlineData("\"target\": \"relight/relight.cfg\"", "\"target\": \"swkotor.exe\"")]
    [InlineData("\"target\": \"swkotor.ini\"", "\"target\": \"../other.ini\"")]
    [InlineData("\"gamePath\": \"", "\"gamePath\": \"/somewhere/else")]
    public void A_journal_that_names_anything_but_relights_own_files_is_not_believed(string find, string replace)
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install();
        var path = game.Files.AllFiles.Single(f => f.EndsWith("journal.json", StringComparison.Ordinal));
        var text = game.Files.File.ReadAllText(path);
        Assert.Contains(find, text, StringComparison.Ordinal);
        game.Files.File.WriteAllText(path, text.Replace(find, replace, StringComparison.Ordinal));
        var tampered = game.Snapshot();

        Assert.Throws<InvalidDataException>(() => rig.Journals.Read(game.GameFolder));
        var state = rig.Inspector.Inspect(null);
        Assert.Equal(RelightStatus.Damaged, state.Relight.Status);
        Assert.NotEmpty(rig.Planner.Plan(state, new InstallOptions(), "t").Refusals);
        Assert.Equal(tampered, game.Snapshot());
    }

    [Fact]
    public void Removing_files_without_a_record_leaves_the_players_own_fix_settings_alone()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install();
        game.Add("K1DriverCompat.ini", "could be the player's own");
        game.Add("relight/relight.log", "relight-loader 1\r\ndone\r\n");
        game.Files.Directory.Delete(game.Environment.DataFolder, recursive: true);

        var state = rig.Inspector.Inspect(null);
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Remove(rig.Engine.ForOrphan(state, "t")!, false).Outcome);

        Assert.True(game.Files.File.Exists(game.InGame("K1DriverCompat.ini")));
        Assert.False(game.Files.Directory.Exists(game.InGame("relight")));
    }

    public static TheoryData<string, FakeGameOptions, string> Refusals => new()
    {
        { "unknown exe", new FakeGameOptions { Exe = FakeExeChoice.Unknown }, "not Steam's own" },
        { "not Steam's exe", new FakeGameOptions { Exe = FakeExeChoice.Clean }, "not Steam's own" },
        { "game running", new FakeGameOptions { Running = true }, "running" },
        { "KMRP present", new FakeGameOptions { Kmrp = true }, "KMRP" },
        { "standalone fix present", new FakeGameOptions { AsiLoader = true }, "two copies" },
        { "another proxy", new FakeGameOptions { ForeignProxy = true }, "another mod's loader" },
    };

    [Theory]
    [MemberData(nameof(Refusals))]
    public void Install_refuses_and_touches_nothing(string name, FakeGameOptions options, string reason)
    {
        var game = FakeGame.Create(options);
        var before = game.Snapshot();
        var rig = game.Rig();

        var plan = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t");

        Assert.True(plan.Refusals.Count > 0, name);
        Assert.Contains(plan.Refusals, r => r.Contains(reason, StringComparison.OrdinalIgnoreCase));
        Assert.Null(plan.Journal);
        Assert.Throws<InvalidOperationException>(() => rig.Engine.Install(plan));
        Assert.Equal(before, game.Snapshot());
        Assert.DoesNotContain(game.Files.AllFiles, f => f.StartsWith(game.Environment.DataFolder, StringComparison.Ordinal));
    }

    [Fact]
    public void Install_accepts_the_steam_games_video_library_with_the_real_loader()
    {
        // The first PC test (2026-12-13): the real game's binkw32.dll has 85 exports and the
        // loader passed on only 57, so install refused. With the built loader as the payload, a
        // library exporting exactly the names in tests/contract/binkw32-exports.txt is accepted.
        var path = Path.Combine(RepoPaths.Root, "artifacts", "payload", "binkw32.dll");
        Assert.SkipUnless(File.Exists(path), "The loader is not built (eng/native.ps1 builds it; eng/verify.ps1 runs that first).");
        var game = FakeGame.Create();
        game.Payload.Replace("loader", File.ReadAllBytes(path));
        game.Files.File.WriteAllBytes(game.InGame("binkw32.dll"), FakeDll.Build([.. PeExportTable.GameBinkContract().Select(e => e.Name)], null));

        var plan = game.Rig().Planner.Plan(game.Rig().Inspector.Inspect(null), new InstallOptions(), "t");

        Assert.Empty(plan.Refusals);
        Assert.NotNull(plan.Journal);
    }

    [Fact]
    public void Install_refuses_a_video_library_it_does_not_fully_cover_or_cannot_read()
    {
        var odd = FakeGame.Create();
        string[] brandNew = ["_BinkBrandNew@4", "_RADNew@8", "_YUV_blit_new@52", "_radnew@4", "_BinkLast@0"];
        odd.Files.File.WriteAllBytes(odd.InGame("binkw32.dll"), FakeDll.Build([.. FakeDll.BinkExports, .. brandNew], null));
        var plan = odd.Rig().Planner.Plan(odd.Rig().Inspector.Inspect(null), new InstallOptions(), "t");
        // Every name is listed, not the first three (the first PC test showed three of 28).
        var refusal = Assert.Single(plan.Refusals, r => r.Contains("does not pass on", StringComparison.Ordinal));
        Assert.All(brandNew, name => Assert.Contains(name, refusal, StringComparison.Ordinal));

        var junk = FakeGame.Create();
        junk.Files.File.WriteAllText(junk.InGame("binkw32.dll"), "not a dll");
        Assert.Contains(junk.Rig().Planner.Plan(junk.Rig().Inspector.Inspect(null), new InstallOptions(), "t").Refusals, r => r.Contains("not a 32-bit", StringComparison.Ordinal));

        var gone = FakeGame.Create();
        gone.Files.File.Delete(gone.InGame("binkw32.dll"));
        Assert.Contains(gone.Rig().Planner.Plan(gone.Rig().Inspector.Inspect(null), new InstallOptions(), "t").Refusals, r => r.Contains("missing", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Uninstall_writes_nothing_in_the_game_folder_before_the_video_library_is_back(bool playerChangedTheSettings)
    {
        // Rule 4: undo puts the video library back FIRST. The settings file was written before it when it could go
        // back whole (M6 end-to-end bug 6).
        var game = FakeGame.Create();
        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install(new InstallOptions(Resolution: ResolutionChoice.Native)).Outcome);
        var ini = game.InGame("swkotor.ini");
        if (playerChangedTheSettings)
        {
            game.Files.File.WriteAllText(ini, game.Files.File.ReadAllText(ini).Replace("V-Sync=1", "V-Sync=0", StringComparison.Ordinal));
        }

        var installed = game.Files.File.ReadAllText(ini);
        Assert.Contains("Width=1920", installed, StringComparison.Ordinal);
        var seen = new List<string>();
        rig.Engine.Checkpoint = name =>
        {
            seen.Add(name);
            if (name is "removing" or "undo binkw32.dll")
            {
                Assert.Equal(installed, game.Files.File.ReadAllText(ini));   // not written yet
            }

            if (name == "undo binkw32.dll")
            {
                Assert.Equal(FakeDll.Original(), game.Files.File.ReadAllBytes(game.InGame("binkw32.dll")));
            }
        };

        var result = rig.Uninstall();

        Assert.Equal(ChangeOutcome.Done, result.Outcome);
        Assert.Equal(["removing", "undo binkw32.dll"], seen.Take(2));
        Assert.StartsWith("Put the game's own binkw32.dll back", result.Done[0], StringComparison.Ordinal);
        Assert.DoesNotContain("Width=1920", game.Files.File.ReadAllText(ini), StringComparison.Ordinal);
    }

    [Fact]
    public void Install_refuses_a_build_without_the_loader_and_two_copies_of_the_game()
    {
        var dev = FakeGame.Create();
        dev.Payload.Complete = false;
        Assert.Contains(dev.Rig().Planner.Plan(dev.Rig().Inspector.Inspect(null), new InstallOptions(), "t").Refusals, r => r.Contains("developer build", StringComparison.Ordinal));

        var two = FakeGame.Create(new FakeGameOptions { SecondLibrary = true });
        two.Files.AddFile(two.Files.Path.Combine(two.SteamRoot, "steamapps", "appmanifest_32370.acf"), new("\"AppState\"\n{\n\t\"installdir\"\t\t\"swkotor\"\n}\n"));
        two.Files.AddFile(two.Files.Path.Combine(two.SteamRoot, "steamapps", "common", "swkotor", "swkotor.exe"), new("x"));
        var state = two.Rig().Inspector.Inspect(null);
        Assert.True(state.Location.Ambiguous);
        Assert.Contains(two.Rig().Planner.Plan(state, new InstallOptions(), "t").Refusals, r => r.Contains("--game-dir", StringComparison.Ordinal));
    }

    [Fact]
    public void A_missing_or_read_only_settings_file_is_skipped_with_a_note()
    {
        var none = FakeGame.Create(new FakeGameOptions { Ini = false });
        var plan = none.Rig().Planner.Plan(none.Rig().Inspector.Inspect(null), new InstallOptions(), "t");
        Assert.Empty(plan.Refusals);
        Assert.Contains(plan.Notes, n => n.Contains("does not exist yet", StringComparison.Ordinal));
        Assert.DoesNotContain(plan.Journal!.Ops, o => o.Kind == OpKind.IniKey);

        var locked = FakeGame.Create();
        var before = locked.Files.File.ReadAllBytes(locked.InGame("swkotor.ini"));
        locked.Files.File.SetAttributes(locked.InGame("swkotor.ini"), FileAttributes.ReadOnly);
        var rig = locked.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        Assert.Equal(before, locked.Files.File.ReadAllBytes(locked.InGame("swkotor.ini")));
        Assert.True(locked.Files.File.GetAttributes(locked.InGame("swkotor.ini")).HasFlag(FileAttributes.ReadOnly));
    }

    [Fact]
    public void A_setting_that_could_not_be_written_is_not_reported_as_done()
    {
        // H-C8: the settings file became read-only after an install that changed it; a repair keeps the record
        // but cannot write, and must not say it set the value.
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install(new InstallOptions(Resolution: ResolutionChoice.Exact, Size: new ScreenSize(1920, 1200)));
        var ini = game.InGame("swkotor.ini");
        game.Files.File.WriteAllText(ini, game.Files.File.ReadAllText(ini).Replace("Width=1920", "Width=800", StringComparison.Ordinal));
        game.Files.File.SetAttributes(ini, FileAttributes.ReadOnly);

        var result = rig.Install();

        Assert.Equal(ChangeOutcome.Done, result.Outcome);
        Assert.Contains("Width=800", game.Files.File.ReadAllText(ini), StringComparison.Ordinal);
        Assert.DoesNotContain(result.Done, d => d.Contains("Width", StringComparison.Ordinal));
    }

    [Fact]
    public void A_journal_from_a_newer_relight_is_not_touched()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install();
        rig.Journals.Write(rig.Journals.Read(game.GameFolder)! with { Schema = Journal.CurrentSchema + 1 });

        var state = rig.Inspector.Inspect(null);

        Assert.Equal(RelightStatus.Damaged, state.Relight.Status);
        Assert.Contains(rig.Planner.Plan(state, new InstallOptions(), "t").Refusals, r => r.Contains("newer Relight", StringComparison.Ordinal));
    }

    /// <summary>
    /// The rule that keeps the game startable at every instant: binkw32.dll is either the game's own
    /// file, or Relight's loader with the game's own file kept beside it.
    /// </summary>
    private static void AssertGameCanStart(FakeGame game, string moment)
    {
        var reader = game.Rig().Reader;
        var bink = reader.ReadBink(game.GameFolder);
        var kept = reader.Describe(game.InGame("relight_bink.dll"));
        Assert.True(
            bink.Kind == BinkKind.Original || (bink.Kind == BinkKind.RelightProxy && kept.Kind == BinkKind.Original),
            $"after a crash at '{moment}': binkw32.dll is {bink.Kind}, relight_bink.dll is {kept.Kind}");
    }
}
