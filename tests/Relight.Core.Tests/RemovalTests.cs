using System.IO.Abstractions.TestingHelpers;
using Relight.Core.Changes;
using Relight.Core.Doctor;
using Relight.Core.Games;
using Relight.Core.Reports;
using Relight.TestKit;

namespace Relight.Core.Tests;

/// <summary>Leaving nothing behind, and collecting a report without giving names away.</summary>
public class RemovalTests
{
    private static (FakeGame Game, Rig Rig) Installed(bool withSaves = true)
    {
        var game = FakeGame.Create();
        if (withSaves)
        {
            game.Add("saves/000001 - Game1/savenfo.res", "a save");
        }

        var rig = game.Rig();
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        return (game, rig);
    }

    [Fact]
    public void A_record_set_aside_twice_in_the_same_second_keeps_both()
    {
        // M5e audit L4: a record set aside is never deleted (rule 4a), not even by a second one with the same stamp.
        var (game, rig) = Installed(withSaves: false);
        var record = game.Files.Path.Combine(rig.Journals.FolderFor(game.GameFolder), "journal.json");
        game.Files.File.WriteAllText(record, "first unreadable record");
        var first = rig.Journals.SetAside(game.GameFolder, "20261214-120000");
        game.Files.File.WriteAllText(record, "second unreadable record");
        var second = rig.Journals.SetAside(game.GameFolder, "20261214-120000");

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.NotEqual(first, second);
        Assert.Equal("first unreadable record", game.Files.File.ReadAllText(first));
        Assert.Equal("second unreadable record", game.Files.File.ReadAllText(second));
        Assert.EndsWith("journal.set-aside-20261214-120000-2.json", second, StringComparison.Ordinal);
        Assert.True(System.IO.Enumeration.FileSystemName.MatchesSimpleExpression(ChangeEngine.SetAsidePattern, game.Files.Path.GetFileName(second)));
    }

    private static ChangeResult Remove(Rig rig, RemovalOptions options)
    {
        var plan = rig.Removal.Plan(rig.Inspector.Inspect(null), options, "t");
        Assert.Empty(plan.Refusals);
        var result = plan.Journal is null ? new ChangeResult(ChangeOutcome.Done, [], []) : rig.Engine.Remove(plan.Journal, options.RestoreSettingsFile);
        return result.Outcome == ChangeOutcome.Done && options.Purge ? rig.Engine.Purge(plan.GamePath!, options.DeleteSavesBackup, result) : result;
    }

    [Fact]
    public void A_plain_uninstall_keeps_the_saves_copy_and_says_where_everything_is()
    {
        var (game, rig) = Installed();

        var plan = rig.Removal.Plan(rig.Inspector.Inspect(null), new RemovalOptions(false), "t");

        Assert.Contains(plan.Notes, n => n.Contains("saves-", StringComparison.Ordinal) && n.Contains("not touched", StringComparison.Ordinal));
        Assert.Contains(plan.Notes, n => n.Contains("--purge", StringComparison.Ordinal));
        Assert.DoesNotContain(plan.Steps, s => s.Text.Contains("record and logs", StringComparison.Ordinal));
        Assert.Equal(ChangeOutcome.Done, Remove(rig, new RemovalOptions(false)).Outcome);
        Assert.Single(rig.Removal.SavesBackups(game.GameFolder));
    }

    [Fact]
    public void Purge_removes_the_record_and_keeps_the_saves_copy_unless_told_otherwise()
    {
        var (game, rig) = Installed();
        var folder = rig.Journals.FolderFor(game.GameFolder);

        var plan = rig.Removal.Plan(rig.Inspector.Inspect(null), new RemovalOptions(false, Purge: true), "t");
        Assert.Contains(plan.Steps, s => s.Text.Contains("record and logs", StringComparison.Ordinal));
        Assert.Contains(plan.Notes, n => n.Contains("--delete-saves-backup", StringComparison.Ordinal));
        Assert.DoesNotContain(plan.Steps, s => s.Text.Contains("Delete the copy of your saves", StringComparison.Ordinal));

        Assert.Equal(ChangeOutcome.Done, Remove(rig, new RemovalOptions(false, Purge: true)).Outcome);

        var copy = Assert.Single(rig.Removal.SavesBackups(game.GameFolder));
        Assert.Equal("a save", game.Files.File.ReadAllText(game.Files.Path.Combine(copy, "000001 - Game1", "savenfo.res")));
        Assert.Equal([game.Files.Path.Combine(folder, "backups")], game.Files.Directory.EnumerateFileSystemEntries(folder));
        Assert.Equal("a save", game.Files.File.ReadAllText(game.InGame("saves/000001 - Game1/savenfo.res")));
    }

