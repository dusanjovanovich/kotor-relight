using System.Text.Json;
using Relight.TestKit;

namespace Relight.Cli.Tests;

public class BehaviourTests
{
    private const char Escape = '\u001b';

    [Fact]
    public async Task Exit_codes_follow_the_one_table()
    {
        Assert.Equal(0, (await CliRunner.Run(FakeGame.Create(), [])).ExitCode);
        Assert.Equal(0, (await CliRunner.Run(FakeGame.Create(), ["status"])).ExitCode);
        Assert.Equal(0, (await CliRunner.Run(FakeGame.Create(), ["doctor"])).ExitCode);
        Assert.Equal(1, (await CliRunner.Run(FakeGame.Create(new FakeGameOptions { Kmrp = true }), ["doctor"])).ExitCode);
        Assert.Equal(2, (await CliRunner.Run(FakeGame.Create(), ["nonsense"])).ExitCode);
        Assert.Equal(2, (await CliRunner.Run(FakeGame.Create(), ["status", "--bogus"])).ExitCode);
    }

    [Fact]
    public async Task Status_json_is_valid_and_complete()
    {
        var game = FakeGame.Create(new FakeGameOptions { Kmrp = true });

        var result = await CliRunner.Run(game, ["status", "--json"]);

        using var json = JsonDocument.Parse(result.Out);
        var root = json.RootElement;
        Assert.Equal(2, root.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("status", root.GetProperty("command").GetString());
        var state = root.GetProperty("result");
        Assert.True(state.GetProperty("location").GetProperty("found").GetBoolean());
        Assert.Equal("Known", state.GetProperty("exe").GetProperty("kind").GetString());
        Assert.Equal("steam", state.GetProperty("exe").GetProperty("buildId").GetString());
        Assert.Contains(state.GetProperty("components").EnumerateArray(), c => c.GetProperty("id").GetString() == "kmrp");
        Assert.DoesNotContain(Escape, result.Out);
    }

    [Fact]
    public async Task Doctor_json_lists_every_check_with_a_status()
    {
        var result = await CliRunner.Run(FakeGame.Create(), ["doctor", "--json"]);

        using var json = JsonDocument.Parse(result.Out);
        var checks = json.RootElement.GetProperty("result").GetProperty("checks");
        Assert.Equal(19, checks.GetArrayLength());
        Assert.All(checks.EnumerateArray(), c => Assert.Equal(c.GetProperty("id").GetString() is "last-run" or "graphics-card" ? "Skip" : "Pass", c.GetProperty("status").GetString()));
        Assert.True(json.RootElement.GetProperty("result").GetProperty("healthy").GetBoolean());
    }

    [Theory]
    [InlineData("install", "--yes")]
    [InlineData("uninstall", "--yes")]
    [InlineData("restore", "--yes")]
    [InlineData("run", "--resolution", "1920x1200", "--yes")]
    public async Task An_elevated_run_is_refused_with_exit_3_and_plain_advice(params string[] args)
    {
        // M5e A1: an elevated run may write its record to another profile (Windows 11 Administrator protection).
        var game = FakeGame.Create();
        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--yes"])).ExitCode);
        var before = game.Snapshot();
        game.Token.Elevation = Relight.Core.Ports.TokenElevation.Full;

        var result = await CliRunner.Run(game, args);

        Assert.Equal(3, result.ExitCode);
        Assert.Contains("not-as-administrator terminal", result.Out + result.Error, StringComparison.Ordinal);
        Assert.Equal(before, game.Snapshot());
        Assert.Empty(game.Launcher.Started);
    }

    [Fact]
    public async Task Game_dir_option_works_before_or_after_the_command()
    {
        var game = FakeGame.Create(new FakeGameOptions { NoSteam = true });

        Assert.Contains("Given with --game-dir", (await CliRunner.Run(game, ["status", "--game-dir", game.GameFolder])).Out, StringComparison.Ordinal);
        Assert.Contains("Given with --game-dir", (await CliRunner.Run(game, ["--game-dir", game.GameFolder, "status"])).Out, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Colour_is_used_only_on_a_terminal_and_can_be_turned_off()
    {
        Assert.Contains(Escape, (await CliRunner.Run(FakeGame.Create(), ["doctor"], terminal: true)).Out);
        Assert.DoesNotContain(Escape, (await CliRunner.Run(FakeGame.Create(), ["doctor"], terminal: false)).Out);
        Assert.DoesNotContain(Escape, (await CliRunner.Run(FakeGame.Create(), ["doctor", "--no-color"], terminal: true)).Out);

        var noColor = FakeGame.Create();
        noColor.Environment.Variables["NO_COLOR"] = "1";
        Assert.DoesNotContain(Escape, (await CliRunner.Run(noColor, ["doctor"], terminal: true)).Out);

        var dumb = FakeGame.Create();
        dumb.Environment.Variables["TERM"] = "dumb";
        Assert.DoesNotContain(Escape, (await CliRunner.Run(dumb, ["doctor"], terminal: true)).Out);
    }

    [Fact]
    public async Task A_console_that_cannot_show_escape_codes_gets_plain_output_and_its_mode_back()
    {
        // M5c/X5: a console with escape codes off (the classic console host, "Use legacy console") would show them as
        // text. Relight asks the console first; when it says no, the output is plain, as with --no-color.
        var game = FakeGame.Create();
        game.Escapes.Answer = false;

        var result = await CliRunner.Run(game, ["doctor"], terminal: true);

        Assert.DoesNotContain(Escape, result.Out);
        Assert.DoesNotContain(result.Out, c => c > 127);
        Assert.Equal(1, game.Escapes.Asked);
        Assert.Equal(1, game.Escapes.Restored); // the console's mode is the shell's too: put back at the end of the run
    }

    [Fact]
    public async Task The_console_is_asked_only_when_colour_is_wanted_and_its_mode_is_put_back_after_every_run()
    {
        var game = FakeGame.Create();

        Assert.Contains(Escape, (await CliRunner.Run(game, ["doctor"], terminal: true)).Out);
        Assert.Equal((1, 1), (game.Escapes.Asked, game.Escapes.Restored));

        Assert.DoesNotContain(Escape, (await CliRunner.Run(game, ["doctor"], terminal: false)).Out);
        Assert.DoesNotContain(Escape, (await CliRunner.Run(game, ["doctor", "--no-color"], terminal: true)).Out);
        Assert.Equal((1, 3), (game.Escapes.Asked, game.Escapes.Restored));

        // Tests, snapshots and screenshots force colour: they never ask the console.
        game.Escapes.Answer = false;
        Assert.Contains(Escape, (await CliRunner.Run(game, ["doctor"], forceColor: true)).Out);
        Assert.Equal(1, game.Escapes.Asked);

        // A run that fails in a way Relight did not expect puts the mode back too.
        game.Lock.Fault = new InvalidOperationException("thought impossible");
        Assert.Equal(70, (await CliRunner.Run(game, ["install", "--yes"], terminal: true)).ExitCode);
        Assert.Equal(5, game.Escapes.Restored);
    }

    [Fact]
    public async Task Compatibility_flags_of_another_kind_are_shown_as_such_and_install_refuses_with_advice()
    {
        // docs/safety.md rule 1: a registry value Relight cannot read is neither "(none)" nor written over.
        var game = FakeGame.Create();
        game.Registry.SetOtherKind(Relight.Core.Changes.GameFiles.LayersKey, game.InGame("swkotor.exe"));
        var before = game.Snapshot();

        Assert.Contains("(another kind of registry value: not read, left alone)", (await CliRunner.Run(game, ["status"])).Out, StringComparison.Ordinal);
        var install = await CliRunner.Run(game, ["install", "--yes"]);

        Assert.Equal(3, install.ExitCode);
        var said = string.Join(' ', (install.Out + install.Error).Split([' ', '\n'], StringSplitOptions.RemoveEmptyEntries)); // wrapped at 100 columns
        Assert.Contains("another kind of registry value", said, StringComparison.Ordinal);
        Assert.Contains("Registry Editor", said, StringComparison.Ordinal);
        Assert.Equal(before, game.Snapshot());
    }

    [Fact]
    public async Task Plain_output_is_plain_ascii_apart_from_paths()
    {
        foreach (var args in new string[][] { [], ["status"], ["doctor"], ["about"] })
        {
            var result = await CliRunner.Run(FakeGame.Create(), args);
            Assert.DoesNotContain(result.Out, c => c > 127);
        }
    }

    [Fact]
    public async Task Every_command_shown_on_the_start_screen_really_exists()
    {
        var home = await CliRunner.Run(FakeGame.Create(), []);
        var commands = home.Out.Split('\n')
            .Select(line => line.Trim())
            .Where(line => line.StartsWith("$ ", StringComparison.Ordinal) && line.Contains("relight ", StringComparison.Ordinal))
            .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries)[2])
            .Distinct()
            .ToList();

        Assert.Equal(["doctor", "install", "--help"], commands);
        Assert.Contains("$ .\\relight doctor", home.Out, StringComparison.Ordinal); // on Windows, the form PowerShell needs
        var elsewhere = FakeGame.Create();
        elsewhere.Environment.IsWindows = false;
        Assert.Contains("$ relight doctor", (await CliRunner.Run(elsewhere, [])).Out, StringComparison.Ordinal);
        foreach (var command in commands)
        {
            Assert.NotEqual(2, (await CliRunner.Run(FakeGame.Create(), [command])).ExitCode);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Commands_change_nothing_in_the_game_folder_and_write_only_their_log(bool installed)
    {
        // Rule 2. M5c/T4: this ran on a game with nothing installed only, and without verify. Now also on a game with
        // Relight installed, widescreen on and a start behind it (where the reading commands have the most to read),
        // every reading command in both its forms, and each must finish (a crash would also "change nothing").
        var game = FakeGame.Create(installed ? null : new FakeGameOptions { Kmrp = true });
        if (installed)
        {
            Assert.Equal(0, (await CliRunner.Run(game, ["install", "--resolution", "native", "--yes"])).ExitCode);
            game.Played(LoaderLogBuilder.V9().Wide("1920x1200").HudPinned().Healthy().NulGuardCounts(1, 67, 67).Exit(95000));
        }

        var before = game.Snapshot(); // files, folders and the registry outside Relight's data folder
        var files = game.Files.AllFiles.ToDictionary(f => f, f => Convert.ToHexString(game.Files.File.ReadAllBytes(f)));

        foreach (var args in new string[][] { [], ["status"], ["status", "--json"], ["doctor"], ["doctor", "--json"], ["verify"], ["verify", "--json"], ["about"], ["about", "--json"], ["about", "--licenses"], ["--help"], ["--version"] })
        {
            var exit = (await CliRunner.Run(game, args)).ExitCode;
            Assert.True(exit is 0 or 1, $"relight {string.Join(' ', args)}: exit {exit}"); // 1: a check that failed, never a fault (70)
        }

        Assert.Equal(before, game.Snapshot());
        // The tool's own daily log, and nothing else: one file, new or (after an install earlier that day) longer.
        var logs = game.Files.Path.Combine(game.Environment.DataFolder, "logs");
        var touched = game.Files.AllFiles.Where(f => !files.TryGetValue(f, out var was) || was != Convert.ToHexString(game.Files.File.ReadAllBytes(f))).ToList();
        var log = Assert.Single(touched);
        Assert.StartsWith(logs, log, StringComparison.Ordinal);
        Assert.Empty(files.Keys.Except(game.Files.AllFiles)); // and nothing gone, in Relight's data folder either
    }

    [Fact]
    public async Task Only_a_command_that_changes_something_claims_the_data_folder()
    {
        // Final M5e safety L4, differential F6: a folder named by RELIGHT_HOME is created and marked as Relight's only
        // by a command that changes something, after the yes; status, doctor, verify, about and report never do.
        var game = FakeGame.Create(new FakeGameOptions { Kmrp = true });
        var report = game.Files.Path.Combine(game.Root, "report.zip");
        foreach (var args in new string[][] { [], ["status"], ["status", "--json"], ["doctor"], ["verify"], ["about"], ["report", "--output", report], ["install", "--yes"], ["uninstall", "--yes"] })
        {
            await CliRunner.Run(game, args);
        }

        Assert.Equal(0, game.Environment.Claims); // install was refused (KMRP), uninstall had nothing to do

        var plain = FakeGame.Create();
        Assert.Equal(0, (await CliRunner.Run(plain, ["install", "--dry-run"])).ExitCode);
        Assert.Equal(0, plain.Environment.Claims);
        Assert.Equal(0, (await CliRunner.Run(plain, ["install", "--yes"])).ExitCode);
        Assert.Equal(1, plain.Environment.Claims);
        Assert.Equal(0, (await CliRunner.Run(plain, ["uninstall", "--yes"])).ExitCode);
        Assert.Equal(2, plain.Environment.Claims);
    }

    [Fact]
    public async Task A_log_that_cannot_be_written_does_not_break_the_command()
    {
        var game = FakeGame.Create();
        game.Files.AddFile(game.Environment.DataFolder, new System.IO.Abstractions.TestingHelpers.MockFileData("a file where the folder should be"));

        Assert.Equal(0, (await CliRunner.Run(game, ["status"])).ExitCode);
    }

    [Fact]
    public async Task Nothing_is_changed_without_a_yes()
    {
        foreach (var (args, typed, exit) in new (string[] Args, string? Typed, int Exit)[]
        {
            (["install"], null, 3),                     // no terminal to ask at
            (["install", "--no-input"], "y\n", 3),      // told not to ask
            (["install", "--json"], "y\n", 3),          // a script must say --yes
            (["install"], "n\n", 130),                  // asked, answered no
            (["install"], "\n", 130),                   // asked, just pressed Enter
            (["install"], "yes please\n", 130),         // only y or yes counts
            (["install", "--dry-run"], null, 0),
            (["install", "--dry-run", "--yes"], null, 0),
        })
        {
            var game = FakeGame.Create();
            var before = game.Snapshot();

            var result = await CliRunner.Run(game, args, typed: typed);

            Assert.Equal(exit, result.ExitCode);
            Assert.Equal(before, game.Snapshot());
            Assert.DoesNotContain(game.Files.AllFiles, f => f.Contains("journal", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task The_question_goes_to_stderr_and_y_or_yes_is_a_yes()
    {
        foreach (var typed in new[] { "y\n", "Y\n", " yes \n", "YES\n" })
        {
            var game = FakeGame.Create();

            var result = await CliRunner.Run(game, ["install"], typed: typed);

            Assert.Equal(0, result.ExitCode);
            Assert.Contains("Proceed? [y/N]", result.Error, StringComparison.Ordinal);
            Assert.DoesNotContain("Proceed?", result.Out, StringComparison.Ordinal);
            Assert.True(game.Rig().Inspector.Inspect(null).RelightInstalled);
        }
    }

    [Fact]
    public async Task Install_verify_uninstall_through_the_command_line_ends_byte_identical()
    {
        var game = FakeGame.Create();
        var before = game.Snapshot();

        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--yes"])).ExitCode);
        Assert.Equal(0, (await CliRunner.Run(game, ["verify"])).ExitCode);
        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--yes"])).ExitCode);   // again: nothing to do
        Assert.Equal(0, (await CliRunner.Run(game, ["doctor"])).ExitCode);
        Assert.Equal(0, (await CliRunner.Run(game, ["uninstall", "--yes"])).ExitCode);
        Assert.Equal(0, (await CliRunner.Run(game, ["uninstall", "--yes"])).ExitCode); // again: nothing to do

        Assert.Equal(before, game.Snapshot());
        Assert.Equal(1, (await CliRunner.Run(game, ["verify"])).ExitCode);
    }

    [Fact]
    public async Task Change_commands_report_as_json()
    {
        var game = FakeGame.Create();

        var dry = await CliRunner.Run(game, ["install", "--dry-run", "--json"]);
        using (var json = JsonDocument.Parse(dry.Out))
        {
            Assert.Equal("install", json.RootElement.GetProperty("command").GetString());
            Assert.Equal("dry-run", json.RootElement.GetProperty("result").GetProperty("outcome").GetString());
            Assert.True(json.RootElement.GetProperty("result").GetProperty("plan").GetArrayLength() >= 7);
        }

        var done = await CliRunner.Run(game, ["install", "--yes", "--json"]);
        using (var json = JsonDocument.Parse(done.Out))
        {
            Assert.Equal("done", json.RootElement.GetProperty("result").GetProperty("outcome").GetString());
            Assert.NotEqual(0, json.RootElement.GetProperty("result").GetProperty("done").GetArrayLength());
        }

        var status = await CliRunner.Run(game, ["status", "--json"]);
        using (var json = JsonDocument.Parse(status.Out))
        {
            var result = json.RootElement.GetProperty("result");
            Assert.Equal("Installed", result.GetProperty("relight").GetProperty("status").GetString());
            Assert.Equal("RelightProxy", result.GetProperty("bink").GetProperty("kind").GetString());
            Assert.Equal(64, result.GetProperty("bink").GetProperty("sha256").GetString()!.Length);
        }

        var verify = await CliRunner.Run(game, ["verify", "--json"]);
        using (var json = JsonDocument.Parse(verify.Out))
        {
            Assert.True(json.RootElement.GetProperty("result").GetProperty("healthy").GetBoolean());
        }

        var refused = await CliRunner.Run(FakeGame.Create(new FakeGameOptions { Running = true }), ["install", "--yes", "--json"]);
        Assert.Equal(3, refused.ExitCode);
        using (var json = JsonDocument.Parse(refused.Out))
        {
            Assert.Equal("refused", json.RootElement.GetProperty("result").GetProperty("outcome").GetString());
            Assert.Contains("running", json.RootElement.GetProperty("result").GetProperty("refusals")[0].GetString(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_second_relight_at_the_same_time_is_refused()
    {
        var game = FakeGame.Create();
        game.Lock.Busy = true;
        var before = game.Snapshot();

        var result = await CliRunner.Run(game, ["install", "--yes"]);

        Assert.Equal(3, result.ExitCode);
        Assert.Contains("Another Relight", result.Error, StringComparison.Ordinal);
        Assert.Equal(before, game.Snapshot());
    }

    [Fact]
    public async Task A_step_that_joins_the_plan_while_the_question_is_on_screen_stops_the_command()
    {
        // H-C32 (rule 3): the look after the yes compares the whole plan, not only the recorded changes. Here a
        // start of the game dies meanwhile, so a crash-guard reset would join the plan unseen.
        var game = FakeGame.Create();
        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--yes"])).ExitCode);
        var before = game.Snapshot();
        game.Lock.OnAcquire = () => game.Add("relight/relight.log", "relight-loader 5 strikes=0 ui=on\r\napplying\r\n");
        var result = await CliRunner.Run(game, ["install", "--save-fix", "observe", "--yes"]);

        Assert.Equal(3, result.ExitCode);
        Assert.Contains("changed while the question was on screen", result.Out, StringComparison.Ordinal);
        before[game.InGame("relight/relight.log")] = game.Snapshot()[game.InGame("relight/relight.log")];
        Assert.Equal(before, game.Snapshot()); // nothing changed but the log the game wrote
    }

    [Fact]
    public async Task A_carried_compatibility_value_changed_while_the_question_is_on_screen_stops_the_install()
    {
        // PR #13 note a: a change carried over from an install under another name of the folder (a junction) is applied
        // with its recorded value, so the player's edit of that value while the question was open went unseen: here a mode
        // is added beside the flag, so every step still reads "already so" and only the value itself tells.
        var game = FakeGame.Create();
        var junction = game.Files.Path.Combine(game.Root, "Games", "swkotor");
        game.Folders.Links[junction] = game.GameFolder;
        var rig = game.Rig();
        Assert.Equal(Relight.Core.Changes.ChangeOutcome.Done, rig.Install().Outcome);
        var name = game.Files.Path.Combine(junction, "swkotor.exe");
        var journal = rig.Journals.Read(game.GameFolder)!;
        rig.Journals.Write(journal with { Ops = [.. journal.Ops.Select(o => o.Kind is Relight.Core.Changes.OpKind.RegistryToken or Relight.Core.Changes.OpKind.RegistryTokenRemoved ? o with { Target = name } : o)] });
        game.Registry.Set(Relight.Core.Changes.GameFiles.LayersKey, name, game.Registry.ReadString(Relight.Core.Changes.GameFiles.LayersKey, game.InGame("swkotor.exe"))!);
        game.Lock.OnAcquire = () => game.Registry.Set(Relight.Core.Changes.GameFiles.LayersKey, name, "~ HIGHDPIAWARE RUNASADMIN");
        var before = game.Snapshot();

        var result = await CliRunner.Run(game, ["install", "--save-fix", "observe", "--yes"]);

        Assert.Equal(3, result.ExitCode);
        Assert.Contains("changed while the question was on screen", result.Out, StringComparison.Ordinal);
        Assert.Equal("~ HIGHDPIAWARE RUNASADMIN", game.Registry.ReadString(Relight.Core.Changes.GameFiles.LayersKey, name)); // the player's, untouched
        Assert.Equal(before.Where(f => !f.Key.StartsWith("registry:", StringComparison.Ordinal)), game.Snapshot().Where(f => !f.Key.StartsWith("registry:", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("~ HIGHDPIAWARE", true)]              // exactly as the install left it: Relight's, taken off
    [InlineData("~ HIGHDPIAWARE RUNASADMIN", false)]  // changed since: left, and the plan says so
    public async Task Forget_record_after_the_junction_was_deleted_takes_off_only_a_flag_left_exactly_as_installed(string now, bool undone)
    {
        // PR #13 note b: the record names the exe through a junction deleted since, so it no longer reads and
        // --forget-record used to leave the flag under that name behind for good.
        var game = FakeGame.Create();
        var junction = game.Files.Path.Combine(game.Root, "Games", "swkotor");
        game.Folders.Links[junction] = game.GameFolder;
        var rig = game.Rig();
        Assert.Equal(Relight.Core.Changes.ChangeOutcome.Done, rig.Install().Outcome);
        var name = game.Files.Path.Combine(junction, "swkotor.exe");
        var journal = rig.Journals.Read(game.GameFolder)!;
        rig.Journals.Write(journal with { Ops = [.. journal.Ops.Select(o => o.Kind is Relight.Core.Changes.OpKind.RegistryToken or Relight.Core.Changes.OpKind.RegistryTokenRemoved ? o with { Target = name } : o)] });
        game.Registry.Set(Relight.Core.Changes.GameFiles.LayersKey, name, now);
        game.Folders.Links.Remove(junction);
        Assert.Contains("cannot be read", (await CliRunner.Run(game, ["uninstall", "--yes"])).Out + string.Empty, StringComparison.Ordinal);

        var result = await CliRunner.Run(game, ["uninstall", "--forget-record", "--yes", "--json"]);

        Assert.Equal(0, result.ExitCode);
        using var json = System.Text.Json.JsonDocument.Parse(result.Out);
        var notes = json.RootElement.GetProperty("result").GetProperty("notes").EnumerateArray().Select(n => n.GetString()!).ToList();
        var done = json.RootElement.GetProperty("result").GetProperty("done").EnumerateArray().Select(n => n.GetString()!).ToList();
        if (undone)
        {
            Assert.Null(game.Registry.ReadString(Relight.Core.Changes.GameFiles.LayersKey, name));
            Assert.Contains("Removed the compatibility flag HIGHDPIAWARE", done);
            Assert.DoesNotContain(notes, n => n.Contains("is left as it is", StringComparison.Ordinal));
        }
        else
        {
            Assert.Equal(now, game.Registry.ReadString(Relight.Core.Changes.GameFiles.LayersKey, name));
            Assert.DoesNotContain("Removed the compatibility flag HIGHDPIAWARE", done);
            // JSON writes a Windows path with doubled backslashes, which the runner's {PC} cleaning does not see: each
            // note is cleaned here, as the game-found test does (seen failing on CI's Windows runner, 2026-12-18).
            var cleaned = notes.Select(n => n.Replace(game.Root, "{PC}", StringComparison.Ordinal).Replace('\\', '/')).ToList();
            Assert.Contains(cleaned, n => n.StartsWith("The per-user compatibility flag HIGHDPIAWARE that the record names for {PC}/Games/swkotor/swkotor.exe is left as it is: that value no longer holds exactly what the install left", StringComparison.Ordinal)
                && n.Contains("Remove it in the Registry Editor (HKEY_CURRENT_USER", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task Uninstall_refuses_while_the_game_runs_and_reports_what_it_could_not_put_back()
    {
        var running = FakeGame.Create();
        running.Rig().Install();
        running.Processes.Running.Add("swkotor");
        var installed = running.Snapshot();
        Assert.Equal(3, (await CliRunner.Run(running, ["uninstall", "--yes"])).ExitCode);
        Assert.Equal(installed, running.Snapshot());

        var changed = FakeGame.Create();
        changed.Rig().Install();
        await changed.Files.File.WriteAllTextAsync(changed.InGame("relight/LICENSES.txt"), "someone's own notes", TestContext.Current.CancellationToken);
        var result = await CliRunner.Run(changed, ["uninstall", "--yes"]);
        Assert.Equal(4, result.ExitCode);
        Assert.Contains("relight/LICENSES.txt was changed after install", result.Out, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_update_that_could_not_be_written_says_so_and_not_that_something_could_not_be_put_back()
    {
        // M6 end-to-end, item 33: after an update that failed part-way (exit 4) the last line read "Not everything
        // could be put back", though nothing was being put back.
        string[] update = ["install", "--graphics-fix", "off", "--yes"];
        var probe = FakeGame.Create();
        Assert.Equal(0, (await CliRunner.Run(probe, ["install", "--yes"])).ExitCode);
        var counted = new Faults();
        Assert.Equal(0, (await CliRunner.Run(probe, update, files: new FaultyFileSystem(probe.Files, counted))).ExitCode);
        var writesTheSettings = counted.Seen.FindIndex(op => op.Contains("relight.cfg", StringComparison.Ordinal)) + 1;
        Assert.True(writesTheSettings > 0, string.Join("; ", counted.Seen));
        var game = FakeGame.Create();
        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--yes"])).ExitCode);

        var result = await CliRunner.Run(game, update, files: new FaultyFileSystem(game.Files, new Faults { At = writesTheSettings, Mode = FaultMode.IOError }));

        Assert.Equal(4, result.ExitCode);
        Assert.Contains("The update failed: ", result.Out, StringComparison.Ordinal);
        Assert.Contains("Not everything could be written. See the list above; run the command again after fixing it.", Flat(result.Out), StringComparison.Ordinal);
        Assert.DoesNotContain("could be put back", result.Out, StringComparison.Ordinal);
        Assert.DoesNotContain("copy of your saves made for this install", result.Out, StringComparison.Ordinal);   // an update made none

        // A removal that could not finish still says "put back".
        var changed = FakeGame.Create();
        changed.Rig().Install();
        await changed.Files.File.WriteAllTextAsync(changed.InGame("relight/LICENSES.txt"), "someone's own notes", TestContext.Current.CancellationToken);
        Assert.Contains("Not everything could be put back.", (await CliRunner.Run(changed, ["uninstall", "--yes"])).Out, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Status_sets_an_installs_problems_and_notes_apart_from_the_row_above_them()
    {
        // M6 end-to-end, item 32: the notes stood directly under the "HUD" row and read as if they were about the HUD.
        var game = FakeGame.Create();
        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--yes"])).ExitCode);
        await game.Files.File.WriteAllTextAsync(game.InGame("relight/relight.cfg"), "enabled=1\r\nk1dc=0\r\nmemfix=1\r\n", TestContext.Current.CancellationToken);

        var lines = (await CliRunner.Run(game, ["status"])).Out.Split('\n');

        var hud = Array.FindIndex(lines, l => l.StartsWith("  HUD ", StringComparison.Ordinal));
        Assert.True(hud > 0);
        Assert.Equal(string.Empty, lines[hud + 1]);
        Assert.StartsWith("  Notes                relight\\relight.cfg was edited by hand.", lines[hud + 2], StringComparison.Ordinal);

        // Without a note or a problem there is neither the empty line nor the word.
        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--graphics-fix", "on", "--yes"])).ExitCode);
        var plain = (await CliRunner.Run(game, ["status"])).Out;
        Assert.DoesNotContain("Notes", plain, StringComparison.Ordinal);
        Assert.Contains("  HUD                  the game's own layout (no widescreen)\n  Last game start ", plain, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Quiet_prints_one_line_and_components_can_be_switched_off()
    {
        var game = FakeGame.Create();

        var result = await CliRunner.Run(game, ["install", "--yes", "--verbosity", "quiet", "--without-crash-fixes"]);

        Assert.Equal(0, result.ExitCode);
        Assert.Single(result.Out.Split('\n', StringSplitOptions.RemoveEmptyEntries));
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=0\r\n", await game.Files.File.ReadAllTextAsync(game.InGame("relight/relight.cfg"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Plain_output_of_the_changing_commands_is_ascii_too()
    {
        var game = FakeGame.Create();
        foreach (var args in new string[][] { ["install", "--dry-run"], ["install", "--yes"], ["verify"], ["status"], ["doctor"], ["restore", "--yes"] })
        {
            var result = await CliRunner.Run(game, args);
            Assert.DoesNotContain(result.Out + result.Error, c => c > 127);
        }
    }

    [Fact]
    public async Task Quiet_still_shows_the_plan_before_it_asks()
    {
        var game = FakeGame.Create();

        var result = await CliRunner.Run(game, ["install", "--verbosity", "quiet"], typed: "y\n");

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("PLAN", result.Out, StringComparison.Ordinal);
        Assert.Contains("Replace binkw32.dll", result.Out, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Resolution_option_is_checked_before_anything_else()
    {
        var game = FakeGame.Create();
        var before = game.Snapshot();

        foreach (var bad in new[] { "big", "1920", "1920x", "x1200", "1920x1200x32", "-1920x1200" })
        {
            var result = await CliRunner.Run(game, ["install", "--resolution", bad, "--yes"]);
            Assert.Equal(2, result.ExitCode);
            Assert.Contains("--resolution", result.Error, StringComparison.Ordinal);
        }

        Assert.Equal(3, (await CliRunner.Run(game, ["install", "--resolution", "1366x768", "--yes"])).ExitCode);
        Assert.Equal(before, game.Snapshot());
    }

    private static string Wide(int width, int height) => FakeGame.Ini.Replace("Width=1280", $"Width={width}", StringComparison.Ordinal).Replace("Height=960", $"Height={height}", StringComparison.Ordinal);

    [Fact]
    public async Task Widescreen_through_the_command_line_on_change_off_uninstall_ends_byte_identical()
    {
        var game = FakeGame.Create();
        var before = game.Snapshot();

        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--resolution", "native", "--yes"])).ExitCode);
        Assert.Equal(Wide(1920, 1200), await game.Files.File.ReadAllTextAsync(game.InGame("swkotor.ini"), TestContext.Current.CancellationToken));
        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--yes"])).ExitCode);                               // keeps it
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=1920\r\nheight=1200\r\nhud=1\r\n", await game.Files.File.ReadAllTextAsync(game.InGame("relight/relight.cfg"), TestContext.Current.CancellationToken));
        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--resolution", "1920X1080", "--yes"])).ExitCode);   // another size
        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--resolution", "OFF", "--yes"])).ExitCode);
        Assert.Equal(FakeGame.Ini, await game.Files.File.ReadAllTextAsync(game.InGame("swkotor.ini"), TestContext.Current.CancellationToken));
        Assert.Equal(0, (await CliRunner.Run(game, ["uninstall", "--yes"])).ExitCode);

        Assert.Equal(before, game.Snapshot());
    }

    [Fact]
    public async Task Status_json_carries_what_a_tester_is_asked_to_send_back()
    {
        var game = FakeGame.Create();
        await CliRunner.Run(game, ["install", "--resolution", "native", "--yes"]);

        using var json = JsonDocument.Parse((await CliRunner.Run(game, ["status", "--json"])).Out);
        var result = json.RootElement.GetProperty("result");

        Assert.Equal("1920x1200", result.GetProperty("relight").GetProperty("wide").GetString());
        Assert.Equal(3, result.GetProperty("exe").GetProperty("startCalls").GetArrayLength());
        Assert.Equal(1920, result.GetProperty("display").GetProperty("current").GetProperty("width").GetInt32());
        Assert.True(result.GetProperty("display").GetProperty("modes").GetArrayLength() >= 8);
    }

    private static string[] Texts(JsonElement result, string name) => [.. result.GetProperty(name).EnumerateArray().Select(e => e.ValueKind == JsonValueKind.String ? e.GetString()! : e.GetProperty("text").GetString()!)];

    private static async Task<(int Exit, JsonElement Result)> Json(FakeGame game, params string[] args)
    {
        var run = await CliRunner.Run(game, args);
        using var json = JsonDocument.Parse(run.Out);
        return (run.ExitCode, json.RootElement.GetProperty("result").Clone());
    }

    private static FakeGame InTwoLibraries()
    {
        var two = FakeGame.Create(new FakeGameOptions { SecondLibrary = true });
        two.Files.AddFile(two.Files.Path.Combine(two.SteamRoot, "steamapps", "appmanifest_32370.acf"), new("\"AppState\"\n{\n\t\"installdir\"\t\t\"swkotor\"\n}\n"));
        two.Files.AddFile(two.Files.Path.Combine(two.SteamRoot, "steamapps", "common", "swkotor", "swkotor.exe"), new("x"));
        return two;
    }

    [Fact]
    public async Task Doctor_does_not_call_a_pc_good_on_which_every_changing_command_refuses()
    {
        // M6 end-to-end bug 2: the game in two Steam libraries. install, uninstall, restore and run refuse; doctor
        // passed "Game folder" with the first copy and ended "Everything looks good." (exit 0).
        var game = InTwoLibraries();
        Assert.Equal(3, (await CliRunner.Run(game, ["install", "--yes"])).ExitCode);

        var (exit, doctor) = await Json(game, "doctor", "--json");

        Assert.Equal(1, exit);
        Assert.False(doctor.GetProperty("healthy").GetBoolean());
        var found = doctor.GetProperty("checks").EnumerateArray().Single(c => c.GetProperty("id").GetString() == "game-found");
        Assert.Equal("Fail", found.GetProperty("status").GetString());
        // JSON writes a Windows path with doubled backslashes, which the runner's {PC} cleaning does not see: clean the value.
        Assert.Equal("Found in the Steam library {PC}/Steam, and in 1 more. Choose one with --game-dir.", found.GetProperty("detail").GetString()!.Replace(game.Root, "{PC}", StringComparison.Ordinal).Replace('\\', '/'));
        Assert.Equal("Relight never guesses which copy to change: run the command again with --game-dir <folder> for the copy you mean.", found.GetProperty("advice").GetString());
        Assert.DoesNotContain("Everything looks good", (await CliRunner.Run(game, ["doctor"])).Out, StringComparison.Ordinal);

        // With the copy named, doctor is content again.
        Assert.Equal(0, (await CliRunner.Run(game, ["doctor", "--game-dir", game.GameFolder])).ExitCode);
    }

    [Fact]
    public async Task For_a_record_that_cannot_be_read_doctor_and_install_name_the_one_way_out_that_works()
    {
        // M6 end-to-end bugs 3 and 4: doctor advised 'relight install' and 'relight restore', install's second refusal
        // advised 'relight uninstall'. All three refuse in that state; 'uninstall --forget-record' is the way out.
        var game = FakeGame.Create();
        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--yes"])).ExitCode);
        var journal = game.Files.AllFiles.Single(f => f.EndsWith("journal.json", StringComparison.Ordinal));
        var text = await game.Files.File.ReadAllTextAsync(journal, TestContext.Current.CancellationToken);
        await game.Files.File.WriteAllTextAsync(journal, text[..(text.Length / 2)], TestContext.Current.CancellationToken);
        Assert.Equal(3, (await CliRunner.Run(game, ["restore", "--yes"])).ExitCode);
        Assert.Equal(3, (await CliRunner.Run(game, ["uninstall", "--yes"])).ExitCode);

        var relight = await Check(game, "doctor", "relight");
        Assert.Equal("Fail", relight.GetProperty("status").GetString());
        Assert.Equal("Run 'relight uninstall --forget-record', then 'relight install'.", relight.GetProperty("advice").GetString());
        Assert.Equal((await Check(game, "verify", "install")).GetProperty("advice").GetString(), relight.GetProperty("advice").GetString());

        var (exit, install) = await Json(game, "install", "--yes", "--json");
        Assert.Equal(3, exit);
        Assert.Equal(["Relight's record of an earlier install cannot be read. Run 'relight uninstall --forget-record' first: it removes Relight's files without the record."], Texts(install, "refusals"));

        // The way out works.
        Assert.Equal(0, (await CliRunner.Run(game, ["uninstall", "--forget-record", "--yes"])).ExitCode);
        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--yes"])).ExitCode);
        Assert.Equal(0, (await CliRunner.Run(game, ["verify"])).ExitCode);
    }

    [Fact]
    public async Task Restore_without_a_record_is_refused_with_the_reason_and_changes_nothing()
    {
        // M6 end-to-end bug 5: with Relight's files and no record, restore planned "Put swkotor.ini back as it was
        // before Relight changed it", promised the folder as it was before Relight, reported "did not exist at install"
        // and exited 0 with Relight's Width and Height still in the file. There is nothing to restore the file from:
        // refused, as 'restore --forget-record' is.
        var game = FakeGame.Create();
        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--resolution", "1920x1200", "--yes"])).ExitCode);
        game.Files.Directory.Delete(game.Environment.DataFolder, recursive: true);
        var orphaned = game.Snapshot();

        var (exit, restore) = await Json(game, "restore", "--yes", "--json");

        Assert.Equal(3, exit);
        Assert.Equal("refused", restore.GetProperty("outcome").GetString());
        Assert.Equal(["No record of this install was found, so the settings file cannot be restored: what it held before Relight is not known. 'relight uninstall' removes Relight's files and puts the game's own video library back; the size install set in swkotor.ini stays (set another in the game's options)."], Texts(restore, "refusals"));
        Assert.Equal(orphaned, game.Snapshot());
        var dry = await CliRunner.Run(game, ["restore", "--dry-run"]);
        Assert.Equal(3, dry.ExitCode);
        Assert.DoesNotContain("as it was before Relight", dry.Out, StringComparison.Ordinal);

        // The advice works, and says what stays.
        var (code, uninstall) = await Json(game, "uninstall", "--yes", "--json");
        Assert.Equal(0, code);
        Assert.Contains("No record of this install was found. The files will be removed; settings changed at install cannot be put back from here.", Texts(uninstall, "notes"));
        Assert.Contains("Width=1920", await game.Files.File.ReadAllTextAsync(game.InGame("swkotor.ini"), TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Uninstall_puts_the_video_library_back_first_and_does_what_its_plan_showed()
    {
        // M6 end-to-end bug 6: a plain uninstall wrote swkotor.ini before binkw32.dll (rule 4: the video library back
        // FIRST), and its first line of what was done ("Put swkotor.ini back as it was ...") was no step of the plan.
        var game = FakeGame.Create();
        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--resolution", "1920x1200", "--yes"])).ExitCode);
        var (_, planned) = await Json(game, "uninstall", "--dry-run", "--json");
        var plan = Texts(planned, "plan");
        Assert.Equal("Put the game's own binkw32.dll back (first, in one step)", plan[0]);
        Assert.Contains("Put swkotor.ini back as it was before Relight changed it (nothing else in it has changed)", plan);
        Assert.DoesNotContain(plan, s => s.StartsWith("Set Width back", StringComparison.Ordinal) || s.StartsWith("Set Height back", StringComparison.Ordinal));

        var (exit, uninstall) = await Json(game, "uninstall", "--yes", "--json");

        Assert.Equal(0, exit);
        var done = Texts(uninstall, "done");
        Assert.StartsWith("Put the game's own binkw32.dll back", done[0], StringComparison.Ordinal);
        Assert.Contains("Put swkotor.ini back as it was before Relight changed it (nothing else in it has changed)", done);
        Assert.True(Array.IndexOf(done, "Put swkotor.ini back as it was before Relight changed it (nothing else in it has changed)") > 0);

        // Changed by the player since: each value on its own, in the plan and in what is done.
        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--resolution", "1920x1200", "--yes"])).ExitCode);
        var ini = game.InGame("swkotor.ini");
        await game.Files.File.WriteAllTextAsync(ini, (await game.Files.File.ReadAllTextAsync(ini, TestContext.Current.CancellationToken)).Replace("V-Sync=1", "V-Sync=0", StringComparison.Ordinal), TestContext.Current.CancellationToken);
        var (_, own) = await Json(game, "uninstall", "--dry-run", "--json");
        Assert.Contains(Texts(own, "plan"), s => s.StartsWith("Set Width back to 1280", StringComparison.Ordinal));
        Assert.DoesNotContain(Texts(own, "plan"), s => s.StartsWith("Put swkotor.ini back", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("--graphics-fix", "auto", "--without-graphics-fix")]
    [InlineData("--graphics-fix", "on", "--without-graphics-fix")]
    [InlineData("--graphics-fix", "ON", "--without-graphics-fix")]
    [InlineData("--crash-fixes", "on", "--without-crash-fixes")]
    public async Task A_part_named_on_and_off_in_one_command_is_a_usage_error_and_changes_nothing(string option, string value, string without)
    {
        // The diff review's untested row 10: no test held this sentence at all.
        var game = FakeGame.Create();
        var before = game.Snapshot();

        var result = await CliRunner.Run(game, ["install", option, value, without, "--yes"]);

        Assert.Equal(2, result.ExitCode);
        Assert.Equal("A part cannot be switched on and off in one command.", result.Error.Trim());
        Assert.Equal(string.Empty, result.Out.Trim());
        Assert.Equal(before, game.Snapshot());

        // Off twice over is no contradiction.
        Assert.Equal(0, (await CliRunner.Run(game, ["install", option, "off", without, "--yes"])).ExitCode);
        Assert.Contains(option == "--graphics-fix" ? "k1dc=0\r\nmemfix=1" : "k1dc=1\r\nmemfix=0", await game.Files.File.ReadAllTextAsync(game.InGame("relight/relight.cfg"), TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ui_scale_is_removed_and_is_an_unknown_option_now()
    {
        // Interface scaling is removed (M11): '--ui-scale' (hidden in 1.0.0, experimental in 1.1.0-rc.1) is a usage
        // error like any option the tool does not know, whatever its value, and nothing is changed.
        var game = FakeGame.Create();
        game.Display.Connect(new Relight.Core.Ports.DisplayMode(2560, 1440, 32, 60));
        var before = game.Snapshot();

        Assert.DoesNotContain("--ui-scale", (await CliRunner.Run(game, ["install", "--help"])).Out, StringComparison.Ordinal);
        foreach (var value in new[] { "on", "observe", "off", "auto" })
        {
            var run = await CliRunner.Run(game, ["install", "--resolution", "native", "--ui-scale", value, "--yes"]);
            Assert.Equal(2, run.ExitCode);
            Assert.Contains("--ui-scale", run.Error, StringComparison.Ordinal);
        }

        Assert.Equal(before, game.Snapshot());
    }

    [Fact]
    public async Task A_plain_install_over_an_rc8_install_with_the_scaler_removes_its_settings_with_a_note()
    {
        var game = FakeGame.Create();
        Assert.Equal(Relight.Core.Changes.ChangeOutcome.Done, game.Rig().InstallWithRetiredScaling().Outcome);

        var install = await CliRunner.Run(game, ["install", "--yes", "--json"]);

        Assert.Equal(0, install.ExitCode);
        using (var json = JsonDocument.Parse(install.Out))
        {
            Assert.Contains(json.RootElement.GetProperty("result").GetProperty("notes").EnumerateArray().Select(n => n.GetString()), n => n == "relight\\relight.cfg has interface settings of an earlier version (ui, uifonts, uirows): interface scaling is removed from Relight, and this install takes them out.");
        }

        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=1920\r\nheight=1200\r\nhud=1\r\n", await game.Files.File.ReadAllTextAsync(game.InGame("relight/relight.cfg"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Hud_pinned_and_original_are_written_with_widescreen_only()
    {
        var game = FakeGame.Create();
        var before = game.Snapshot();
        var cfg = () => game.Files.File.ReadAllTextAsync(game.InGame("relight/relight.cfg"), TestContext.Current.CancellationToken);

        Assert.Equal(2, (await CliRunner.Run(game, ["install", "--hud", "edges", "--yes"])).ExitCode);
        Assert.Equal(3, (await CliRunner.Run(game, ["install", "--hud", "pinned", "--yes"])).ExitCode);   // no widescreen
        Assert.Equal(before, game.Snapshot());

        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--yes"])).ExitCode);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\n", await cfg());
        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--resolution", "native", "--hud", "ORIGINAL", "--yes"])).ExitCode);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=1920\r\nheight=1200\r\nhud=0\r\n", await cfg());
        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--yes"])).ExitCode);                           // keeps it
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=1920\r\nheight=1200\r\nhud=0\r\n", await cfg());
        using (var json = JsonDocument.Parse((await CliRunner.Run(game, ["status", "--json"])).Out))
        {
            Assert.False(json.RootElement.GetProperty("result").GetProperty("relight").GetProperty("hud").GetBoolean());
        }

        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--hud", "pinned", "--yes"])).ExitCode);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=1920\r\nheight=1200\r\nhud=1\r\n", await cfg());
        Assert.Equal(0, (await CliRunner.Run(game, ["uninstall", "--yes"])).ExitCode);
        Assert.Equal(before, game.Snapshot());
    }

    private static LoaderLogBuilder HudStart9 => LoaderLogBuilder.V9().Wide("1920x1080");

    [Theory]
    [InlineData("skipped", true)]            // the start after one that died with the HUD changed: skipped, "ui=off" carries it on
    [InlineData("died", true)]               // the start that died itself (no end at all): the next one will skip the pinning
    [InlineData("died with a time", true)]   // ... with loader 9's time on the line
    [InlineData("quick exit", true)]         // ... closed by the game's runtime three seconds in
    [InlineData("pinned", false)]            // a good start with the HUD pinned
    public async Task Status_says_when_the_crash_guard_has_switched_the_hud_pinning_off(string kind, bool off)
    {
        string log = kind switch
        {
            "skipped" => LoaderLogBuilder.V9().GuardKeepsHudOff().Wide("1920x1080").Healthy().Exit(95000),
            "died" => HudStart9.HudChangedOnly(),
            "died with a time" => HudStart9.HudChangedAt(41250).HudChangedOnly(),
            "quick exit" => HudStart9.HudChangedOnly().Exit(3200),
            _ => HudStart9.HudChangedAt(41250).HudPinned().Healthy().Exit(95000),
        };

        // L5: relight.cfg still says hud=1, so the row said "pinned to the screen edges" while the loader pinned nothing.
        var game = FakeGame.Create();
        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--resolution", "1920x1080", "--yes"])).ExitCode);
        game.Add("logs/K1DriverCompat.log", LoaderLogBuilder.FixLog);
        game.Add("relight/relight.log", log);

        // The row as one line, wherever the table broke it.
        async Task<string> Status() => string.Join(' ', (await CliRunner.Run(game, ["status"])).Out.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        Assert.Contains(off ? " HUD pinned to the screen edges in relight.cfg, but switched off by the crash guard until 'relight install' is run Last game start " : " HUD pinned to the screen edges Last game start ", await Status(), StringComparison.Ordinal);

        // Install resets the guard: the row is plain again.
        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--yes"])).ExitCode);
        Assert.Contains(" HUD pinned to the screen edges Last game start ", await Status(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_loader_8_log_with_the_hud_reaches_status_json_and_verify()
    {
        var game = FakeGame.Create();
        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--resolution", "1920x1080", "--yes"])).ExitCode);
        game.Add("logs/K1DriverCompat.log", LoaderLogBuilder.FixLog);
        static LoaderLogBuilder Head() => LoaderLogBuilder.V8().Wide("1920x1080");
        game.Add("relight/relight.log", Head().HudPinned(9, 14).Healthy().Exit(95000));

        using (var status = JsonDocument.Parse((await CliRunner.Run(game, ["status", "--json"])).Out))
        {
            var hud = status.RootElement.GetProperty("result").GetProperty("relight").GetProperty("lastRun").GetProperty("hud");
            Assert.True(hud.GetProperty("pinned").GetBoolean());
            Assert.Equal(("mipc28x6", "800x600", "1920x1080"), (hud.GetProperty("layout").GetString(), hud.GetProperty("base").GetString(), hud.GetProperty("screen").GetString()));
            Assert.Equal((9, 14), (hud.GetProperty("moved").GetInt32(), hud.GetProperty("kept").GetInt32()));
            Assert.Equal(JsonValueKind.Null, hud.GetProperty("problem").ValueKind);
            Assert.Equal(0, hud.GetProperty("stretched").GetInt32());   // a loader 8 log has no such count
            Assert.Equal(["pinned", "layout", "base", "screen", "moved", "kept", "problem", "stretched"], hud.EnumerateObject().Select(p => p.Name));
        }

        var lastRun = await Check(game, "verify", "last-run");
        Assert.Equal("Pass", lastRun.GetProperty("status").GetString());
        Assert.Contains("HUD pinned to 1920x1080 (9 element(s) moved)", lastRun.GetProperty("detail").GetString(), StringComparison.Ordinal);

        game.Add("relight/relight.log", Head().HudLeft("a control is not as documented").Healthy().Exit(95000));
        lastRun = await Check(game, "verify", "last-run");
        Assert.Equal("Warn", lastRun.GetProperty("status").GetString());
        Assert.Contains("HUD not pinned: a control is not as documented", lastRun.GetProperty("detail").GetString(), StringComparison.Ordinal);

        game.Add("relight/relight.log", Head().HudPinned(9, 14).Healthy().Exit(95000).Text().Replace("relight-loader 8", "relight-loader 7", StringComparison.Ordinal));
        using (var status = JsonDocument.Parse((await CliRunner.Run(game, ["status", "--json"])).Out))
        {
            Assert.Equal(JsonValueKind.Null, status.RootElement.GetProperty("result").GetProperty("relight").GetProperty("lastRun").GetProperty("hud").ValueKind);
        }
    }

    [Fact]
    public async Task Install_at_4k_advises_1920x1080()
    {
        var game = FakeGame.Create();
        game.Display.Connect(new Relight.Core.Ports.DisplayMode(3840, 2160, 32, 60), new Relight.Core.Ports.DisplayMode(1920, 1080, 32, 60));

        var plan = await CliRunner.Run(game, ["install", "--resolution", "native", "--dry-run", "--json"]);

        Assert.Equal(0, plan.ExitCode);
        using var json = JsonDocument.Parse(plan.Out);
        Assert.Contains(json.RootElement.GetProperty("result").GetProperty("notes").EnumerateArray().Select(n => n.GetString()), n => n == "At 3840x2160 the game's interface keeps its original pixel size and is small. For the size it has on a 1080p screen, use --resolution 1920x1080: a 4K screen enlarges it exactly 2x (switch on integer scaling in Intel's or AMD's graphics settings for a sharp picture).");
    }

    [Fact]
    public async Task Options_are_refused_where_they_mean_nothing()
    {
        foreach (var args in new string[][] { ["status", "--dry-run"], ["doctor", "--yes"], ["verify", "--verbosity", "quiet"], ["report", "--json"], ["about", "--no-input"], ["install", "--purge"], ["install", "--verbosity", "loud"] })
        {
            var result = await CliRunner.Run(FakeGame.Create(), args);
            Assert.True(result.ExitCode == 2, string.Join(' ', args) + " -> " + result.ExitCode);
        }

        Assert.Equal(2, (await CliRunner.Run(FakeGame.Create(), ["uninstall", "--delete-saves-backup", "--yes"])).ExitCode);
    }

    [Fact]
    public async Task Uninstall_with_purge_leaves_nothing_of_relight_and_writes_no_log_afterwards()
    {
        var game = FakeGame.Create();
        game.Add("saves/000001 - Game1/savenfo.res", "a save");
        var before = game.Snapshot();
        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--yes"])).ExitCode);
        Assert.True(game.Files.Directory.Exists(game.Environment.DataFolder));

        var kept = await CliRunner.Run(game, ["uninstall", "--purge", "--yes"]);
        Assert.Equal(0, kept.ExitCode);
        Assert.Contains("is kept", kept.Out, StringComparison.Ordinal);
        Assert.Contains(game.Files.AllFiles, f => f.Contains("saves-", StringComparison.Ordinal));

        // The tool's own logs go while the lock is still held (H-C14); only the empty data folder, which holds
        // the lock's file, goes after it.
        var logs = game.Files.Path.Combine(game.Environment.DataFolder, "logs");
        game.Files.Directory.CreateDirectory(logs);
        await game.Files.File.WriteAllTextAsync(game.Files.Path.Combine(logs, "relight-20261213.log"), "a day of Relight", TestContext.Current.CancellationToken);
        bool? logsAtRelease = null;
        game.Lock.OnRelease = () => logsAtRelease ??= game.Files.Directory.Exists(logs);
        var all = await CliRunner.Run(game, ["uninstall", "--purge", "--delete-saves-backup", "--yes"]);
        Assert.Equal(0, all.ExitCode);
        Assert.False(logsAtRelease);
        Assert.False(game.Files.Directory.Exists(game.Environment.DataFolder));
        Assert.Equal(before, game.Snapshot());

        Assert.Equal(0, (await CliRunner.Run(game, ["uninstall", "--purge", "--yes"])).ExitCode);
        Assert.False(game.Files.Directory.Exists(game.Environment.DataFolder));
    }

    [Fact]
    public async Task A_purge_whose_empty_data_folder_stays_says_incomplete_in_its_json_and_its_exit_code()
    {
        // H-C40: the data folder can only go once the lock is let go. When it cannot be removed then, the
        // JSON (and the screen) must not already have said "done" while the exit code says 4.
        var game = FakeGame.Create();
        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--yes"])).ExitCode);
        var data = game.Environment.DataFolder;
        var faults = new Faults { Mode = FaultMode.IOError };
        faults.Watcher = (number, text) =>
        {
            if (faults.At is null && text == $"{number} delete folder {data}")
            {
                faults.At = number; // a scanner holds the empty folder
            }
        };

        var purge = await CliRunner.Run(game, ["uninstall", "--purge", "--delete-saves-backup", "--yes", "--json"], files: new FaultyFileSystem(game.Files, faults));

        Assert.NotNull(faults.Fired);
        Assert.Equal(4, purge.ExitCode);
        using var json = JsonDocument.Parse(purge.Out);
        var result = json.RootElement.GetProperty("result");
        Assert.Equal("incomplete", result.GetProperty("outcome").GetString());
        // CliRunner turns the backslash of an escaped quote into a slash; the folder is spelled per OS; the last retry speaks.
        var problem = Assert.Single(result.GetProperty("problems").EnumerateArray()).GetString()!.Replace("/u0027", "'", StringComparison.Ordinal);
        Assert.StartsWith("Relight's data folder ", problem, StringComparison.Ordinal);
        Assert.Contains(" is empty but could not be removed (Simulated: ", problem, StringComparison.Ordinal);
        Assert.EndsWith(" fails again (the path is held).). It holds nothing of Relight's any more; delete it by hand if you like.", problem, StringComparison.Ordinal);
        Assert.Empty(game.Files.Directory.EnumerateFileSystemEntries(data));

        faults.Heal();
        Assert.Equal(0, (await CliRunner.Run(game, ["uninstall", "--purge", "--yes"])).ExitCode); // nothing to do
    }

    [Theory]
    [InlineData("damaged", "Relight's record of this install cannot be read.", "Run 'relight uninstall --forget-record', then 'relight install'.")]
    [InlineData("newer", "This install was made by a newer Relight.", "Use that newer version of Relight to change or remove this install.")]
    public async Task Verify_names_the_way_out_for_a_record_it_cannot_use(string how, string summary, string advice)
    {
        // Pins the advice verify gives for each kind of unusable record (before it was chosen by matching words of the summary).
        var game = FakeGame.Create();
        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--yes"])).ExitCode);
        var journal = game.Files.Directory.EnumerateFiles(game.Files.Path.Combine(game.Environment.DataFolder, "games"), "journal.json", SearchOption.AllDirectories).Single();
        var text = await game.Files.File.ReadAllTextAsync(journal, TestContext.Current.CancellationToken);
        await game.Files.File.WriteAllTextAsync(journal, how == "newer" ? text.Replace("\"schema\": 1", "\"schema\": 3", StringComparison.Ordinal) : "{ not json", TestContext.Current.CancellationToken);

        var verify = await CliRunner.Run(game, ["verify", "--json"]);

        Assert.Equal(1, verify.ExitCode);
        using var json = JsonDocument.Parse(verify.Out);
        var install = json.RootElement.GetProperty("result").GetProperty("checks").EnumerateArray().Single(c => c.GetProperty("id").GetString() == "install");
        Assert.Equal("Fail", install.GetProperty("status").GetString());
        Assert.StartsWith(summary, install.GetProperty("detail").GetString()!.Replace("/u0027", "'", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Equal(advice, install.GetProperty("advice").GetString());
    }

    [Fact]
    public async Task Purge_with_nothing_to_do_or_without_a_yes_deletes_nothing()
    {
        var game = FakeGame.Create();
        var log = game.Files.Path.Combine(game.Environment.DataFolder, "logs", "relight-20200101.log");
        game.Files.Directory.CreateDirectory(game.Files.Path.GetDirectoryName(log)!);
        await game.Files.File.WriteAllTextAsync(log, "an old log", TestContext.Current.CancellationToken);

        Assert.Equal(0, (await CliRunner.Run(game, ["uninstall", "--purge"])).ExitCode);            // nothing installed: nothing to do
        Assert.True(game.Files.File.Exists(log));

        game.Rig().Install();
        Assert.Equal(3, (await CliRunner.Run(game, ["uninstall", "--purge"])).ExitCode);            // nobody to ask
        Assert.Equal(0, (await CliRunner.Run(game, ["uninstall", "--purge", "--dry-run"])).ExitCode);
        Assert.Equal(130, (await CliRunner.Run(game, ["uninstall", "--purge"], typed: "n\n")).ExitCode);
        Assert.True(game.Files.File.Exists(log));
        Assert.NotNull(game.Rig().Journals.Read(game.GameFolder));
    }

    [Fact]
    public async Task Report_writes_one_zip_with_the_names_taken_out()
    {
        var game = FakeGame.Create();
        game.Environment.Variables["USERNAME"] = "Jane Doe";
        game.Rig().Install();
        game.Add("relight/relight.log", "relight-loader 3 strikes=0 ui=on\r\nk1dc loaded\r\nwritten for Jane Doe\r\n");
        var target = game.Files.Path.Combine(game.Root, "out.zip");

        var result = await CliRunner.Run(game, ["report", "--output", target]);

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("Nothing was sent anywhere", result.Out, StringComparison.Ordinal);
        using var zip = new System.IO.Compression.ZipArchive(game.Files.File.OpenRead(target));
        var names = zip.Entries.Select(e => e.FullName).ToList();
        Assert.Equal(["about.txt", "status.json", "doctor.json", "verify.json", "game/relight.log", "game/relight.cfg", "game/swkotor.ini-sections.txt", "relight/journal.json", "windows-record.txt"], names.Where(n => !n.StartsWith("relight/relight-", StringComparison.Ordinal)));
        foreach (var entry in zip.Entries)
        {
            await using var stream = await entry.OpenAsync(TestContext.Current.CancellationToken);
            using var reader = new StreamReader(stream);
            var text = await reader.ReadToEndAsync(TestContext.Current.CancellationToken);
            Assert.DoesNotContain("Jane", text, StringComparison.Ordinal);
            if (entry.FullName == "game/relight.log")
            {
                Assert.Equal("relight-loader 3 strikes=0 ui=on\r\nk1dc loaded\r\nwritten for <user>\r\n", text); // replaced, not cut out
            }

            if (entry.FullName.EndsWith(".json", StringComparison.Ordinal))
            {
                using var parsed = JsonDocument.Parse(text);
            }
        }

        Assert.Equal(3, (await CliRunner.Run(game, ["report", "--output", target])).ExitCode);
    }

    [Fact]
    public async Task A_video_library_install_refuses_is_diagnosable_from_the_refusal_status_and_one_report()
    {
        // The first PC test (2026-12-13): install refused the game's binkw32.dll and named only three
        // of its 28 unknown functions. Now the refusal names all of them, and status --json and the
        // report's status.json carry the library's whole export list.
        var game = FakeGame.Create();
        string[] unknown = ["_RADSetMemory@8", "_RADTimerRead@0", "_YUV_blit_16a1bpp@52", "_YUV_init@4", "_radfree@4"];
        await game.Files.File.WriteAllBytesAsync(game.InGame("binkw32.dll"), FakeDll.Build([.. FakeDll.BinkExports, .. unknown], null), TestContext.Current.CancellationToken);

        var install = await CliRunner.Run(game, ["install", "--yes"]);
        Assert.NotEqual(0, install.ExitCode);
        Assert.All(unknown, name => Assert.Contains(name, install.Out + install.Error, StringComparison.Ordinal));

        Assert.Contains("not the game's own (another export table)", (await CliRunner.Run(game, ["status"])).Out, StringComparison.Ordinal);
        var doctor = await CliRunner.Run(game, ["doctor"]);
        Assert.Equal(1, doctor.ExitCode);
        Assert.Contains("[FAIL] Video library", doctor.Out, StringComparison.Ordinal);
        var status = await CliRunner.Run(game, ["status", "--json"]);
        using (var json = JsonDocument.Parse(status.Out))
        {
            var bink = json.RootElement.GetProperty("result").GetProperty("bink");
            Assert.Equal("Other", bink.GetProperty("kind").GetString()); // its own code, not the game's export table (M5c/X3)
            Assert.Equal([.. FakeDll.BinkExports, .. unknown], bink.GetProperty("exports").EnumerateArray().Select(e => e.GetString()));
        }

        var target = game.Files.Path.Combine(game.Root, "out.zip");
        Assert.Equal(0, (await CliRunner.Run(game, ["report", "--output", target])).ExitCode);
        using var zip = new System.IO.Compression.ZipArchive(game.Files.File.OpenRead(target));
        await using var stream = await zip.GetEntry("status.json")!.OpenAsync(TestContext.Current.CancellationToken);
        using var report = await JsonDocument.ParseAsync(stream, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal([.. FakeDll.BinkExports, .. unknown], report.RootElement.GetProperty("result").GetProperty("bink").GetProperty("exports").EnumerateArray().Select(e => e.GetString()));
    }

    [Fact]
    public async Task Report_changes_nothing_in_the_game_folder()
    {
        var game = FakeGame.Create();
        game.Rig().Install();
        Dictionary<string, string> InGameFolder() => game.Snapshot().Where(f => f.Key.StartsWith(game.GameFolder, StringComparison.Ordinal)).ToDictionary();
        var before = InGameFolder();
        var registry = game.Registry.All.ToDictionary();

        var zip = game.Files.Path.Combine(game.Root, "r.zip");
        Assert.Equal(0, (await CliRunner.Run(game, ["report", "--output", zip])).ExitCode);

        Assert.True(game.Files.File.Exists(zip));
        Assert.Equal(before, InGameFolder());
        Assert.Equal(registry, game.Registry.All);
    }

    [Fact]
    public async Task About_as_json_names_what_is_bundled_and_a_developer_build_says_so()
    {
        var game = FakeGame.Create();
        using var whole = JsonDocument.Parse((await CliRunner.Run(game, ["about", "--json"])).Out);
        Assert.False(whole.RootElement.GetProperty("result").GetProperty("developerBuild").GetBoolean());
        Assert.Equal(2, whole.RootElement.GetProperty("result").GetProperty("bundled").GetArrayLength());

        game.Payload.Complete = false;
        Assert.Contains("Developer build", (await CliRunner.Run(game, ["about"])).Out, StringComparison.Ordinal);
        var doctor = await CliRunner.Run(game, ["doctor"]);
        Assert.Equal(1, doctor.ExitCode);
        Assert.Contains("developer build", doctor.Out, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_double_click_gets_an_explanation_and_a_window_that_stays()
    {
        var plain = await CliRunner.Run(FakeGame.Create(), []);
        Assert.DoesNotContain("Press Enter", plain.Out, StringComparison.Ordinal);

        var clicked = await CliRunner.Run(FakeGame.Create(), [], typed: "\n", ownWindow: true);
        Assert.Contains("Open in Terminal", clicked.Out, StringComparison.Ordinal);
        Assert.Contains("Press Enter", clicked.Out, StringComparison.Ordinal);
        Assert.Equal(0, clicked.ExitCode);
    }

    [Fact]
    public async Task Something_on_the_pc_in_the_way_gets_a_sentence_and_exit_1_not_a_stack_trace()
    {
        var game = FakeGame.Create();
        game.Lock.Fault = new UnauthorizedAccessException("Access to the path 'C:\\Data' is denied.");
        var before = game.Snapshot();

        var result = await CliRunner.Run(game, ["install", "--yes"]);

        Assert.Equal(1, result.ExitCode);
        Assert.Contains("Relight could not go on: Access to the path", result.Error, StringComparison.Ordinal);
        Assert.Contains("relight doctor", result.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("   at ", result.Error + result.Out, StringComparison.Ordinal);
        Assert.DoesNotContain("Unhandled", result.Error + result.Out, StringComparison.Ordinal);
        Assert.Equal(before.Where(f => f.Key.StartsWith(game.GameFolder, StringComparison.Ordinal)), game.Snapshot().Where(f => f.Key.StartsWith(game.GameFolder, StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_registry_key_closed_to_the_user_is_blocked_with_advice_not_a_fault_in_relight()
    {
        // M11-N1: the Windows adapter turns Windows' SecurityException into this; the fake throws it as it would.
        var game = FakeGame.Create();
        game.Registry.Fault = new UnauthorizedAccessException(@"Windows did not let Relight read the registry key HKEY_CURRENT_USER\Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers (Requested registry access is not allowed.). Check that the key is not locked for your user (regedit, Permissions), then run the command again.");
        var before = game.Snapshot();

        var result = await CliRunner.Run(game, ["install", "--yes"]);

        Assert.Equal(1, result.ExitCode);
        Assert.Contains("Relight could not go on: Windows did not let Relight read the registry key", result.Error, StringComparison.Ordinal);
        Assert.Contains("relight doctor", result.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("not something you did", result.Error + result.Out, StringComparison.Ordinal); // not exit 70's sentence
        Assert.DoesNotContain(game.Files.AllFiles, f => game.Files.Path.GetFileName(f).StartsWith("crash-", StringComparison.Ordinal));
        Assert.Equal(before.Where(f => f.Key.StartsWith(game.GameFolder, StringComparison.Ordinal)), game.Snapshot().Where(f => f.Key.StartsWith(game.GameFolder, StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_fault_in_relight_itself_writes_a_crash_file_without_names_and_exits_70()
    {
        var game = FakeGame.Create();
        game.Environment.Variables["USERNAME"] = "Jane Doe";
        game.Lock.Fault = new InvalidOperationException("thought impossible, seen by Jane Doe");

        var result = await CliRunner.Run(game, ["install", "--yes"]);

        Assert.Equal(70, result.ExitCode);
        Assert.Contains("a fault in Relight, not something you did", result.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("   at ", result.Error + result.Out, StringComparison.Ordinal);
        var file = Assert.Single(game.Files.AllFiles, f => game.Files.Path.GetFileName(f).StartsWith("crash-", StringComparison.Ordinal));
        Assert.Contains(game.Files.Path.GetFileName(file), result.Error, StringComparison.Ordinal);
        var text = await game.Files.File.ReadAllTextAsync(file, TestContext.Current.CancellationToken);
        Assert.Contains("InvalidOperationException", text, StringComparison.Ordinal);
        Assert.Contains("relight install --yes", text, StringComparison.Ordinal);
        Assert.Contains("   at ", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Jane", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_crash_file_never_overwrites_an_earlier_one_from_the_same_second()
    {
        // M5e A3: the crash file is created new, under a name not taken yet. On a clock that stands still (T7: on the
        // real one the planted name could be free by the time the command ran, and the test passed without a word).
        var game = FakeGame.Create();
        game.Clock = new FixedClock(new DateTimeOffset(2026, 12, 13, 12, 0, 0, TimeSpan.Zero));     // 17:30 where this PC is
        game.Lock.Fault = new InvalidOperationException("thought impossible");
        var logs = game.Files.Path.Combine(game.Environment.DataFolder, "logs");
        var earlier = game.Files.Path.Combine(logs, "crash-20261213-173000.txt");
        game.Files.AddFile(earlier, new System.IO.Abstractions.TestingHelpers.MockFileData("an earlier crash"));

        var result = await CliRunner.Run(game, ["install", "--yes"]);

        Assert.Equal(70, result.ExitCode);
        Assert.Equal("an earlier crash", await game.Files.File.ReadAllTextAsync(earlier, TestContext.Current.CancellationToken));
        var second = game.Files.Path.Combine(logs, "crash-20261213-173000-2.txt");
        Assert.Equal(new[] { earlier, second }.Order(StringComparer.Ordinal), game.Files.Directory.GetFiles(logs, "crash-*.txt").Order(StringComparer.Ordinal));
        var text = await game.Files.File.ReadAllTextAsync(second, TestContext.Current.CancellationToken);
        Assert.Contains("failed unexpectedly on 2026-12-13 17:30:00.", text, StringComparison.Ordinal);
        Assert.Contains("InvalidOperationException", text, StringComparison.Ordinal);
        Assert.Contains("crash-20261213-173000-2.txt", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_crash_file_is_never_written_through_a_linked_logs_folder()
    {
        // The same rule as the daily log: a junction at logs points somewhere that is not Relight's (final M5e F3, safety L3).
        var game = FakeGame.Create();
        Assert.Equal(Relight.Core.Changes.ChangeOutcome.Done, game.Rig().Install().Outcome);
        game.OnWait = () => throw new InvalidOperationException("thought impossible"); // run takes no lock and refuses no link
        var logs = game.Files.Path.Combine(game.Environment.DataFolder, "logs");
        game.Files.Directory.CreateDirectory(logs);
        var faults = new Faults();
        faults.Links.Add(logs);

        var result = await CliRunner.Run(game, ["run"], files: new FaultyFileSystem(game.Files, faults));

        Assert.Equal(70, result.ExitCode);
        Assert.Empty(faults.ThroughLinks);
        Assert.DoesNotContain(game.Files.AllFiles, f => game.Files.Path.GetFileName(f).StartsWith("crash-", StringComparison.Ordinal));
    }

    [Fact]
    public async Task In_json_mode_an_error_is_an_object_too()
    {
        var game = FakeGame.Create();
        game.Lock.Fault = new IOException("The disk is full.");

        var result = await CliRunner.Run(game, ["install", "--yes", "--json"]);

        Assert.Equal(1, result.ExitCode);
        var last = result.Out[result.Out.LastIndexOf("{\n  \"schemaVersion\"", StringComparison.Ordinal)..];
        using var json = JsonDocument.Parse(last);
        var error = json.RootElement.GetProperty("error");
        Assert.Equal("blocked", error.GetProperty("kind").GetString());
        Assert.Equal(1, error.GetProperty("exitCode").GetInt32());
        Assert.Contains("The disk is full", error.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.False(json.RootElement.TryGetProperty("result", out _));
    }

    [Fact]
    public async Task A_double_clicked_window_stays_open_after_a_fault()
    {
        var game = FakeGame.Create();
        game.Lock.Fault = new InvalidOperationException("x");

        var result = await CliRunner.Run(game, ["install", "--yes"], typed: "\n", ownWindow: true);

        Assert.Equal(70, result.ExitCode);
        Assert.Contains("Press Enter to close this window", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Editing_the_settings_file_as_the_guide_says_is_not_damage_and_install_keeps_it()
    {
        var game = FakeGame.Create();
        var before = game.Snapshot();
        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--yes"])).ExitCode);
        var cfg = game.InGame("relight/relight.cfg");
        await game.Files.File.WriteAllTextAsync(cfg, "enabled=1\r\nk1dc=0\r\nmemfix=1\r\n", TestContext.Current.CancellationToken);

        var status = await CliRunner.Run(game, ["status"]);
        Assert.Contains("edited by hand", status.Out, StringComparison.Ordinal);
        Assert.Contains("graphics fix off", status.Out, StringComparison.Ordinal);

        // A plain install (the advice after a crash-guard stop) keeps the hand-set switch.
        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--yes"])).ExitCode);
        Assert.Equal("enabled=1\r\nk1dc=0\r\nmemfix=1\r\n", await game.Files.File.ReadAllTextAsync(cfg, TestContext.Current.CancellationToken));

        // Naming the part sets it.
        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--yes", "--graphics-fix", "on", "--crash-fixes", "off"])).ExitCode);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=0\r\n", await game.Files.File.ReadAllTextAsync(cfg, TestContext.Current.CancellationToken));
        Assert.Equal(2, (await CliRunner.Run(game, ["install", "--yes", "--graphics-fix", "on", "--without-graphics-fix"])).ExitCode);
        Assert.Equal(2, (await CliRunner.Run(game, ["install", "--yes", "--graphics-fix", "maybe"])).ExitCode);

        // Switched off by hand: said plainly; uninstall still leaves the PC as it was.
        await game.Files.File.WriteAllTextAsync(cfg, "enabled=0\r\n", TestContext.Current.CancellationToken);
        Assert.Contains("switched off in its settings file", (await CliRunner.Run(game, ["status"])).Out, StringComparison.Ordinal);
        Assert.Equal(0, (await CliRunner.Run(game, ["uninstall", "--purge", "--delete-saves-backup", "--yes"])).ExitCode);
        Assert.Equal(before, game.Snapshot());
    }

    [Fact]
    public async Task Every_choice_of_an_install_option_is_understood_in_any_case()
    {
        // M5e A5: --graphics-fix, --crash-fixes, --save-fix and --verbosity refused ON (the removed --ui-scale took AUTO).
        var game = FakeGame.Create();
        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--yes", "--graphics-fix", "ON", "--crash-fixes", "Off", "--save-fix", "Observe", "--verbosity", "Quiet"])).ExitCode);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=0\r\nsavefix=2\r\n", await game.Files.File.ReadAllTextAsync(game.InGame("relight/relight.cfg"), TestContext.Current.CancellationToken));

        var wrong = await CliRunner.Run(game, ["install", "--yes", "--crash-fixes", "maybe"]);
        Assert.Equal(2, wrong.ExitCode);
        Assert.Contains("--crash-fixes", wrong.Error, StringComparison.Ordinal);
        Assert.Contains("'on' or 'off'", wrong.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Verify_accepts_the_hand_edit_the_guide_describes()
    {
        var game = FakeGame.Create();
        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--yes"])).ExitCode);
        Assert.Equal(0, (await CliRunner.Run(game, ["verify"])).ExitCode); // a fresh install that was never started passes
        await game.Files.File.WriteAllTextAsync(game.InGame("relight/relight.cfg"), "enabled=1\r\nk1dc=0\r\nmemfix=1\r\n", TestContext.Current.CancellationToken);

        var verify = await CliRunner.Run(game, ["verify"]);

        Assert.Equal(0, verify.ExitCode);
        Assert.DoesNotContain("Not as installed", verify.Out, StringComparison.Ordinal);
        using var json = JsonDocument.Parse((await CliRunner.Run(game, ["verify", "--json"])).Out);
        var files = json.RootElement.GetProperty("result").GetProperty("checks").EnumerateArray().Single(c => c.GetProperty("id").GetString() == "files");
        Assert.Equal("Pass", files.GetProperty("status").GetString());
        Assert.Equal(@"All 5 files are as installed; relight\relight.cfg was edited by hand, which is allowed.", files.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task A_settings_file_asking_for_what_the_loader_will_not_do_is_reported_by_name()
    {
        var game = FakeGame.Create();
        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--yes", "--resolution", "1920x1200"])).ExitCode);
        await game.Files.File.WriteAllTextAsync(game.InGame("relight/relight.cfg"), "enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=2560\r\nheight=1080\r\nui=4\r\nturbo=1\r\n", TestContext.Current.CancellationToken);

        var verify = await CliRunner.Run(game, ["verify", "--json"]); // JSON: the text view wraps long lines

        Assert.Equal(1, verify.ExitCode);
        Assert.Contains("width=2560 and height=1080 are not a size Relight sets", verify.Out, StringComparison.Ordinal);
        Assert.DoesNotContain("ui=4", verify.Out, StringComparison.Ordinal);    // an earlier version's key: no effect, never held against the file
        Assert.Contains("turbo=1", verify.Out, StringComparison.Ordinal);
        using (var json = JsonDocument.Parse(verify.Out))
        {
            var files = json.RootElement.GetProperty("result").GetProperty("checks").EnumerateArray().Single(c => c.GetProperty("id").GetString() == "files");
            Assert.Equal("Not as installed: relight/relight.cfg.", files.GetProperty("detail").GetString()); // an unsound file is not a hand edit
        }

        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--yes"])).ExitCode); // repair
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=1920\r\nheight=1200\r\nhud=1\r\n", await game.Files.File.ReadAllTextAsync(game.InGame("relight/relight.cfg"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Ctrl_c_while_the_saves_are_copied_stops_safely_with_exit_130()
    {
        var game = FakeGame.Create();
        var before = game.Snapshot().Where(f => f.Key.StartsWith(game.GameFolder, StringComparison.Ordinal)).ToDictionary();
        using var stop = new CancellationTokenSource();
        await stop.CancelAsync(); // pressed before the copy begins
        game.Stop = stop.Token;

        var result = await CliRunner.Run(game, ["install", "--yes"]);

        Assert.Equal(130, result.ExitCode);
        Assert.Contains("Nothing in the game folder was changed", result.Out, StringComparison.Ordinal);
        Assert.Equal(before, game.Snapshot().Where(f => f.Key.StartsWith(game.GameFolder, StringComparison.Ordinal)).ToDictionary());
        Assert.DoesNotContain(game.Files.AllFiles, f => f.Contains("saves-", StringComparison.Ordinal));
        game.Stop = CancellationToken.None;
        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--yes"])).ExitCode); // and the next try works
    }

    [Fact]
    public async Task Verify_says_what_windows_recorded_about_a_crash_and_whose_file_it_was()
    {
        var game = FakeGame.Create();
        game.Rig().Install();
        game.Played(GoodLog);
        game.Files.File.SetLastWriteTimeUtc(game.InGame("relight/relight.log"), DateTime.UtcNow.AddDays(-1)); // the session before the records below

        var none = await CliRunner.Run(game, ["verify", "--json"]); // JSON throughout: the text view wraps long lines
        Assert.Equal(0, none.ExitCode);
        Assert.Contains("no crash of the game", none.Out, StringComparison.Ordinal);

        game.Crashes.Records.Add(new Relight.Core.Ports.CrashRecord(DateTimeOffset.UtcNow.AddHours(-2), Relight.Core.Ports.CrashKind.Crash, "ig9icd32.dll", "c0000005"));
        var driver = await CliRunner.Run(game, ["verify", "--json"]);
        Assert.Contains("ig9icd32.dll (the graphics driver)", driver.Out, StringComparison.Ordinal);
        Assert.Equal(0, driver.ExitCode); // a warning, not a failure of the install

        game.Crashes.Records.Add(new Relight.Core.Ports.CrashRecord(DateTimeOffset.UtcNow.AddMinutes(-5), Relight.Core.Ports.CrashKind.Crash, "binkw32.dll", "c0000005"));
        Assert.Contains("crashed in binkw32.dll (Relight", (await CliRunner.Run(game, ["verify", "--json"])).Out, StringComparison.Ordinal);

        game.Crashes.Records.Add(new Relight.Core.Ports.CrashRecord(DateTimeOffset.UtcNow.AddMinutes(-1), Relight.Core.Ports.CrashKind.Blocked, "binkw32.dll", string.Empty));
        var blocked = await CliRunner.Run(game, ["verify", "--json"]);
        Assert.Equal(1, blocked.ExitCode);
        Assert.Contains("Windows refused to load binkw32.dll", blocked.Out, StringComparison.Ordinal);

        game.Crashes.Records.Clear();
        game.Crashes.Records.Add(new Relight.Core.Ports.CrashRecord(DateTimeOffset.UtcNow.AddDays(-30), Relight.Core.Ports.CrashKind.Crash, "swkotor.exe", "c0000005"));
        Assert.Contains("no crash of the game", (await CliRunner.Run(game, ["verify", "--json"])).Out, StringComparison.Ordinal); // too old to matter
    }

    private static void InstalledAt(FakeGame game, DateTime when) =>
        game.Files.File.SetLastWriteTimeUtc(game.Files.Directory.EnumerateFiles(game.Files.Path.Combine(game.Environment.DataFolder, "games"), "journal.json", SearchOption.AllDirectories).Single(), when);

    [Fact]
    public async Task A_report_cut_off_while_writing_leaves_no_partial_zip_and_an_empty_output_is_refused()
    {
        var game = FakeGame.Create();
        game.Rig().Install();
        var empty = await CliRunner.Run(game, ["report", "--output", ""]);
        Assert.Equal(2, empty.ExitCode);
        Assert.Equal("--output needs the name of a file or a folder for the zip, for example --output report.zip.\n", empty.Error);
        Assert.DoesNotContain(game.Files.AllFiles, f => game.Files.Path.GetFileName(f).StartsWith("crash-", StringComparison.Ordinal));

        var folder = game.Files.Path.Combine(game.Root, "Reports");
        game.Files.Directory.CreateDirectory(folder);
        var target = game.Files.Path.Combine(folder, "report.zip");
        var faults = new Faults { Mode = FaultMode.IOError };
        var writes = 0;
        faults.Watcher = (number, text) =>
        {
            if (faults.Fired is not null)
            {
                faults.Heal(); // the disk was full for one write; tidying up afterwards works
            }
            else if (text.Contains(folder, StringComparison.Ordinal) && text.Contains(" write ", StringComparison.Ordinal) && ++writes == 2)
            {
                faults.At = number; // the zip is already begun
            }
        };

        var cut = await CliRunner.Run(game, ["report", "--output", target], files: new FaultyFileSystem(game.Files, faults));

        Assert.NotNull(faults.Fired);
        Assert.Equal(1, cut.ExitCode);
        Assert.StartsWith($"The report could not be written to {target}: Simulated: ", cut.Error.Replace("{PC}", game.Root, StringComparison.Ordinal).Replace('/', game.Files.Path.DirectorySeparatorChar), StringComparison.Ordinal);
        Assert.Empty(game.Files.Directory.EnumerateFileSystemEntries(folder)); // no partial zip, no temporary file

        var whole = await CliRunner.Run(game, ["report", "--output", target]);
        Assert.Equal(0, whole.ExitCode);
        Assert.Equal([target], game.Files.Directory.EnumerateFileSystemEntries(folder));
    }

    [Fact]
    public async Task A_report_whose_part_written_file_cannot_be_removed_either_says_where_it_is_left()
    {
        // The disk stays full: the half-written zip cannot be deleted, so the user is told to delete it.
        var game = FakeGame.Create();
        var folder = game.Files.Path.Combine(game.Root, "Reports");
        game.Files.Directory.CreateDirectory(folder);
        var target = game.Files.Path.Combine(folder, "report.zip");
        var faults = new Faults { Mode = FaultMode.IOError };
        var writes = 0;
        faults.Watcher = (number, text) =>
        {
            if (faults.Fired is null && text.Contains(folder, StringComparison.Ordinal) && text.Contains(" write ", StringComparison.Ordinal) && ++writes == 2)
            {
                faults.At = number;
            }
        };

        var cut = await CliRunner.Run(game, ["report", "--output", target], files: new FaultyFileSystem(game.Files, faults));

        Assert.Equal(1, cut.ExitCode);
        var partial = Assert.Single(game.Files.Directory.EnumerateFileSystemEntries(folder));
        Assert.Matches(@"^report\.zip\.[0-9a-f]{8}\.partial$", game.Files.Path.GetFileName(partial));
        var error = cut.Error.Replace("{PC}", game.Root, StringComparison.Ordinal).Replace('/', game.Files.Path.DirectorySeparatorChar).Split('\n');
        Assert.Equal($"A part-written file is left at {partial}; delete it.", error[0]);
        Assert.StartsWith($"The report could not be written to {target}: Simulated: ", error[1], StringComparison.Ordinal);
        Assert.Equal(string.Empty, cut.Out);
    }

    [Fact]
    public async Task A_report_given_a_folder_is_named_by_the_time_inside_it()
    {
        var game = FakeGame.Create();
        game.Clock = new FixedClock(new DateTimeOffset(2026, 12, 13, 12, 0, 0, TimeSpan.Zero));
        var folder = game.Files.Path.Combine(game.Root, "Reports");
        game.Files.Directory.CreateDirectory(folder);

        var result = await CliRunner.Run(game, ["report", "--output", folder]);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal([game.Files.Path.Combine(folder, "relight-report-20261213-120000.zip")], game.Files.Directory.EnumerateFileSystemEntries(folder)); // the time in UTC
        Assert.Contains("Written to {PC}/Reports/relight-report-20261213-120000.zip\n", result.Out, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_report_without_output_goes_to_the_desktop_then_the_onedrive_desktop_then_the_current_folder()
    {
        var game = FakeGame.Create();
        game.Clock = new FixedClock(new DateTimeOffset(2026, 12, 13, 12, 0, 0, TimeSpan.Zero));
        const string Name = "relight-report-20261213-120000.zip";
        var home = game.Files.Path.Combine(game.Root, "Users", "Someone");
        var desktop = game.Files.Path.Combine(home, "Desktop");
        var oneDrive = game.Files.Path.Combine(home, "OneDrive", "Desktop");
        game.Environment.Variables["USERPROFILE"] = home;

        // Neither desktop exists: the current folder.
        game.Files.Directory.CreateDirectory(home);
        var here = game.Files.Directory.GetCurrentDirectory();
        Assert.Equal(0, (await CliRunner.Run(game, ["report"])).ExitCode);
        Assert.True(game.Files.File.Exists(game.Files.Path.Combine(here, Name)));

        // The Desktop moved into OneDrive.
        game.Files.Directory.CreateDirectory(oneDrive);
        Assert.Equal(0, (await CliRunner.Run(game, ["report"])).ExitCode);
        Assert.True(game.Files.File.Exists(game.Files.Path.Combine(oneDrive, Name)));

        // The plain Desktop comes first; HOME stands in where there is no USERPROFILE (not Windows).
        game.Files.Directory.CreateDirectory(desktop);
        game.Environment.Variables.Remove("USERPROFILE");
        game.Environment.Variables["HOME"] = home;
        var result = await CliRunner.Run(game, ["report"]);
        Assert.Equal(0, result.ExitCode);
        Assert.True(game.Files.File.Exists(game.Files.Path.Combine(desktop, Name)));
        Assert.Contains("Written to {PC}/Users/Someone/Desktop/" + Name + "\n", result.Out, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_report_output_that_is_not_a_path_is_a_usage_error()
    {
        // A server's name with no share is no folder path: the in-memory disk refuses it as Windows' path rules do. (It
        // takes a NUL character, which the real Path.GetFullPath refuses, and fails later: no use for this test.)
        var game = FakeGame.Create();

        var result = await CliRunner.Run(game, ["report", "--output", "//server"]);

        Assert.Equal(2, result.ExitCode);
        Assert.StartsWith("--output: '//server' is not a path Windows accepts (", result.Error, StringComparison.Ordinal);   // then the file system's own words
        Assert.Equal(string.Empty, result.Out);
    }

    [Fact]
    public async Task Output_to_a_file_or_pipe_with_no_width_given_is_drawn_100_columns_wide()
    {
        var game = FakeGame.Create(new FakeGameOptions { Kmrp = true, Running = true, Ini = false });

        var unknown = await CliRunner.Run(game, ["doctor"], width: null);
        var hundred = await CliRunner.Run(game, ["doctor"], width: 100);

        Assert.Contains(unknown.Out.Split('\n'), line => line.Length > 95); // within a few columns of 100: a default of 80 or 120 would wrap differently
        Assert.All(unknown.Out.Split('\n'), line => Assert.True(line.Length <= 100, line));
        Assert.Equal(hundred.Out, unknown.Out);
    }

    [Fact]
    public async Task A_refusal_by_windows_from_before_the_loader_last_ran_is_over()
    {
        var game = FakeGame.Create();
        game.Rig().Install();
        InstalledAt(game, DateTime.UtcNow.AddDays(-3));
        game.Played(GoodLog);
        game.Files.File.SetLastWriteTimeUtc(game.InGame("relight/relight.log"), DateTime.UtcNow.AddHours(-1));
        game.Crashes.Records.Add(new Relight.Core.Ports.CrashRecord(DateTimeOffset.UtcNow.AddDays(-2), Relight.Core.Ports.CrashKind.Blocked, "binkw32.dll", string.Empty));

        var over = await CliRunner.Run(game, ["verify", "--json"]);

        Assert.Equal(0, over.ExitCode);
        using (var json = JsonDocument.Parse(over.Out))
        {
            var record = json.RootElement.GetProperty("result").GetProperty("checks").EnumerateArray().Single(c => c.GetProperty("id").GetString() == "windows-record");
            Assert.Equal("Pass", record.GetProperty("status").GetString());
            Assert.StartsWith("Windows has recorded no crash of the game in the last seven days. On ", record.GetProperty("detail").GetString(), StringComparison.Ordinal);
            Assert.EndsWith(" it refused to load binkw32.dll, but the loader has started since then, so that is over.", record.GetProperty("detail").GetString(), StringComparison.Ordinal);
        }

        game.Crashes.Records.Add(new Relight.Core.Ports.CrashRecord(DateTimeOffset.UtcNow.AddMinutes(-5), Relight.Core.Ports.CrashKind.Blocked, "binkw32.dll", string.Empty));
        Assert.Equal(1, (await CliRunner.Run(game, ["verify", "--json"])).ExitCode); // refused after the loader last ran: still in force
    }

    [Fact]
    public async Task A_refused_graphics_fix_is_over_only_when_a_newer_log_says_it_loaded()
    {
        // The loader itself loads the graphics fix, so it writes a newer log even on the start where Windows
        // refused the fix: for the fix, only "k1dc loaded" in a log newer than the record ends it (final safety review #2).
        var game = FakeGame.Create();
        game.Rig().Install();
        InstalledAt(game, DateTime.UtcNow.AddDays(-3));
        game.Add("logs/K1DriverCompat.log", LoaderLogBuilder.FixLog);
        game.Crashes.Records.Add(new Relight.Core.Ports.CrashRecord(DateTimeOffset.UtcNow.AddDays(-2), Relight.Core.Ports.CrashKind.Blocked, "k1-modern-driver-compatibility.asi", string.Empty));
        async Task<JsonElement> Record()
        {
            game.Files.File.SetLastWriteTimeUtc(game.InGame("relight/relight.log"), DateTime.UtcNow.AddHours(-1));
            using var json = JsonDocument.Parse((await CliRunner.Run(game, ["verify", "--json"])).Out);
            return json.RootElement.GetProperty("result").GetProperty("checks").EnumerateArray().Single(c => c.GetProperty("id").GetString() == "windows-record").Clone();
        }

        game.Add("relight/relight.log", GoodLog.Replace("k1dc loaded", "k1dc refused: Windows could not load it (error 1455)", StringComparison.Ordinal));
        var refused = await Record();
        Assert.Equal("Fail", refused.GetProperty("status").GetString());
        Assert.Contains("Windows refused to load k1-modern-driver-compatibility.asi", refused.GetProperty("detail").GetString(), StringComparison.Ordinal);

        game.Add("relight/relight.log", GoodLog);
        var loaded = await Record();
        Assert.Equal("Pass", loaded.GetProperty("status").GetString());
        Assert.EndsWith(" it refused to load k1-modern-driver-compatibility.asi, but the graphics fix has loaded since then, so that is over.", loaded.GetProperty("detail").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_heap_advice_follows_the_save_fix_as_it_was_when_the_game_crashed()
    {
        var game = FakeGame.Create();
        game.Rig().Install();
        await game.Files.File.WriteAllTextAsync(game.InGame("relight/relight.cfg"), "enabled=1\r\nk1dc=1\r\nmemfix=1\r\nsavefix=1\r\n", TestContext.Current.CancellationToken);
        InstalledAt(game, DateTime.UtcNow.AddMinutes(-1)); // installed (the fix switched on) after the crash below
        game.Crashes.Records.Add(new Relight.Core.Ports.CrashRecord(DateTimeOffset.UtcNow.AddHours(-5), Relight.Core.Ports.CrashKind.Crash, "ntdll.dll", "c0000374"));

        var result = await CliRunner.Run(game, ["verify", "--json"]);

        Assert.Contains("memory bookkeeping damaged", result.Out, StringComparison.Ordinal);
        Assert.DoesNotContain("--save-fix off", result.Out, StringComparison.Ordinal);
        Assert.Contains("before the current install", result.Out, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_crash_in_a_module_windows_could_not_name_is_said_so_honestly()
    {
        // Event 1000 says "unknown" when the address was in no module it could name (M5f: 0x10020d52, 0.94 s in).
        var game = FakeGame.Create();
        game.Rig().Install();
        game.Crashes.Records.Add(new Relight.Core.Ports.CrashRecord(DateTimeOffset.UtcNow.AddMinutes(-3), Relight.Core.Ports.CrashKind.Crash, "unknown", "c0000005") { Offset = "0x10020d52" });

        var result = await CliRunner.Run(game, ["verify", "--json"]);

        Assert.Contains("crashed in a module Windows could not name (often code loaded or made at run time) at 0x10020d52, code c0000005", result.Out, StringComparison.Ordinal);
        Assert.DoesNotContain("neither Relight's nor the game's", result.Out, StringComparison.Ordinal);
    }

    private static async Task<(string Status, string Detail)> LastRunAfter(FakeGame game, string log, DateTime logWritten, params Relight.Core.Ports.CrashRecord[] records)
    {
        game.Played(log);
        game.Files.File.SetLastWriteTimeUtc(game.InGame("relight/relight.log"), logWritten);
        game.Crashes.Records.AddRange(records);
        var result = await CliRunner.Run(game, ["verify", "--json"]);
        using var json = JsonDocument.Parse(result.Out);
        var check = json.RootElement.GetProperty("result").GetProperty("checks").EnumerateArray().Single(c => c.GetProperty("id").GetString() == "last-run");
        return (check.GetProperty("status").GetString()!, check.GetProperty("detail").GetString()!);
    }

    private static async Task<JsonElement> Check(FakeGame game, string command, string id)
    {
        using var json = JsonDocument.Parse((await CliRunner.Run(game, [command, "--json"])).Out);
        var check = json.RootElement.GetProperty("result").GetProperty("checks").EnumerateArray().SingleOrDefault(c => c.GetProperty("id").GetString() == id);
        return check.ValueKind == JsonValueKind.Undefined ? default : check.Clone(); // Undefined: no such row
    }

    [Fact]
    public async Task Graphics_fix_auto_installs_on_intel_arc_and_status_verify_and_doctor_show_the_nul_guard()
    {
        // M5g: loader 7 hands Intel's OpenGL driver NUL-terminated shader text from the graphics fix (the nul guard).
        // M5h: that worked on a real Arc PC, so the default ('auto', a first install) is on there too.
        var game = FakeGame.Create();
        const string Adapter = Relight.Core.Games.GraphicsAdapters.ClassKey + @"\0000";
        game.Registry.Machine[Adapter + "|DriverDesc"] = "Intel(R) Arc(TM) A770 Graphics";
        game.Registry.Machine[Adapter + "|ProviderName"] = "Intel Corporation";

        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--yes", "--graphics-fix", "off"])).ExitCode);
        Assert.Equal("enabled=1\r\nk1dc=0\r\nmemfix=1\r\n", await game.Files.File.ReadAllTextAsync(game.InGame("relight/relight.cfg"), TestContext.Current.CancellationToken));
        Assert.Contains("'--graphics-fix auto' switches it on", (await Check(game, "doctor", "graphics-card")).GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--yes", "--graphics-fix", "auto"])).ExitCode);
        Assert.Equal("enabled=1\r\nk1dc=1\r\nmemfix=1\r\n", await game.Files.File.ReadAllTextAsync(game.InGame("relight/relight.cfg"), TestContext.Current.CancellationToken));
        var notYet = await Check(game, "doctor", "graphics-card");
        Assert.Equal("Pass", notYet.GetProperty("status").GetString()); // not started yet: a mild note
        Assert.Contains("does not show it at work yet", notYet.GetProperty("detail").GetString(), StringComparison.Ordinal);

        static LoaderLogBuilder Seven() => LoaderLogBuilder.For(7); // 1.0.0-rc.8's loader, the first with the workaround
        game.Add("logs/K1DriverCompat.log", LoaderLogBuilder.FixLog);

        // In, with its counts written twice: the newest wins.
        game.Add("relight/relight.log", Seven().Healthy().NulGuardCounts(1, 2, 2).NulGuardCounts(1, 4, 3, passed: 1).Exit(95000));
        using (var status = JsonDocument.Parse((await CliRunner.Run(game, ["status", "--json"])).Out))
        {
            var guard = status.RootElement.GetProperty("result").GetProperty("relight").GetProperty("lastRun").GetProperty("nulGuard");
            Assert.True(guard.GetProperty("in").GetBoolean());
            Assert.Equal(JsonValueKind.Null, guard.GetProperty("problem").ValueKind);
            Assert.Equal([1u, 4u, 3u, 1u, 0u, 0u, 0u], new[] { "handed", "calls", "terminated", "passed", "noMem", "missing", "declined" }.Select(n => guard.GetProperty(n).GetUInt32()));
        }

        // Loader 10's last count, the lookups it declined: in the JSON beside the others (additive).
        game.Add("relight/relight.log", LoaderLogBuilder.V10().NulGuardCounts(1, 4, 3, passed: 1, declined: 2).Healthy().Exit(95000));
        using (var status = JsonDocument.Parse((await CliRunner.Run(game, ["status", "--json"])).Out))
        {
            Assert.Equal(2u, status.RootElement.GetProperty("result").GetProperty("relight").GetProperty("lastRun").GetProperty("nulGuard").GetProperty("declined").GetUInt32());
        }

        game.Add("relight/relight.log", Seven().Healthy().NulGuardCounts(1, 4, 3, passed: 1).Exit(95000));

        var verify = await CliRunner.Run(game, ["verify", "--json"]);
        Assert.Equal(0, verify.ExitCode);
        var lastRun = await Check(game, "verify", "last-run");
        Assert.Equal("Pass", lastRun.GetProperty("status").GetString());
        Assert.Contains("Intel driver workaround in: 3 program(s) handed over terminated", lastRun.GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Equal(JsonValueKind.Undefined, (await Check(game, "verify", "graphics-card")).ValueKind); // verify shows it only as a warning
        var card = await Check(game, "doctor", "graphics-card");
        Assert.Equal("Pass", card.GetProperty("status").GetString());
        Assert.Contains("was in at the last start (3 program(s) handed over terminated)", card.GetProperty("detail").GetString(), StringComparison.Ordinal);

        // Not in: verify and doctor name the reason.
        game.Add("relight/relight.log", Seven().NulGuardNotIn("the fix does not import GetProcAddress by name").Healthy().NulGuardCounts(0, 0, 0).Exit(95000));
        using (var status = JsonDocument.Parse((await CliRunner.Run(game, ["status", "--json"])).Out))
        {
            var guard = status.RootElement.GetProperty("result").GetProperty("relight").GetProperty("lastRun").GetProperty("nulGuard");
            Assert.False(guard.GetProperty("in").GetBoolean());
            Assert.Equal("the fix does not import GetProcAddress by name", guard.GetProperty("problem").GetString());
        }

        lastRun = await Check(game, "verify", "last-run");
        Assert.Equal("Warn", lastRun.GetProperty("status").GetString());
        Assert.Contains("Relight's workaround for Intel's OpenGL driver is not in: the fix does not import GetProcAddress by name", lastRun.GetProperty("detail").GetString(), StringComparison.Ordinal);
        card = await Check(game, "verify", "graphics-card");
        Assert.Equal("Warn", card.GetProperty("status").GetString());
        Assert.EndsWith("At the last start the workaround was not in: the fix does not import GetProcAddress by name.", card.GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Equal("Warn", (await Check(game, "doctor", "graphics-card")).GetProperty("status").GetString());

        // Missing from a loader 7 log: a worry, and nulGuard is null.
        game.Add("relight/relight.log", Seven().NulGuardLine(null).Healthy().Exit(95000));
        using (var status = JsonDocument.Parse((await CliRunner.Run(game, ["status", "--json"])).Out))
        {
            Assert.Equal(JsonValueKind.Null, status.RootElement.GetProperty("result").GetProperty("relight").GetProperty("lastRun").GetProperty("nulGuard").ValueKind);
        }

        lastRun = await Check(game, "verify", "last-run");
        Assert.Equal("Warn", lastRun.GetProperty("status").GetString());
        Assert.Contains("the loader did not report its Intel driver workaround", lastRun.GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Equal("Pass", (await Check(game, "doctor", "graphics-card")).GetProperty("status").GetString()); // verify's row has the worry
    }

    /// <summary>A good start of loader 6, the first that wrote the times: past half a minute, closed after a minute and a half.</summary>
    private static string TimedLog => LoaderLogBuilder.For(6).Healthy().Exit(95000);

    [Fact]
    public async Task A_windows_crash_record_during_the_last_start_makes_it_a_crash_though_the_log_ends_in_exit()
    {
        // M5f: the game's C runtime closes the game in an orderly way after a crash, so its log ends in "exit".
        // The log's start is its last write minus the exit's time; a crash of the game in between is this start's.
        var game = FakeGame.Create();
        game.Rig().Install();
        var closed = DateTime.UtcNow.AddMinutes(-5);
        var crash = new Relight.Core.Ports.CrashRecord(new DateTimeOffset(closed.AddSeconds(-1)), Relight.Core.Ports.CrashKind.Crash, "igxe2lpgicd32.dll", "c0000005") { Offset = "0x000e10ed" };

        var (status, detail) = await LastRunAfter(game, TimedLog, closed, crash);

        Assert.Equal("Warn", status);
        Assert.StartsWith("The last start crashed: Windows recorded a crash of the game 94 s after it started, in igxe2lpgicd32.dll (the graphics driver) at 0x000e10ed, code c0000005", detail, StringComparison.Ordinal);
        Assert.Contains("ends in an ordinary close", detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_crash_record_during_the_last_start_adds_to_what_the_log_says_and_drops_none_of_it()
    {
        // C# review 4: the crash text replaced the last-run check, so its own worries (here: the graphics fix refused) were lost.
        var game = FakeGame.Create();
        game.Rig().Install();
        var closed = DateTime.UtcNow.AddMinutes(-5);
        var crash = new Relight.Core.Ports.CrashRecord(new DateTimeOffset(closed.AddSeconds(-1)), Relight.Core.Ports.CrashKind.Crash, "swkotor.exe", "c0000005");
        var log = TimedLog.Replace("k1dc loaded", "k1dc refused: fingerprint mismatch, file is 00", StringComparison.Ordinal);

        var (status, detail) = await LastRunAfter(game, log, closed, crash);

        Assert.Equal("Warn", status);
        Assert.StartsWith("The last start crashed:", detail, StringComparison.Ordinal);
        Assert.Contains("k1dc refused: fingerprint mismatch", detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_crash_of_another_start_or_a_log_without_times_leaves_the_last_start_as_it_was()
    {
        var closed = DateTime.UtcNow.AddMinutes(-5);
        var earlier = new Relight.Core.Ports.CrashRecord(new DateTimeOffset(closed.AddHours(-1)), Relight.Core.Ports.CrashKind.Crash, "igxe2lpgicd32.dll", "c0000005");
        var otherProcess = new Relight.Core.Ports.CrashRecord(new DateTimeOffset(closed.AddSeconds(-1)), Relight.Core.Ports.CrashKind.Crash, "igxe2lpgicd32.dll", "c0000005") { ProcessStarted = new DateTimeOffset(closed.AddMinutes(-30)) };
        var inside = new Relight.Core.Ports.CrashRecord(new DateTimeOffset(closed.AddSeconds(-1)), Relight.Core.Ports.CrashKind.Crash, "igxe2lpgicd32.dll", "c0000005");

        var first = FakeGame.Create();
        first.Rig().Install();
        Assert.Equal("Pass", (await LastRunAfter(first, TimedLog, closed, earlier)).Status);

        var second = FakeGame.Create();
        second.Rig().Install();
        Assert.Equal("Pass", (await LastRunAfter(second, TimedLog, closed, otherProcess)).Status);

        var old = FakeGame.Create();
        old.Rig().Install();
        Assert.Equal("Pass", (await LastRunAfter(old, GoodLog, closed, inside)).Status); // loader 4: no times, so no start to compare with
    }

    [Fact]
    public async Task A_heap_fault_with_the_save_fix_on_gets_the_plainest_advice()
    {
        var game = FakeGame.Create();
        game.Rig().Install();
        await game.Files.File.WriteAllTextAsync(game.InGame("relight/relight.cfg"), "enabled=1\r\nk1dc=1\r\nmemfix=1\r\nsavefix=1\r\n", TestContext.Current.CancellationToken);
        InstalledAt(game, DateTime.UtcNow.AddHours(-1)); // the crash below came after the install
        game.Crashes.Records.Add(new Relight.Core.Ports.CrashRecord(DateTimeOffset.UtcNow.AddMinutes(-3), Relight.Core.Ports.CrashKind.Crash, "ntdll.dll", "c0000374"));

        var result = await CliRunner.Run(game, ["verify", "--json"]);

        Assert.Contains("memory bookkeeping damaged", result.Out, StringComparison.Ordinal);
        Assert.Contains("--save-fix off", result.Out, StringComparison.Ordinal);
    }

    /// <summary>A good start of loader 4, which wrote no times: an older Relight's log, still read.</summary>
    private static string GoodLog => LoaderLogBuilder.For(4).Healthy().Exit(0);

    [Fact]
    public async Task Run_starts_the_game_through_steam_waits_until_it_is_closed_and_shows_what_happened()
    {
        var game = FakeGame.Create();
        game.Rig().Install();
        var waits = 0;
        game.Launcher.OnStart = () => { }; // Steam takes a moment: the game is not there at once
        game.OnWait = () =>
        {
            waits++;
            if (waits == 3)
            {
                game.Processes.Running.Add("swkotor");                       // the game appears
            }
            else if (waits == 8)
            {
                game.Add("relight/relight.log", GoodLog);                    // it ran, and was closed
                game.Add("logs/K1DriverCompat.log", LoaderLogBuilder.FixLog);
                game.Processes.Running.Clear();
            }
        };

        var result = await CliRunner.Run(game, ["run"]);

        Assert.Equal(0, result.ExitCode);
        var started = Assert.Single(game.Launcher.Started);
        Assert.Equal("32370", started.SteamAppId);
        Assert.Contains("Asked Steam to start the game", result.Out, StringComparison.Ordinal);
        Assert.Contains("The game has been closed", result.Out, StringComparison.Ordinal);
        Assert.Contains("crash guards applied", result.Out, StringComparison.Ordinal);
        Assert.Equal(8 + 9, waits); // seen gone at the eighth look, then nine more looks to be sure (H-C33)
    }

    [Fact]
    public async Task Run_reports_a_game_that_ended_within_seconds_as_a_failed_start_with_windows_crash_record()
    {
        // M5f: rc.5's "run" said "The game has been closed" for a game that died 0.94 s after it was created.
        var game = FakeGame.Create();
        game.Rig().Install();
        var started = DateTimeOffset.UtcNow.AddMinutes(-1);
        var process = new FakeWatchedProcess(4242, started);
        game.Processes.Game = process;
        game.Crashes.Records.Add(new Relight.Core.Ports.CrashRecord(started.AddHours(-2), Relight.Core.Ports.CrashKind.Crash, "other.dll", "c0000005") { ProcessId = 99 }); // an earlier start
        var waits = 0;
        game.OnWait = () =>
        {
            waits++;
            if (waits == 2)
            {
                game.Processes.Running.Add("swkotor");
            }
            else if (waits == 3)
            {
                process.Ended = new Relight.Core.Ports.ProcessEnd(started.AddMilliseconds(940), 0xC0000005);
                game.Processes.Running.Clear();
                game.Add("relight/relight.log", "relight-loader 6 strikes=0 ui=on\r\napplying t=31\r\nk1dc loaded\r\ndone\r\n\r\nexit t=930\r\n");
                game.Crashes.Records.Add(new Relight.Core.Ports.CrashRecord(started.AddSeconds(2), Relight.Core.Ports.CrashKind.Crash, "unknown", "c0000005") { ProcessId = 4242, Offset = "0x10020d52" });
            }
        };

        var result = await CliRunner.Run(game, ["run"]);

        Assert.Equal(1, result.ExitCode);
        Assert.Contains("The game ended after 0.9 s (exit code 0xC0000005): a failed start.", result.Out, StringComparison.Ordinal);
        Assert.Contains("Windows recorded a crash of this start", result.Out, StringComparison.Ordinal);
        Assert.Contains("a module Windows could not name", result.Out, StringComparison.Ordinal);
        Assert.Contains("0x10020d52", result.Out, StringComparison.Ordinal);
        Assert.DoesNotContain("other.dll", result.Out, StringComparison.Ordinal);
        Assert.Contains("relight report", result.Out, StringComparison.Ordinal);
        Assert.DoesNotContain("The game has been closed", result.Out, StringComparison.Ordinal);
        Assert.True(process.Disposed);
    }

    [Theory]
    [InlineData("odd[1].dll", "0x10")]              // an unknown style: Spectre threw, exit 70
    [InlineData("x[red]y[/].dll", "0x10")]          // a style that exists: it was obeyed, the brackets gone
    [InlineData("plain.dll", "[bold]0x10[/]")]
    public async Task Run_prints_windows_crash_place_as_text_not_as_markup(string module, string offset)
    {
        // F1 / IMP-05: the module and offset come from Windows' event log, and a file name may hold square brackets.
        var game = FakeGame.Create();
        game.Rig().Install();
        var started = DateTimeOffset.UtcNow.AddMinutes(-1);
        var process = new FakeWatchedProcess(4242, started);
        game.Processes.Game = process;
        game.Launcher.OnStart = () => game.Processes.Running.Add("swkotor");
        game.OnWait = () =>
        {
            process.Ended = new Relight.Core.Ports.ProcessEnd(started.AddSeconds(2), 0xC0000005);
            game.Processes.Running.Clear();
            if (game.Crashes.Records.Count == 0)
            {
                game.Crashes.Records.Add(new Relight.Core.Ports.CrashRecord(started.AddSeconds(2), Relight.Core.Ports.CrashKind.Crash, module, "c0000005") { ProcessId = 4242, Offset = offset });
            }
        };

        var result = await CliRunner.Run(game, ["run"]);

        Assert.Equal(1, result.ExitCode);
        Assert.DoesNotContain("did not expect", result.Error, StringComparison.Ordinal);
        Assert.Contains($"Windows recorded a crash of this start: in {module} (a file that is neither Relight's nor the game's) at {offset}, code c0000005.", Flat(result.Out), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_waits_for_the_game_when_steams_stub_hands_a_direct_start_on_to_a_cold_steam()
    {
        // C# review 1: started directly with Steam closed, the exe is Steam's stub; it starts Steam and ends after half a
        // second with code 0, before the game's own code ran (no "gate reached"). A cold Steam takes longer than the ten
        // looks to start the game again. That is no failed start.
        var game = FakeGame.Create(new FakeGameOptions { NoSteam = true });
        game.Rig().Install(gameDir: game.GameFolder);
        var started = DateTimeOffset.UtcNow.AddHours(-1);
        var stub = new FakeWatchedProcess(1, started);
        var real = new FakeWatchedProcess(2, started.AddSeconds(20));
        game.Processes.Game = stub;
        game.Launcher.OnStart = () => game.Processes.Running.Add("swkotor");
        var waits = 0;
        game.OnWait = () =>
        {
            waits++;
            if (waits == 1)
            {
                stub.Ended = new Relight.Core.Ports.ProcessEnd(started.AddSeconds(0.5), 0);
                game.Processes.Running.Clear();
                game.Add("relight/relight.log", "relight-loader 6 strikes=0 ui=on\r\napplying t=40\r\nk1dc loaded\r\n\r\nexit t=480\r\n");
            }
            else if (waits == 20)
            {
                game.Processes.Game = real;                  // Steam is up and starts the game
                game.Processes.Running.Add("swkotor");
            }
            else if (waits == 25)
            {
                real.Ended = new Relight.Core.Ports.ProcessEnd(real.Started.AddMinutes(20), 0);
                game.Played(GoodLog);
                game.Processes.Running.Clear();
            }
        };

        var result = await CliRunner.Run(game, ["run", "--game-dir", game.GameFolder]);

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("Steam is starting the game", result.Out, StringComparison.Ordinal);
        Assert.DoesNotContain("a failed start", result.Out, StringComparison.Ordinal);
        Assert.Contains("The game has been closed (it ran 20 min).", result.Out, StringComparison.Ordinal);
        Assert.Equal([stub, real], game.Processes.Watched); // the stub first, then the game Steam started
        Assert.True(stub.Disposed);
        Assert.True(real.Disposed);
    }

    /// <summary>Output as one line, wherever the screen's width broke a sentence.</summary>
    private static string Flat(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Runs 'run' on a game whose one process ends by itself after a few seconds, leaving this log.</summary>
    private static async Task<CliResult> RunEndingEarly(FakeGame game, double seconds, uint exitCode, string? log, bool json = false, DateTimeOffset? logWritten = null)
    {
        var started = DateTimeOffset.UtcNow.AddMinutes(-1);
        var process = new FakeWatchedProcess(7, started);
        game.Processes.Game = process;
        game.Launcher.OnStart = () => game.Processes.Running.Add("swkotor");
        var waits = 0;
        game.OnWait = () =>
        {
            if (++waits == 1)
            {
                process.Ended = new Relight.Core.Ports.ProcessEnd(started.AddSeconds(seconds), exitCode);
                game.Processes.Running.Clear();
                if (log is not null)
                {
                    game.Add("relight/relight.log", log);
                    game.Files.File.SetLastWriteTimeUtc(game.InGame("relight/relight.log"), (logWritten ?? started.AddSeconds(seconds)).UtcDateTime);
                }
            }
        };
        return await CliRunner.Run(game, json ? ["run", "--json"] : ["run"]);
    }

    [Theory]
    [InlineData(1, "stopped: the last start did not finish; nothing is applied this time")]
    [InlineData(2, "stopped: two starts in a row did not finish; switched off until 'relight install' is run")]
    public async Task Run_reports_a_start_the_crash_guard_skipped_as_such_and_does_not_wait_for_steam(int strikes, string stopped)
    {
        // L2: no "applying", so no gate line: an early end with code 0 was taken for Steam's stub handing the start on,
        // and run waited three minutes for a game that was not coming.
        var game = FakeGame.Create();
        game.Rig().Install();

        var result = await RunEndingEarly(game, 8, 0, LoaderLogBuilder.V9().Strikes(strikes).SkippedByGuard().Exit(7990));

        Assert.Equal(1, result.ExitCode);
        Assert.DoesNotContain("Steam is starting the game", result.Out, StringComparison.Ordinal);
        Assert.DoesNotContain("did not appear", result.Error, StringComparison.Ordinal);
        Assert.Contains("The game ended after 8.0 s (exit code 0): an early end, within 15 s of its start.", result.Out, StringComparison.Ordinal);
        Assert.Contains($"Relight had applied nothing on that start: the loader {stopped}. Run 'relight report' now", Flat(result.Out), StringComparison.Ordinal);
        Assert.DoesNotContain("a failed start", result.Out, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_does_not_call_a_close_after_twelve_seconds_a_crash_the_guard_counts()
    {
        // L1: the tool's "ended early" is 15 s of the process; the crash guard's rule is an exit under 10 s after
        // "applying". In between, run said "a failed start" over a verify that passed.
        var game = FakeGame.Create();
        game.Rig().Install();
        string log = LoaderLogBuilder.V9().GraphicsFixOff().Exit(12000);

        var result = await RunEndingEarly(game, 12.1, 0, log);

        Assert.Equal(1, result.ExitCode);
        Assert.Contains("The game ended after 12 s (exit code 0): an early end, within 15 s of its start.", result.Out, StringComparison.Ordinal);
        Assert.Contains("Relight's crash guard does not count this start: its log ends in an ordinary close 10 s or more after Relight began changing the game. The next start applies everything again.", Flat(result.Out), StringComparison.Ordinal);
        Assert.DoesNotContain("a failed start", result.Out, StringComparison.Ordinal);

        using var json = JsonDocument.Parse((await RunEndingEarly(game, 12.1, 0, log, json: true)).Out);
        Assert.Equal("ended-early", json.RootElement.GetProperty("result").GetProperty("outcome").GetString());
        Assert.Equal("The game ended after 12 s (exit code 0): an early end, within 15 s of its start.", json.RootElement.GetProperty("result").GetProperty("summary").GetString());
    }

    [Theory]
    [InlineData(3.5, 0u, 3400u, "The game ended after 3.5 s (exit code 0): a failed start.")]    // the guard's quick exit
    [InlineData(12.1, 3u, 12000u, "The game ended after 12 s (exit code 3): a failed start.")]   // an error code
    public async Task Run_still_calls_an_early_end_with_a_sign_of_failure_a_failed_start(double seconds, uint code, uint exit, string expected)
    {
        var game = FakeGame.Create();
        game.Rig().Install();

        var result = await RunEndingEarly(game, seconds, code, LoaderLogBuilder.V9().GraphicsFixOff().Exit(exit));

        Assert.Equal(1, result.ExitCode);
        Assert.Contains(expected, result.Out, StringComparison.Ordinal);
        Assert.DoesNotContain("does not count", result.Out, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_does_not_read_an_earlier_starts_log_as_the_log_of_steams_stub()
    {
        // The stub ended before the loader had created its log: the log on disk is an earlier, whole session's, with
        // "gate reached". Read as the stub's it made the hand-on a failed start (M6).
        var game = FakeGame.Create(new FakeGameOptions { NoSteam = true });
        game.Rig().Install(gameDir: game.GameFolder);
        var started = DateTimeOffset.UtcNow.AddHours(-1);
        game.Add("relight/relight.log", LoaderLogBuilder.V9().GraphicsFixOff().Healthy().Exit(900000));
        game.Files.File.SetLastWriteTimeUtc(game.InGame("relight/relight.log"), started.AddDays(-1).UtcDateTime);
        var stub = new FakeWatchedProcess(1, started);
        var real = new FakeWatchedProcess(2, started.AddSeconds(20));
        game.Processes.Game = stub;
        game.Launcher.OnStart = () => game.Processes.Running.Add("swkotor");
        var waits = 0;
        game.OnWait = () =>
        {
            waits++;
            if (waits == 1)
            {
                stub.Ended = new Relight.Core.Ports.ProcessEnd(started.AddSeconds(0.3), 0);
                game.Processes.Running.Clear();
            }
            else if (waits == 20)
            {
                game.Processes.Game = real;
                game.Processes.Running.Add("swkotor");
            }
            else if (waits == 25)
            {
                real.Ended = new Relight.Core.Ports.ProcessEnd(real.Started.AddMinutes(20), 0);
                game.Played(GoodLog);
                game.Processes.Running.Clear();
            }
        };

        var result = await CliRunner.Run(game, ["run", "--game-dir", game.GameFolder]);

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("Steam is starting the game", result.Out, StringComparison.Ordinal);
        Assert.DoesNotContain("The game ended after", result.Out, StringComparison.Ordinal);
        Assert.Contains("The game has been closed (it ran 20 min).", result.Out, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_as_json_names_a_start_that_ended_early_with_its_lifetime_and_exit_code()
    {
        var game = FakeGame.Create();
        game.Rig().Install();
        var started = DateTimeOffset.UtcNow.AddMinutes(-1);
        var process = new FakeWatchedProcess(7, started);
        game.Processes.Game = process;
        game.Launcher.OnStart = () => game.Processes.Running.Add("swkotor");
        game.OnWait = () =>
        {
            process.Ended = new Relight.Core.Ports.ProcessEnd(started.AddSeconds(3.5), 3);
            game.Processes.Running.Clear();
        };

        var result = await CliRunner.Run(game, ["run", "--json"]);

        Assert.Equal(1, result.ExitCode);
        using var json = JsonDocument.Parse(result.Out);
        var run = json.RootElement.GetProperty("result");
        Assert.Equal("ended-early", run.GetProperty("outcome").GetString());
        Assert.Equal(3.5, run.GetProperty("seconds").GetDouble());
        Assert.Equal("3", run.GetProperty("exitCode").GetString());
        Assert.Equal(JsonValueKind.Null, run.GetProperty("crash").ValueKind);
    }

    [Fact]
    public async Task Run_says_how_long_the_game_ran_and_a_short_first_process_of_steams_wrapper_is_no_failed_start()
    {
        var game = FakeGame.Create();
        game.Rig().Install();
        var started = DateTimeOffset.UtcNow.AddHours(-1);
        var wrapper = new FakeWatchedProcess(1, started);
        var real = new FakeWatchedProcess(2, started.AddSeconds(3));
        game.Processes.Game = wrapper;
        game.Launcher.OnStart = () => game.Processes.Running.Add("swkotor");
        var waits = 0;
        game.OnWait = () =>
        {
            waits++;
            if (waits == 1)
            {
                wrapper.Ended = new Relight.Core.Ports.ProcessEnd(started.AddSeconds(1), 0); // Steam's wrapper ends the first process...
                game.Processes.Game = real;                                                  // ...and starts the game again
            }
            else if (waits == 4)
            {
                real.Ended = new Relight.Core.Ports.ProcessEnd(real.Started.AddMinutes(25), 0);
                game.Played(GoodLog);
                game.Processes.Running.Clear();
            }
        };

        var result = await CliRunner.Run(game, ["run"]);

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("The game has been closed (it ran 25 min).", result.Out, StringComparison.Ordinal);
        Assert.DoesNotContain("ended after", result.Out, StringComparison.Ordinal);
        Assert.True(wrapper.Disposed);
        Assert.True(real.Disposed);
    }

    [Fact]
    public async Task Run_is_not_fooled_by_the_game_vanishing_for_a_moment_while_steam_starts_it_again()
    {
        // Started directly, Steam's wrapper may end the first process and start the game again (H-C33).
        var game = FakeGame.Create(new FakeGameOptions { NoSteam = true });
        game.Rig().Install(gameDir: game.GameFolder);
        game.Launcher.OnStart = () => game.Processes.Running.Add("swkotor");
        var waits = 0;
        game.OnWait = () =>
        {
            waits++;
            if (waits == 2)
            {
                game.Processes.Running.Clear();                              // the wrapper ends...
            }
            else if (waits == 6)
            {
                game.Processes.Running.Add("swkotor");                       // ...and the game is back five seconds later
            }
            else if (waits == 9)
            {
                game.Add("relight/relight.log", GoodLog);                    // it ran, and was closed
                game.Add("logs/K1DriverCompat.log", LoaderLogBuilder.FixLog);
                game.Processes.Running.Clear();
            }
        };

        var result = await CliRunner.Run(game, ["run", "--game-dir", game.GameFolder]);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal(9 + 9, waits); // closed only after ten looks in a row without it
        Assert.Single(game.Launcher.Started);
        Assert.Contains("crash guards applied", result.Out, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_starts_a_copy_given_with_game_dir_directly_and_no_wait_returns_at_once()
    {
        var game = FakeGame.Create(new FakeGameOptions { NoSteam = true });
        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--yes", "--game-dir", game.GameFolder])).ExitCode);

        var result = await CliRunner.Run(game, ["run", "--no-wait", "--game-dir", game.GameFolder]);

        Assert.Equal(0, result.ExitCode);
        var started = Assert.Single(game.Launcher.Started);
        Assert.Null(started.SteamAppId);
        Assert.Equal(game.GameFolder, started.GamePath);
        Assert.Equal($"Started {game.GameFolder.Replace(game.Root, "{PC}", StringComparison.Ordinal).Replace('\\', '/')}/swkotor.exe.\nNot waiting. Run 'relight verify' after you have closed the game.\n", result.Out); // without --resolution, no word about the size
    }

    [Fact]
    public async Task Run_without_a_size_warns_with_advice_when_elevated_and_still_starts_the_game()
    {
        // M5e audit L6: starting the game changes nothing, so it is not refused; but a copy started directly runs elevated too.
        var game = FakeGame.Create(new FakeGameOptions { NoSteam = true });
        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--yes", "--game-dir", game.GameFolder])).ExitCode);
        game.Token.Elevation = Relight.Core.Ports.TokenElevation.Full;

        var result = await CliRunner.Run(game, ["run", "--no-wait", "--game-dir", game.GameFolder]);

        Assert.Equal(0, result.ExitCode);
        Assert.Single(game.Launcher.Started);
        Assert.Contains("running as administrator", result.Error, StringComparison.Ordinal);
        Assert.Contains("not-as-administrator terminal", result.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("administrator", result.Out, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_with_a_new_size_changes_the_size_and_nothing_else_then_starts_the_game()
    {
        var game = FakeGame.Create();
        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--yes", "--resolution", "1920x1200", "--graphics-fix", "off", "--save-fix", "observe"])).ExitCode);
        var planned = await CliRunner.Run(game, ["install", "--resolution", "1920x1080", "--dry-run", "--json"]);
        var cfg = await game.Files.File.ReadAllTextAsync(game.InGame("relight/relight.cfg"), TestContext.Current.CancellationToken);
        var ini = await game.Files.File.ReadAllTextAsync(game.InGame("swkotor.ini"), TestContext.Current.CancellationToken);
        var before = game.Snapshot();

        var result = await CliRunner.Run(game, ["run", "--resolution", "1920x1080", "--yes", "--no-wait", "--json"]);

        Assert.Equal(0, result.ExitCode);
        Assert.Single(game.Launcher.Started);
        using var json = JsonDocument.Parse(result.Out);
        using var install = JsonDocument.Parse(planned.Out);
        var run = json.RootElement.GetProperty("result");
        Assert.Equal("started", run.GetProperty("outcome").GetString());
        Assert.Equal("done", run.GetProperty("resolution").GetProperty("outcome").GetString());
        // The same plan install would make for the size alone: nothing else of what is set up moves.
        static string[] Steps(JsonElement plan) => [.. plan.EnumerateArray().Select(s => s.GetProperty("text").GetString() + (s.GetProperty("alreadyDone").GetBoolean() ? "  (already so)" : string.Empty))];
        Assert.Equal(Steps(install.RootElement.GetProperty("result").GetProperty("plan")), Steps(run.GetProperty("resolution").GetProperty("plan")));
        Assert.Equal(cfg.Replace("height=1200", "height=1080", StringComparison.Ordinal), await game.Files.File.ReadAllTextAsync(game.InGame("relight/relight.cfg"), TestContext.Current.CancellationToken));
        Assert.Equal(ini.Replace("Height=1200", "Height=1080", StringComparison.Ordinal), await game.Files.File.ReadAllTextAsync(game.InGame("swkotor.ini"), TestContext.Current.CancellationToken));
        var after = game.Snapshot();
        Assert.Equal([game.InGame("relight/relight.cfg"), game.InGame("swkotor.ini")], after.Keys.Where(k => !before.TryGetValue(k, out var then) || then != after[k]).Order(StringComparer.Ordinal));
        Assert.Equal(before.Keys.Order(StringComparer.Ordinal), after.Keys.Order(StringComparer.Ordinal)); // no file, folder or registry value came or went
    }

    [Fact]
    public async Task Run_with_the_size_already_recorded_still_puts_back_a_settings_file_changed_since()
    {
        // Installed at 1920x1200, then swkotor.ini changed back by hand (or by the game): the record says
        // 1920x1200, the disk says 1280. The same size is not "nothing to change" (final differential review F3).
        var game = FakeGame.Create();
        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--yes", "--resolution", "1920x1200"])).ExitCode);
        var ini = await game.Files.File.ReadAllTextAsync(game.InGame("swkotor.ini"), TestContext.Current.CancellationToken);
        Assert.Contains("Width=1920", ini, StringComparison.Ordinal);
        await game.Files.File.WriteAllTextAsync(game.InGame("swkotor.ini"), ini.Replace("Width=1920", "Width=1280", StringComparison.Ordinal), TestContext.Current.CancellationToken);

        var result = await CliRunner.Run(game, ["run", "--resolution", "1920x1200", "--yes", "--no-wait"]);

        Assert.Equal(0, result.ExitCode);
        Assert.DoesNotContain("nothing to change", result.Out, StringComparison.Ordinal);
        Assert.Equal(ini, await game.Files.File.ReadAllTextAsync(game.InGame("swkotor.ini"), TestContext.Current.CancellationToken));
        Assert.Single(game.Launcher.Started);

        // Run once more: now nothing is to change, and the game starts again without a question.
        var again = await CliRunner.Run(game, ["run", "--resolution", "1920x1200", "--no-wait"]);
        Assert.Equal(0, again.ExitCode);
        Assert.StartsWith("Widescreen is already set up for 1920x1200: nothing to change.\n", again.Out, StringComparison.Ordinal);
        Assert.Equal(2, game.Launcher.Started.Count);
    }

    [Fact]
    public async Task Run_with_a_size_starts_nothing_when_it_is_refused_cancelled_or_not_understood()
    {
        var notInstalled = FakeGame.Create();
        var first = await CliRunner.Run(notInstalled, ["run", "--resolution", "1920x1080", "--yes"]);
        Assert.Equal(3, first.ExitCode);
        Assert.Equal("Relight is not installed in this game. Run 'relight install' first (or start the game from Steam as usual).\n", first.Error);
        Assert.Empty(notInstalled.Launcher.Started);

        var game = FakeGame.Create();
        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--yes", "--resolution", "1920x1200"])).ExitCode);
        var before = game.Snapshot();

        var notAsked = await CliRunner.Run(game, ["run", "--resolution", "1920x1080", "--no-wait", "--json"]); // --json never asks
        Assert.Equal(3, notAsked.ExitCode);
        Assert.Equal("Not confirmed. Run this in a terminal and answer the question, or add --yes.\nThe game was not started.\n", notAsked.Error); // with --json, words for people go to stderr
        using (var json = JsonDocument.Parse(notAsked.Out))
        {
            Assert.Equal("not-started", json.RootElement.GetProperty("result").GetProperty("outcome").GetString());
            Assert.Equal("refused", json.RootElement.GetProperty("result").GetProperty("resolution").GetProperty("outcome").GetString());
        }

        var no = await CliRunner.Run(game, ["run", "--resolution", "1920x1080", "--no-wait"], typed: "n\n");
        Assert.Equal(130, no.ExitCode);
        Assert.EndsWith("Cancelled. Nothing was changed.\nThe game was not started.\n", no.Out, StringComparison.Ordinal);

        game.Processes.Running.Add("swkotor");
        Assert.Equal(3, (await CliRunner.Run(game, ["run", "--resolution", "1920x1080", "--yes"])).ExitCode);
        game.Processes.Running.Clear();

        var garbled = await CliRunner.Run(game, ["run", "--resolution", "wide", "--yes"]);
        Assert.Equal(2, garbled.ExitCode);
        Assert.Equal("--resolution: 'wide' is not 'native', 'off' or a size such as 1920x1200.\n", garbled.Error);

        Assert.Empty(game.Launcher.Started);
        Assert.Equal(before, game.Snapshot());
    }

    [Fact]
    public async Task Run_looks_at_the_exe_again_just_before_it_starts_the_game()
    {
        // M5e A3: an exe swapped while the size was being changed (or since the first look) is not started.
        var game = FakeGame.Create();
        Assert.Equal(0, (await CliRunner.Run(game, ["install", "--yes"])).ExitCode);
        game.Lock.OnRelease = () => game.Files.File.WriteAllBytes(game.InGame("swkotor.exe"), FakeExe.Build(FakeExeLayout.Clean, seed: 99));

        var result = await CliRunner.Run(game, ["run", "--resolution", "1920x1200", "--yes"]);

        Assert.Equal(3, result.ExitCode);
        Assert.Contains("exe", result.Error, StringComparison.Ordinal);
        Assert.Contains("not started", result.Error, StringComparison.Ordinal);
        Assert.Empty(game.Launcher.Started);

        // And at the first look: an exe that is not Steam's own is never started.
        var unknown = FakeGame.Create();
        unknown.Rig().Install();
        await unknown.Files.File.WriteAllBytesAsync(unknown.InGame("swkotor.exe"), FakeExe.Build(FakeExeLayout.Clean, seed: 99), TestContext.Current.CancellationToken);
        Assert.Equal(3, (await CliRunner.Run(unknown, ["run"])).ExitCode);
        Assert.Empty(unknown.Launcher.Started);
    }

    [Fact]
    public async Task Run_warns_when_flawless_widescreen_is_running_and_still_starts_the_game()
    {
        // H-K3 (M5e A4): two programs changing the game's size from two sides; a warning, not a refusal.
        var game = FakeGame.Create();
        game.Rig().Install();
        game.Processes.Running.Add("FlawlessWidescreen");

        var result = await CliRunner.Run(game, ["run", "--no-wait"]);

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("Flawless Widescreen is running", result.Out + result.Error, StringComparison.Ordinal);
        Assert.Single(game.Launcher.Started);
    }

    [Fact]
    public async Task Run_refuses_what_makes_no_sense_and_starts_nothing()
    {
        var notInstalled = FakeGame.Create();
        var first = await CliRunner.Run(notInstalled, ["run"]);
        Assert.Equal(3, first.ExitCode);
        Assert.Contains("not installed", first.Error, StringComparison.Ordinal);
        Assert.Empty(notInstalled.Launcher.Started);

        var running = FakeGame.Create();
        running.Rig().Install();
        running.Processes.Running.Add("swkotor");
        Assert.Equal(3, (await CliRunner.Run(running, ["run"])).ExitCode);
        Assert.Empty(running.Launcher.Started);

        var reverted = FakeGame.Create();
        reverted.Rig().Install();
        reverted.SteamVerify();
        var third = await CliRunner.Run(reverted, ["run"]);
        Assert.Equal(3, third.ExitCode);
        Assert.Contains("relight verify", third.Error, StringComparison.Ordinal);

        var elsewhere = FakeGame.Create();
        elsewhere.Rig().Install();
        elsewhere.Launcher.Available = false;
        Assert.Equal(3, (await CliRunner.Run(elsewhere, ["run"])).ExitCode);
    }

    [Fact]
    public async Task Run_gives_up_waiting_for_a_game_that_never_appears_and_ctrl_c_only_stops_the_waiting()
    {
        var never = FakeGame.Create();
        never.Rig().Install();
        var waits = 0;
        never.OnWait = () => waits++;
        var gaveUp = await CliRunner.Run(never, ["run"]);
        Assert.Equal(1, gaveUp.ExitCode);
        Assert.Equal(180, waits);
        Assert.Contains("did not appear within three minutes", gaveUp.Error, StringComparison.Ordinal);

        var game = FakeGame.Create();
        game.Rig().Install();
        using var stop = new CancellationTokenSource();
        game.Stop = stop.Token;
        game.Launcher.OnStart = () => game.Processes.Running.Add("swkotor");
        var seen = 0;
        game.OnWait = () =>
        {
            if (++seen == 4)
            {
                stop.Cancel(); // the user presses Ctrl+C while the game runs
            }
        };

        var result = await CliRunner.Run(game, ["run"]);

        Assert.Equal(130, result.ExitCode);
        Assert.Contains("The game was left alone", result.Out, StringComparison.Ordinal);
        Assert.Contains("swkotor", game.Processes.Running); // nothing stopped it
    }

    [Fact]
    public async Task The_short_and_the_usual_verbosity_forms_are_understood()
    {
        foreach (var quiet in new string[][] { ["-q"], ["--quiet"], ["--verbosity", "q"], ["--verbosity", "minimal"] })
        {
            var result = await CliRunner.Run(FakeGame.Create(), ["install", "--yes", .. quiet]);
            Assert.Equal(0, result.ExitCode);
            Assert.Single(result.Out.Split('\n', StringSplitOptions.RemoveEmptyEntries));
        }

        foreach (var loud in new string[][] { ["-v"], ["--verbose"], ["--verbosity", "d"], ["--verbosity", "diagnostic"] })
        {
            Assert.Contains("EXACTLY", (await CliRunner.Run(FakeGame.Create(), ["install", "--dry-run", .. loud])).Out, StringComparison.Ordinal);
        }

        Assert.Equal(2, (await CliRunner.Run(FakeGame.Create(), ["status", "-q"])).ExitCode); // only where it means something
    }

    [Fact]
    public async Task Relights_own_logs_older_than_a_month_are_cleared_and_nothing_else_in_that_folder()
    {
        var game = FakeGame.Create();
        var logs = game.Files.Path.Combine(game.Environment.DataFolder, "logs");
        game.Files.Directory.CreateDirectory(logs);
        string Make(string name, int daysOld)
        {
            var path = game.Files.Path.Combine(logs, name);
            game.Files.File.WriteAllText(path, "x");
            game.Files.File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-daysOld));
            return path;
        }

        var oldLog = Make("relight-20200101.log", 400);
        var oldCrash = Make("crash-20200101-000000.txt", 400);
        var recent = Make("relight-20261201.log", 3);
        var theirs = Make("my-notes.txt", 400);

        await CliRunner.Run(game, ["status"]);

        Assert.False(game.Files.File.Exists(oldLog));
        Assert.False(game.Files.File.Exists(oldCrash));
        Assert.True(game.Files.File.Exists(recent));
        Assert.True(game.Files.File.Exists(theirs));
    }

    [Fact]
    public async Task The_emblem_is_shown_only_on_a_colour_terminal_wide_enough_for_it()
    {
        var rich = await CliRunner.Run(FakeGame.Create(), [], forceColor: true);
        var drawn = System.Text.RegularExpressions.Regex.Replace(rich.Out, Escape + "\\[[0-9;]*m", string.Empty);
        foreach (var row in EmblemRows())
        {
            Assert.Contains("  " + row, drawn, StringComparison.Ordinal); // every row of the shown emblem, whole
        }

        Assert.Contains("GET STARTED", rich.Out, StringComparison.Ordinal);

        var plain = await CliRunner.Run(FakeGame.Create(), []);
        Assert.DoesNotContain("@@@@", plain.Out, StringComparison.Ordinal);
        Assert.StartsWith("RELIGHT", plain.Out, StringComparison.Ordinal);
        Assert.Contains("GET STARTED", plain.Out, StringComparison.Ordinal);
    }

    [Fact]
    public void The_emblem_is_44_to_48_columns_by_20_to_22_rows_drawn_only_from_the_ramp_and_mirror_symmetric()
    {
        var rows = Terminal.Emblem.RowsOf();
        Assert.InRange(rows.Length, 20, 22);
        var width = rows.Max(r => r.Length);
        Assert.InRange(width, 44, 48);
        Assert.All(rows, row => Assert.All(row, c => Assert.True(c == ' ' || Terminal.Emblem.Ramp.Contains(c, StringComparison.Ordinal), $"'{c}' is not on the ramp")));
        foreach (var row in rows)
        {
            var padded = row.PadRight(width);
            Assert.Equal(padded, new string([.. padded.Reverse()])); // left matches right
        }

        Assert.Equal(rows, rows.AsEnumerable().Reverse()); // top matches bottom
        var middle = rows[rows.Length / 2].PadRight(width);
        Assert.InRange(rows.Sum(r => r.Count(c => c == '@')), 1, 12); // a hot core, only a few cells of it
        Assert.Equal('@', middle[width / 2]);
    }

    [Fact]
    public async Task When_windows_cannot_start_the_game_run_says_so_with_exit_1_not_70()
    {
        var game = FakeGame.Create();
        game.Rig().Install();
        game.Launcher.Fault = new System.ComponentModel.Win32Exception("The system cannot find the file specified.");

        var result = await CliRunner.Run(game, ["run"]);

        Assert.Equal(1, result.ExitCode);
        Assert.Contains("Windows could not start the game", result.Error, StringComparison.Ordinal);
        Assert.Contains("Is Steam installed?", result.Error, StringComparison.Ordinal);
        Assert.DoesNotContain(game.Files.AllFiles, f => game.Files.Path.GetFileName(f).StartsWith("crash-", StringComparison.Ordinal));
    }

    private static string[] EmblemRows()
    {
        using var stream = typeof(RelightApp).Assembly.GetManifestResourceStream("emblem-forge.txt")!; // the default
        using var reader = new StreamReader(stream);
        return [.. reader.ReadToEnd().Split('\n').Select(l => l.TrimEnd('\r', ' ')).Where(l => l.Length > 0)];
    }
}