    [Fact]
    public void After_a_purge_that_keeps_the_saves_copy_only_that_copy_is_left()
    {
        var (game, rig) = Installed();
        var logs = game.Files.Path.Combine(game.Environment.DataFolder, "logs");
        game.Files.Directory.CreateDirectory(logs);
        game.Files.File.WriteAllText(game.Files.Path.Combine(logs, "relight-20261213.log"), "x");
        var plan = rig.Removal.Plan(rig.Inspector.Inspect(null), new RemovalOptions(false, Purge: true), "t");
        Assert.False(plan.LeavesNothing);

        Remove(rig, new RemovalOptions(false, Purge: true));
        ChangeEngine.TidyDataFolder(game.Files, game.Environment.DataFolder);

        var left = game.Files.AllFiles.Where(f => f.StartsWith(game.Environment.DataFolder, StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(left);
        Assert.All(left, f => Assert.Contains("saves-", f, StringComparison.Ordinal));
        Assert.True(rig.Removal.Plan(rig.Inspector.Inspect(null), new RemovalOptions(false, true, true), "t").LeavesNothing);
    }

    [Fact]
    public void Purge_with_the_saves_copy_leaves_nothing_of_relight_on_the_pc()
    {
        var game = FakeGame.Create();
        game.Add("saves/000001 - Game1/savenfo.res", "a save");
        var before = game.Snapshot();
        var rig = game.Rig();
        rig.Install();

        var plan = rig.Removal.Plan(rig.Inspector.Inspect(null), new RemovalOptions(false, true, true), "t");
        Assert.Contains(plan.Steps, s => s.Text.Contains("Delete the copy of your saves", StringComparison.Ordinal));
        Assert.Equal(ChangeOutcome.Done, Remove(rig, new RemovalOptions(false, true, true)).Outcome);
        ChangeEngine.TidyDataFolder(game.Files, game.Environment.DataFolder);

        Assert.False(game.Files.Directory.Exists(game.Environment.DataFolder));
        Assert.Equal(before, game.Snapshot());
        Assert.DoesNotContain(game.Files.AllFiles, f => f.Contains("Relight", StringComparison.OrdinalIgnoreCase) || f.Contains("relight", StringComparison.Ordinal));
    }

    [Fact]
    public void Purge_removes_the_mark_relight_left_in_a_data_folder_named_by_variable()
    {
        // M5e A3: a folder given as RELIGHT_HOME carries Relight's mark from its first use; purge takes it away too.
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install();
        game.Files.AddFile(game.Files.Path.Combine(game.Environment.DataFolder, GameFiles.DataFolderMarker), new MockFileData("Relight's data folder"));

        Assert.Equal(ChangeOutcome.Done, Remove(rig, new RemovalOptions(false, true, true)).Outcome);
        Assert.Empty(ChangeEngine.TidyDataFolder(game.Files, game.Environment.DataFolder));

        Assert.False(game.Files.Directory.Exists(game.Environment.DataFolder));
    }

    [Fact]
    public void Purge_after_an_earlier_plain_uninstall_still_cleans_up()
    {
        var (game, rig) = Installed();
        Remove(rig, new RemovalOptions(false));

        var nothing = rig.Removal.Plan(rig.Inspector.Inspect(null), new RemovalOptions(false), "t");
        Assert.True(nothing.NothingToDo);

        var plan = rig.Removal.Plan(rig.Inspector.Inspect(null), new RemovalOptions(false, true, true), "t");
        Assert.True(plan.DataOnly);
        Assert.False(plan.NothingToDo);
        Assert.Equal(ChangeOutcome.Done, Remove(rig, new RemovalOptions(false, true, true)).Outcome);
        Assert.False(game.Files.Directory.Exists(rig.Journals.FolderFor(game.GameFolder)));
    }

    [Fact]
    public void Purge_refuses_to_drop_the_record_of_a_game_that_is_still_installed()
    {
        var (game, rig) = Installed();

        var result = rig.Engine.Purge(game.GameFolder, deleteSavesBackup: true);

        Assert.Equal(ChangeOutcome.Incomplete, result.Outcome);
        Assert.NotNull(rig.Journals.Read(game.GameFolder));
        Assert.Single(rig.Removal.SavesBackups(game.GameFolder));
    }

    [Fact]
    public void Tidying_leaves_the_data_folder_alone_while_another_game_is_on_record()
    {
        var (game, rig) = Installed();
        var other = game.Files.Path.Combine(game.Environment.DataFolder, "games", "0123456789ABCDEF", "journal.json");
        game.Files.Directory.CreateDirectory(game.Files.Path.GetDirectoryName(other)!);
        game.Files.File.WriteAllText(other, "{}");
        game.Files.Directory.CreateDirectory(game.Files.Path.Combine(game.Environment.DataFolder, "logs"));
        Remove(rig, new RemovalOptions(false, true, true));

        ChangeEngine.TidyDataFolder(game.Files, game.Environment.DataFolder);

        Assert.True(game.Files.File.Exists(other));
        Assert.True(game.Files.Directory.Exists(game.Files.Path.Combine(game.Environment.DataFolder, "logs")));
        game.Files.Directory.Delete(game.Files.Path.GetDirectoryName(other)!, recursive: true);
        ChangeEngine.TidyDataFolder(game.Files, game.Environment.DataFolder);
        Assert.False(game.Files.Directory.Exists(game.Environment.DataFolder));
    }

    [Fact]
    public void A_running_game_blocks_a_purge_even_when_nothing_is_installed()
    {
        var (game, rig) = Installed();
        Remove(rig, new RemovalOptions(false));
        game.Processes.Running.Add("swkotor");
        game.Processes.Running.Add("swkotor.exe");

        var plan = rig.Removal.Plan(rig.Inspector.Inspect(null), new RemovalOptions(false, true), "t");

        Assert.Contains(plan.Refusals, r => r.Contains("running", StringComparison.Ordinal));
    }

    [Fact]
    public void Text_whose_names_cannot_be_taken_out_in_time_is_left_out_and_the_report_goes_on()
    {
        // M5e audit L5: a regex timeout must not end the report with exit 70, nor let the text through unredacted.
        var game = FakeGame.Create();
        game.Environment.Variables["USERNAME"] = "Jane Doe";
        var redactor = new Redactor(game.Environment) { MatchTimeout = TimeSpan.FromTicks(1) };
        var text = string.Concat(Enumerable.Repeat("Jane Do Jane Doe ", 200_000));

        var cleaned = redactor.Clean(text);

        Assert.DoesNotContain("Jane", cleaned, StringComparison.Ordinal);
        Assert.Contains(Redactor.TimedOut, cleaned, StringComparison.Ordinal);
    }

    [Fact]
    public void Names_are_taken_out_of_a_report()
    {
        var game = FakeGame.Create();
        game.Environment.Variables["USERPROFILE"] = @"C:\Users\Jane Doe";
        game.Environment.Variables["USERNAME"] = "Jane Doe";
        game.Environment.Variables["COMPUTERNAME"] = "JANES-PC";
        var redactor = new Redactor(game.Environment);

        var text = redactor.Clean("path C:\\Users\\Jane Doe\\AppData\\Local\\Relight and \"C:\\\\Users\\\\Jane Doe\\\\x\" by jane doe on JANES-PC; also D:\\Users\\Other Person\\Saved Games and /home/someone/.steam");

        Assert.Equal(@"path <home>\AppData\Local\Relight and ""<home>\\x"" by <user> on <pc>; also D:\Users\<user>\Saved Games and /home/<user>/.steam", text);
    }

    [Theory]
    [InlineData("User")]
    [InlineData("Tru")]
    [InlineData("true")]
    [InlineData("al")]
    public void Awkward_names_neither_leak_others_nor_break_the_json(string name)
    {
        var game = FakeGame.Create();
        game.Environment.Variables["USERNAME"] = name;
        game.Environment.Variables["USERPROFILE"] = @"C:\Users\" + name;
        var json = "{ \"found\": true, \"lastRun\": null, \"value\": false, \"path\": \"C:\\\\Users\\\\" + name + "\\\\Saved\", \"other\": \"D:/Users/Other Person/game\" }";

        var text = new Redactor(game.Environment).Clean(json);

        using var parsed = System.Text.Json.JsonDocument.Parse(text);
        Assert.True(parsed.RootElement.GetProperty("found").GetBoolean());
        Assert.DoesNotContain("Other Person", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Users\\\\" + name + "\\", text, StringComparison.Ordinal);
        Assert.Contains("lastRun", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_only_files_in_relights_data_folder_do_not_stop_a_removal_or_a_purge()
    {
        // A data folder copied back from a backup or a sync tool can hold read-only files (H-C1, H-C9).
        var game = FakeGame.Create();
        game.Add("saves/000001 - Game1/savenfo.res", "a save");
        game.Files.File.SetAttributes(game.InGame("saves/000001 - Game1/savenfo.res"), FileAttributes.ReadOnly);
        var before = game.Snapshot();
        var rig = game.Rig();
        rig.Install();
        var data = game.Environment.DataFolder;
        var log = game.Files.Path.Combine(data, "logs", "relight-20261213.log");
        game.Files.Directory.CreateDirectory(game.Files.Path.GetDirectoryName(log)!);
        game.Files.File.WriteAllText(log, "x");
        foreach (var file in game.Files.AllFiles.Where(f => game.InDataFolder(f)).ToList())
        {
            game.Files.File.SetAttributes(file, FileAttributes.ReadOnly);
        }

        Assert.Equal(ChangeOutcome.Done, Remove(rig, new RemovalOptions(false, true, true)).Outcome);
        ChangeEngine.TidyDataFolder(game.Files, data);

        Assert.False(game.Files.Directory.Exists(data));
        Assert.Equal(before, game.Snapshot());
    }

    [Fact]
    public void Tidying_touches_only_relights_own_logs_and_empty_folders()
    {
        var game = FakeGame.Create();
        var data = game.Environment.DataFolder;
        var mine = game.Files.Path.Combine(data, "logs", "mine", "my-notes.txt");
        game.Files.Directory.CreateDirectory(game.Files.Path.GetDirectoryName(mine)!);
        game.Files.File.WriteAllText(mine, "not Relight's");
        game.Files.File.WriteAllText(game.Files.Path.Combine(data, "logs", "relight-20261213.log"), "x");
        game.Files.File.WriteAllText(game.Files.Path.Combine(data, "logs", "other.log"), "not Relight's either");
        game.Files.File.WriteAllText(game.Files.Path.Combine(data, "logs", "crash-20261213-101010.txt"), "Relight's");

        ChangeEngine.TidyDataFolder(game.Files, data);

        Assert.True(game.Files.File.Exists(mine));
        Assert.True(game.Files.File.Exists(game.Files.Path.Combine(data, "logs", "other.log")));
        Assert.False(game.Files.File.Exists(game.Files.Path.Combine(data, "logs", "relight-20261213.log")));
        Assert.False(game.Files.File.Exists(game.Files.Path.Combine(data, "logs", "crash-20261213-101010.txt")));
    }

    [Fact]
    public void A_name_with_accents_is_taken_out_of_json_too()
    {
        var name = "Ren" + (char)0xE9 + "e Dupont";
        var game = FakeGame.Create();
        game.Environment.Variables["USERNAME"] = name;
        var json = System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, string> { ["note"] = "saved by " + name, ["path"] = "D:/Games/" + name + "/kotor" });
        Assert.DoesNotContain(name, json, StringComparison.Ordinal); // the serializer escaped it: that is the trap

        var text = new Redactor(game.Environment).Clean(json + " and plainly: " + name);

        Assert.DoesNotContain("Ren", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Dupont", text, StringComparison.Ordinal);
        Assert.Contains("saved by <user>", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("O'Brien", "Brien")]
    [InlineData("Tom & Jerry", "Jerry")]
    [InlineData("Ann+Bo Smith", "Smith")]
    public void A_name_with_characters_json_escapes_is_taken_out_of_json_too(string name, string telltale)
    {
        var game = FakeGame.Create();
        game.Environment.Variables["USERNAME"] = name;
        game.Environment.Variables["USERPROFILE"] = @"C:\Users\" + name;
        var json = System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["dataFolder"] = @"C:\Users\" + name + @"\AppData\Local\Relight",
            ["note"] = "saved by " + name,
        });
        Assert.DoesNotContain(name, json, StringComparison.Ordinal); // the serializer escaped it: that is the trap

        var text = new Redactor(game.Environment).Clean(json);

        Assert.DoesNotContain(telltale, text, StringComparison.OrdinalIgnoreCase);
        using var parsed = System.Text.Json.JsonDocument.Parse(text);
        Assert.Equal(@"<home>\AppData\Local\Relight", parsed.RootElement.GetProperty("dataFolder").GetString());
        Assert.Equal("saved by <user>", parsed.RootElement.GetProperty("note").GetString());
    }

    [Fact]
    public void Another_accounts_folder_with_an_escaped_name_is_taken_out_whole()
    {
        var game = FakeGame.Create();
        var json = System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, string> { ["path"] = @"D:\Users\Zo" + (char)0xEB + @" O'Hara\Saved Games" });

        var text = new Redactor(game.Environment).Clean(json);

        Assert.DoesNotContain("Hara", text, StringComparison.Ordinal);
        using var parsed = System.Text.Json.JsonDocument.Parse(text);
        Assert.Equal(@"D:\Users\<user>\Saved Games", parsed.RootElement.GetProperty("path").GetString());
    }

    [Fact]
    public void A_short_user_name_is_taken_out_of_paths_and_left_alone_elsewhere()
    {
        var game = FakeGame.Create();
        game.Environment.Variables["USERNAME"] = "Al";
        game.Environment.Variables["USERPROFILE"] = @"E:\Profiles\Al";
        const string Text = @"C:\Users\Al\Documents and C:/Users/Al/Saved Games; the game is all right; installed: true";

        var text = new Redactor(game.Environment).Clean(Text);

        Assert.Equal(@"C:\Users\<user>\Documents and C:/Users/<user>/Saved Games; the game is all right; installed: true", text);
    }

    [Fact]
    public void The_organisation_in_a_onedrive_folder_is_taken_out()
    {
        var game = FakeGame.Create();
        game.Environment.Variables["USERNAME"] = "jdoe";
        game.Environment.Variables["USERPROFILE"] = @"C:\Users\jdoe";
        var json = System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, string> { ["path"] = @"C:\Users\jdoe\OneDrive - Smith & Sons Ltd\Desktop\relight-report.zip" });
        const string Plain = @"saved to D:\Data\OneDrive - Contoso\Documents";

        var redactor = new Redactor(game.Environment);
        var text = redactor.Clean(json);

        Assert.DoesNotContain("Sons", text, StringComparison.Ordinal);
        using var parsed = System.Text.Json.JsonDocument.Parse(text);
        Assert.Equal(@"<home>\OneDrive - <org>\Desktop\relight-report.zip", parsed.RootElement.GetProperty("path").GetString());
        Assert.Equal(@"saved to D:\Data\OneDrive - <org>\Documents", redactor.Clean(Plain));
    }

    [Fact]
    public void A_report_holds_the_logs_the_record_and_what_is_bundled()
    {
        var (game, rig) = Installed();
        game.Environment.Variables["USERNAME"] = "Jane Doe";
        game.Add("relight/relight.log", "relight-loader 3 strikes=0 ui=on\r\nseen by Jane Doe\r\n");
        game.Add("logs/K1DriverCompat.log", "hooks installed=28/28\n");
        var logs = game.Files.Path.Combine(game.Environment.DataFolder, "logs");
        game.Files.Directory.CreateDirectory(logs);
        game.Files.File.WriteAllText(game.Files.Path.Combine(logs, "relight-20261213.log"), "install: exit=0\n");
        var builder = new ReportBuilder(game.Files, game.Environment, game.Payload, rig.Journals, rig.Reader, TimeProvider.System, game.Crashes, game.Profiles);

        var entries = builder.Build(rig.Inspector.Inspect(null), "9.9.9", [new ReportEntry("status.json", "{ \"user\": \"Jane Doe\" }", "status")]);

        Assert.Equal(["about.txt", "status.json", "game/relight.log", "game/relight.cfg", "game/swkotor.ini-sections.txt", "game/K1DriverCompat.log", "relight/journal.json", "windows-record.txt", "relight/relight-20261213.log"], entries.Select(e => e.Name));
        Assert.All(entries, e => Assert.DoesNotContain("Jane", e.Text, StringComparison.Ordinal));
        Assert.Contains("Relight 9.9.9", entries[0].Text, StringComparison.Ordinal);
        Assert.Contains(game.Payload.Items.First(i => i.Id == "loader").Sha256, entries[0].Text, StringComparison.Ordinal);
        Assert.Contains("seen by <user>", entries[2].Text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_report_holds_the_games_graphics_and_game_options_whole_with_names_taken_out()
    {
        // M5f: the report held eight keys of swkotor.ini; the whole two sections that matter are wanted.
        var game = FakeGame.Create();
        game.Environment.Variables["USERNAME"] = "Jane Doe";
        var rig = game.Rig();
        game.Add("swkotor.ini", "[Display Information]\r\nLastMonitor=x\r\n[Graphics Options]\r\nWidth=1920\r\nFrame Buffer=0\r\nGrass=1\r\n[Sound Options]\r\nEAX=1\r\n[Game Options]\r\nMini Map=1\r\nLast Save=C:\\Users\\Jane Doe\\saves\r\n[Keymapping]\r\nK=1\r\n");
        var builder = new ReportBuilder(game.Files, game.Environment, game.Payload, rig.Journals, rig.Reader, TimeProvider.System, game.Crashes, game.Profiles);

        var entry = builder.Build(rig.Inspector.Inspect(null), "9.9.9", []).Single(e => e.Name == "game/swkotor.ini-sections.txt");

        Assert.Equal("[Graphics Options]\r\nWidth=1920\r\nFrame Buffer=0\r\nGrass=1\r\n[Game Options]\r\nMini Map=1\r\nLast Save=C:\\Users\\<user>\\saves\r\n", entry.Text);
    }

    [Fact]
    public void A_report_holds_windows_error_reports_of_the_game_newest_first_cut_to_size_and_skips_what_it_cannot_read()
    {
        // M5f: Report.wer lists the modules loaded and their bases at the crash. Readable by a normal user on most PCs;
        // where it is not, it is simply left out.
        var game = FakeGame.Create();
        game.Environment.Variables["USERNAME"] = "Jane Doe";
        var data = game.Files.Path.Combine(game.Root, "ProgramData");
        game.Environment.Variables["ProgramData"] = data;
        var archive = game.Files.Path.Combine(data, "Microsoft", "Windows", "WER", "ReportArchive");
        void Wer(string folder, string text, DateTime when)
        {
            var dir = game.Files.Path.Combine(archive, folder);
            game.Files.Directory.CreateDirectory(dir);
            game.Files.File.WriteAllBytes(game.Files.Path.Combine(dir, "Report.wer"), [.. System.Text.Encoding.Unicode.GetPreamble(), .. System.Text.Encoding.Unicode.GetBytes(text)]);
            game.Files.Directory.SetLastWriteTimeUtc(dir, when);
        }

        var now = DateTime.UtcNow;
        for (var i = 0; i < 7; i++)
        {
            Wer($"AppCrash_swkotor.exe_{i:x8}_cab_{i}", $"Version=1\r\nEventType=APPCRASH\r\nSig[0].Name=Application Name\r\nSig[0].Value=swkotor.exe\r\nLoadedModule[0]=C:\\Users\\Jane Doe\\Games\\swkotor.exe\r\nNumber={i}\r\n", now.AddHours(-i));
        }

        Wer("AppCrash_notepad.exe_0000_cab_1", "notepad\r\n", now);
        Wer("AppCrash_swkotor.exe_big_cab_9", "Version=1\r\nNsAppName=swkotor.exe\r\n" + new string('x', 600_000), now.AddDays(-30));
        var rig = game.Rig();
        var builder = new ReportBuilder(game.Files, game.Environment, game.Payload, rig.Journals, rig.Reader, TimeProvider.System, game.Crashes, game.Profiles);

        var wer = builder.Build(rig.Inspector.Inspect(null), "9.9.9", []).Where(e => e.Name.StartsWith("windows/", StringComparison.Ordinal)).ToList();

        Assert.Equal([.. Enumerable.Range(0, 5).Select(i => $"windows/AppCrash_swkotor.exe_{i:x8}_cab_{i}.wer.txt")], wer.Select(e => e.Name));
        Assert.Equal("Version=1\r\nEventType=APPCRASH\r\nSig[0].Name=Application Name\r\nSig[0].Value=swkotor.exe\r\nLoadedModule[0]=C:\\Users\\<user>\\Games\\swkotor.exe\r\nNumber=0\r\n", wer[0].Text);

        // Too big, or closed to this user: cut, or left out without a word.
        foreach (var folder in game.Files.Directory.EnumerateDirectories(archive).Where(f => !f.Contains("big", StringComparison.Ordinal) && !f.EndsWith("_cab_0", StringComparison.Ordinal)))
        {
            game.Files.Directory.Delete(folder, recursive: true);
        }

        game.Files.GetFile(game.Files.Path.Combine(archive, "AppCrash_swkotor.exe_00000000_cab_0", "Report.wer")).AllowedFileShare = FileShare.None;
        var left = builder.Build(rig.Inspector.Inspect(null), "9.9.9", []).Where(e => e.Name.StartsWith("windows/", StringComparison.Ordinal)).ToList();
        var big = Assert.Single(left);
        Assert.Equal("windows/AppCrash_swkotor.exe_big_cab_9.wer.txt", big.Name);
        Assert.True(big.Text.Length <= 256 * 1024 + 64);
        Assert.EndsWith("\n[the end was cut: this file is long]\n", big.Text, StringComparison.Ordinal);
        game.Environment.Variables["ProgramData"] = game.Files.Path.Combine(game.Root, "Nowhere");
        Assert.DoesNotContain(builder.Build(rig.Inspector.Inspect(null), "9.9.9", []), e => e.Name.StartsWith("windows/", StringComparison.Ordinal));
    }

    [Fact]
    public void A_report_takes_windows_error_reports_from_the_queues_too_the_users_own_before_the_machines()
    {
        // C# review 7: Windows keeps a report in ReportQueue until it is sent, and per user under %LocalAppData%.
        var game = FakeGame.Create();
        var machine = game.Files.Path.Combine(game.Root, "ProgramData");
        var user = game.Files.Path.Combine(game.Root, "Local");
        game.Environment.Variables["ProgramData"] = machine;
        game.Environment.Variables["LOCALAPPDATA"] = user;
        var now = DateTime.UtcNow;
        var i = 0;
        foreach (var (root, kind) in new[] { (machine, "ReportArchive"), (machine, "ReportQueue"), (user, "ReportArchive"), (user, "ReportQueue") })
        {
            for (var k = 0; k < 2; k++, i++)
            {
                var dir = game.Files.Path.Combine(root, "Microsoft", "Windows", "WER", kind, $"AppCrash_swkotor.exe_{i}");
                game.Files.Directory.CreateDirectory(dir);
                game.Files.File.WriteAllText(game.Files.Path.Combine(dir, "Report.wer"), $"Version=1\r\nAppPath=C:\\Games\\swkotor\\swkotor.exe\r\nfrom {kind} {i}\r\n");
                game.Files.Directory.SetLastWriteTimeUtc(dir, now.AddMinutes(-i * (k == 0 ? 1 : 100))); // each place has a new one and an old one
            }
        }

        var rig = game.Rig();
        var builder = new ReportBuilder(game.Files, game.Environment, game.Payload, rig.Journals, rig.Reader, TimeProvider.System, game.Crashes, game.Profiles);

        var names = builder.Build(rig.Inspector.Inspect(null), "9.9.9", []).Where(e => e.Name.StartsWith("windows/", StringComparison.Ordinal)).Select(e => e.Name).ToList();

        // The user's own store first, newest first (4, 6, then its old ones 5 and 7), then filled up from the
        // machine-wide one with its newest (0): reports another account planted there cannot crowd the user's out (F3).
        Assert.Equal(["windows/AppCrash_swkotor.exe_4.wer.txt", "windows/AppCrash_swkotor.exe_6.wer.txt", "windows/AppCrash_swkotor.exe_5.wer.txt", "windows/AppCrash_swkotor.exe_7.wer.txt", "windows/AppCrash_swkotor.exe_0.wer.txt"], names);
    }

    private static (FakeGame Game, string Archive, Action<string, byte[]> Wer) WithReportArchive()
    {
        var game = FakeGame.Create();
        game.Environment.Variables["USERNAME"] = "Jane Doe";
        game.Environment.Variables["COMPUTERNAME"] = "JANES-PC";
        var user = game.Files.Path.Combine(game.Root, "Local");
        game.Environment.Variables["LOCALAPPDATA"] = user;
        var archive = game.Files.Path.Combine(user, "Microsoft", "Windows", "WER", "ReportArchive");
        void Write(string folder, byte[] bytes)
        {
            var dir = game.Files.Path.Combine(archive, folder);
            game.Files.Directory.CreateDirectory(dir);
            game.Files.File.WriteAllBytes(game.Files.Path.Combine(dir, "Report.wer"), bytes);
        }

        return (game, archive, Write);
    }

    private static List<ReportEntry> WindowsReports(FakeGame game, System.IO.Abstractions.IFileSystem? files = null)
    {
        var rig = game.Rig();
        var builder = new ReportBuilder(files ?? game.Files, game.Environment, game.Payload, rig.Journals, rig.Reader, TimeProvider.System, game.Crashes, game.Profiles);
        return [.. builder.Build(rig.Inspector.Inspect(null), "9.9.9", []).Where(e => e.Name.StartsWith("windows/", StringComparison.Ordinal))];
    }

    [Fact]
    public void A_report_takes_only_what_is_a_windows_error_report_of_the_game_and_follows_no_link()
    {
        // F3: the folders were taken by name alone. A file that is not Windows' report of this game, and anything
        // behind a junction or link, stays out of a zip the user is asked to post.
        var (game, archive, wer) = WithReportArchive();
        var real = System.Text.Encoding.UTF8.GetBytes("Version=1\r\nEventType=APPCRASH\r\nSig[0].Value=SWKOTOR.EXE\r\nreal\r\n");
        wer("AppCrash_swkotor.exe_real", real);
        wer("AppCrash_swkotor.exe_not-a-report", System.Text.Encoding.UTF8.GetBytes("some other file\r\nNsAppName=swkotor.exe\r\n"));
        wer("AppCrash_swkotor.exe_another-program", System.Text.Encoding.UTF8.GetBytes("Version=1\r\nEventType=APPCRASH\r\nSig[0].Value=notepad.exe\r\nNsAppName=notepad.exe\r\n"));
        wer("AppCrash_swkotor.exe_version-2", System.Text.Encoding.UTF8.GetBytes("Version=12\r\nNsAppName=swkotor.exe\r\n"));
        wer("AppCrash_swkotor.exe_linked-folder", real);
        wer("AppCrash_swkotor.exe_linked-file", real);
        var faults = new Faults();
        faults.Links.Add(game.Files.Path.Combine(archive, "AppCrash_swkotor.exe_linked-folder"));
        faults.Links.Add(game.Files.Path.Combine(archive, "AppCrash_swkotor.exe_linked-file", "Report.wer"));

        var reports = WindowsReports(game, new FaultyFileSystem(game.Files, faults));

        Assert.Equal(["windows/AppCrash_swkotor.exe_real.wer.txt"], reports.Select(e => e.Name));
        Assert.Empty(faults.ThroughLinks);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_windows_error_report_in_utf16_is_read_with_or_without_its_mark_and_the_names_are_taken_out(bool mark)
    {
        // F4: without a byte-order mark the bytes were read as UTF-8: a zero between all letters, so the redactor
        // found neither the user's name nor the PC's, and the zip held both.
        var (game, _, wer) = WithReportArchive();
        var text = "Version=1\r\nEventType=APPCRASH\r\nSig[0].Value=swkotor.exe\r\nLoadedModule[3]=C:\\Users\\Jane Doe\\AppData\\Local\\overlay.dll\r\nMachine=JANES-PC\r\n";
        wer("AppCrash_swkotor.exe_utf16", [.. mark ? System.Text.Encoding.Unicode.GetPreamble() : [], .. System.Text.Encoding.Unicode.GetBytes(text)]);

        var report = Assert.Single(WindowsReports(game));

        Assert.Equal("Version=1\r\nEventType=APPCRASH\r\nSig[0].Value=swkotor.exe\r\nLoadedModule[3]=C:\\Users\\<user>\\AppData\\Local\\overlay.dll\r\nMachine=<pc>\r\n", report.Text);
    }

    [Fact]
    public void A_text_that_still_holds_a_zero_character_is_left_out_of_the_report()
    {
        // The last line of defence for F4: whatever the encoding was, a text with U+0000 in it was not read as text,
        // and names in it cannot be found.
        var (game, _, wer) = WithReportArchive();
        wer("AppCrash_swkotor.exe_odd", System.Text.Encoding.UTF8.GetBytes("Version=1\r\nSig[0].Value=swkotor.exe\r\nJ\0a\0n\0e\0 Doe at JANES-PC\r\n"));

        var report = Assert.Single(WindowsReports(game));

        Assert.Equal("[left out: this file holds zero characters, so it is not text Relight can take the names out of]", report.Text);
        Assert.Equal("a\0b", new Redactor(game.Environment).Clean("a\0b"));   // the redactor itself changes no text; the report leaves such a file out
    }

    [Fact]
    public void Taking_the_names_out_of_a_long_run_of_path_separators_takes_no_time_to_speak_of()
    {
        // F6: the pattern for other accounts' folders tried every separator of a run as a start and read the run to
        // its end each time: 256 K backslashes took 2 s, a megabyte half a minute. Linear now, and under the same
        // time limit as the other searches.
        var environment = new FakeEnvironment("/pc/data");
        environment.Variables["USERNAME"] = "Jane Doe";
        var text = new string('\\', 1_000_000) + "Users\\Bob\\x " + new string('/', 1_000_000) + " C:\\Users\\Jane Doe\\y";
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var cleaned = new Redactor(environment).Clean(text);

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(3), $"took {watch.Elapsed.TotalSeconds:0.0} s");
        Assert.EndsWith("Users\\<user>\\x " + new string('/', 1_000_000) + " C:\\Users\\<user>\\y", cleaned, StringComparison.Ordinal);
        Assert.Equal(text.Length - "Bob".Length - "Jane Doe".Length + 2 * "<user>".Length, cleaned.Length);
    }

    [Fact]
    public void The_reports_windows_record_keeps_where_in_the_module_which_process_and_when_it_started()
    {
        // IMP-06: in M5f it was the offset and the lifetime that told two different crashes apart; the zip kept
        // neither ("crash in MODULE, code CODE").
        var game = FakeGame.Create();
        var now = new DateTimeOffset(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);
        game.Crashes.Records.Add(new Relight.Core.Ports.CrashRecord(now.AddMinutes(-3), Relight.Core.Ports.CrashKind.Crash, "igxe2lpgicd32.dll", "c0000005") { Offset = "0x000e10ed", ProcessId = 4242, ProcessStarted = now.AddMinutes(-3).AddSeconds(-3.4) });
        game.Crashes.Records.Add(new Relight.Core.Ports.CrashRecord(now.AddMinutes(-9), Relight.Core.Ports.CrashKind.Crash, "swkotor.exe", "c0000005"));
        game.Crashes.Records.Add(new Relight.Core.Ports.CrashRecord(now.AddMinutes(-20), Relight.Core.Ports.CrashKind.Blocked, "binkw32.dll", string.Empty));
        var rig = game.Rig();
        var builder = new ReportBuilder(game.Files, game.Environment, game.Payload, rig.Journals, rig.Reader, new FixedClock(now), game.Crashes, game.Profiles);

        var record = builder.Build(rig.Inspector.Inspect(null), "9.9.9", []).Single(e => e.Name == "windows-record.txt").Text.ReplaceLineEndings("\n");

        Assert.Equal(
            "What Windows recorded about the game in the last seven days (Application log events 1000, crashes, and 1002, hangs; code-integrity events 3033/3077):\n"
            + "2026-12-13 11:57 UTC  crash in igxe2lpgicd32.dll (the graphics driver) at 0x000e10ed, code c0000005, process 4242, started 11:56:56 UTC (3.4 s before the record)\n"
            + "2026-12-13 11:51 UTC  crash in swkotor.exe (the game's own code), code c0000005\n"
            + "2026-12-13 11:40 UTC  Windows refused to load binkw32.dll\n",
            record);
    }

    [Fact]
    public void A_report_holds_the_newest_three_crash_files_with_names_taken_out()
    {
        var game = FakeGame.Create(new FakeGameOptions { NoSteam = true });
        game.Environment.Variables["USERNAME"] = "Jane Doe";
        var rig = game.Rig();
        var logs = game.Files.Path.Combine(game.Environment.DataFolder, "logs");
        game.Files.Directory.CreateDirectory(logs);
        foreach (var stamp in new[] { "20261210-090000", "20261211-090000", "20261212-090000", "20261213-090000" })
        {
            game.Files.File.WriteAllText(game.Files.Path.Combine(logs, $"crash-{stamp}.txt"), $"Relight failed on {stamp}\nat C:\\Users\\Jane Doe\\relight.exe\n");
        }

        var builder = new ReportBuilder(game.Files, game.Environment, game.Payload, rig.Journals, rig.Reader, TimeProvider.System, game.Crashes, game.Profiles);

        var entries = builder.Build(rig.Inspector.Inspect(null), "9.9.9", []);

        Assert.Equal(["about.txt", "windows-record.txt", "relight/crash-20261211-090000.txt", "relight/crash-20261212-090000.txt", "relight/crash-20261213-090000.txt"], entries.Select(e => e.Name));
        Assert.Equal("Relight failed on 20261213-090000\nat C:\\Users\\<user>\\relight.exe\n", entries[^1].Text);
        Assert.Equal("a crash file: what Relight knew when it failed unexpectedly (exit code 70)", entries[^1].What);
    }

    [Fact]
    public void A_huge_log_is_read_from_its_end_only_and_cut_as_before()
    {
        // H-C36 (report read), M5e A4: a log of 50 MB must not be read whole into memory.
        var game = FakeGame.Create();
        var line = "k1dc: a line the graphics fix writes over and over again, forty-odd times a second\n";
        var text = new System.Text.StringBuilder(50_000_000 + line.Length);
        while (text.Length < 50_000_000)
        {
            text.Append(line);
        }

        text.Append("the last line\n");
        game.Add("logs/K1DriverCompat.log", text.ToString());
        var faults = new Faults();
        var files = new FaultyFileSystem(game.Files, faults);
        var rig = game.Rig();
        var builder = new ReportBuilder(files, game.Environment, game.Payload, rig.Journals, rig.Reader, TimeProvider.System, game.Crashes, game.Profiles);

        var entry = builder.Build(rig.Inspector.Inspect(null), "9.9.9", []).Single(e => e.Name == "game/K1DriverCompat.log");

        Assert.True(faults.BytesRead < 5_000_000, $"read {faults.BytesRead} bytes");
        Assert.StartsWith("[the beginning was cut: this file is long]\n", entry.Text, StringComparison.Ordinal);
        Assert.EndsWith("the last line\n", entry.Text, StringComparison.Ordinal);
        Assert.True(entry.Text.Length <= 1_000_000 + 64);
        Assert.StartsWith("k1dc: a line", entry.Text.Split('\n')[1], StringComparison.Ordinal); // whole lines only
    }

    [Fact]
    public void A_report_on_a_pc_without_the_game_still_says_what_this_copy_is()
    {
        var game = FakeGame.Create(new FakeGameOptions { NoSteam = true });
        var rig = game.Rig();
        var builder = new ReportBuilder(game.Files, game.Environment, game.Payload, rig.Journals, rig.Reader, TimeProvider.System, game.Crashes, game.Profiles);

        var entries = builder.Build(rig.Inspector.Inspect(null), "9.9.9", []);

        Assert.Equal(["about.txt", "windows-record.txt"], entries.Select(e => e.Name));
    }

    [Fact]
    public void Doctor_says_when_this_copy_cannot_install()
    {
        var game = FakeGame.Create();
        var state = game.Rig().Inspector.Inspect(null);
        Assert.Equal(CheckStatus.Pass, new ThisCopyCheck(game.Payload).Run(state).Status);

        game.Payload.Complete = false;
        var result = new ThisCopyCheck(game.Payload).Run(state);

        Assert.Equal(CheckStatus.Fail, result.Status);
        Assert.Contains("developer build", result.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_copy_of_the_saves_cut_short_is_never_offered_as_a_backup_and_is_cleared_away()
    {
        var game = FakeGame.Create();
        for (var i = 0; i < 5; i++)
        {
            game.Add($"saves/00000{i} - Game/savenfo.res", "a save " + i);
        }

        var before = game.Snapshot();
        var rig = game.Rig();
        var total = game.Files.Directory.EnumerateFiles(game.InGame("saves"), "*", SearchOption.AllDirectories).Count();
        var copied = 0;
        rig.Engine.Checkpoint = at => copied += at == "saves file" ? 1 : 0;
        using var stop = new CancellationTokenSource();
        rig.Engine.CopyProgress = (done, all) =>
        {
            Assert.Equal(total, all);
            if (done == 2)
            {
                stop.Cancel(); // the user presses Ctrl+C after the second file
            }
        };

        rig.Engine.Cancellation = stop.Token;
        var result = rig.Install();

        Assert.Equal(ChangeOutcome.Cancelled, result.Outcome);
        Assert.Equal(2, copied);
        Assert.Equal(before, game.Snapshot()); // the game folder, the registry-backed files, everything
        Assert.DoesNotContain(game.Files.AllFiles, f => f.Contains("saves-", StringComparison.Ordinal) && f.StartsWith(game.Environment.DataFolder, StringComparison.Ordinal));
        Assert.Empty(rig.Removal.SavesBackups(game.GameFolder));
        Assert.Equal(RelightStatus.NotInstalled, rig.Inspector.Inspect(null).Relight.Status);

        // A copy left by a process that was killed outright is cleared by the next install and never listed.
        var left = rig.Journals.BackupPath(game.GameFolder, SavesCopies.UnfinishedPrefix + "20200101-000000");
        game.Files.Directory.CreateDirectory(left);
        game.Files.File.WriteAllText(game.Files.Path.Combine(left, "half.res"), "half");
        Assert.Empty(rig.Removal.SavesBackups(game.GameFolder));
        rig.Engine.CopyProgress = null;
        rig.Engine.Cancellation = CancellationToken.None;
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        Assert.False(game.Files.Directory.Exists(left));
        var copy = Assert.Single(rig.Removal.SavesBackups(game.GameFolder));
        Assert.Equal(total, game.Files.Directory.EnumerateFiles(copy, "*", SearchOption.AllDirectories).Count());
    }

    [Fact]
    public void A_crash_at_any_file_of_the_saves_copy_leaves_no_false_backup_and_a_working_next_install()
    {
        for (var crashAt = 1; crashAt <= 4; crashAt++)
        {
            var game = FakeGame.Create();
            for (var i = 0; i < 4; i++)
            {
                game.Add($"saves/00000{i} - Game/savenfo.res", "a save " + i);
            }

            var rig = game.Rig();
            var total = game.Files.Directory.EnumerateFiles(game.InGame("saves"), "*", SearchOption.AllDirectories).Count();
            var seen = 0;
            rig.Engine.Checkpoint = at =>
            {
                if (at == "saves file" && ++seen == crashAt)
                {
                    throw new SimulatedCrash("the power went");
                }
            };
            Assert.Throws<SimulatedCrash>(() => rig.Install());

            var again = game.Rig();
            Assert.Empty(again.Removal.SavesBackups(game.GameFolder));
            Assert.Equal(ChangeOutcome.Done, again.Install().Outcome);
            var copy = Assert.Single(again.Removal.SavesBackups(game.GameFolder));
            Assert.Equal(total, game.Files.Directory.EnumerateFiles(copy, "*", SearchOption.AllDirectories).Count());
        }
    }
}
