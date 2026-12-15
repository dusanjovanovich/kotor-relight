using Relight.Core.Changes;
using Relight.Core.Doctor;
using Relight.Core.Games;
using Relight.TestKit;

namespace Relight.Core.Tests;

/// <summary>
/// No dead ends (docs/safety.md): whatever state the game folder and Relight's record are in, some
/// command makes progress, and after any removal binkw32.dll is the game's own or another mod's
/// untouched file, never missing and never Relight's loader without the file it passes calls to.
/// </summary>
public class WaysOutTests
{
    private static ChangeResult Uninstall(Rig rig, RemovalOptions? options = null)
    {
        options ??= new RemovalOptions(false);
        var plan = rig.Removal.Plan(rig.Inspector.Inspect(null), options, "t");
        Assert.Empty(plan.Refusals);
        if (plan.RecordSetAside)
        {
            rig.Journals.SetAside(plan.GamePath!, "stamp");
        }

        return plan.Journal is null ? new ChangeResult(ChangeOutcome.Done, [], []) : rig.Engine.Remove(plan.Journal, options.RestoreSettingsFile);
    }

    private static string JournalPath(FakeGame game) => game.Files.AllFiles.Single(f => f.EndsWith("journal.json", StringComparison.Ordinal));

    private static void AssertGameCanStart(FakeGame game, Rig rig)
    {
        var kind = rig.Reader.Describe(game.InGame("binkw32.dll")).Kind;
        Assert.True(kind is BinkKind.Original or BinkKind.ForeignProxy, "binkw32.dll is " + kind);
    }

    [Fact]
    public void After_a_game_update_brought_a_new_video_library_uninstall_finishes_and_install_works_again()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install();
        var updated = FakeDll.Original(seed: 2);
        game.Files.File.WriteAllBytes(game.InGame("binkw32.dll"), updated);

        Assert.NotEmpty(rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t").Refusals);
        var result = Uninstall(rig);

        Assert.Equal(ChangeOutcome.Done, result.Outcome);
        Assert.Contains(result.Done, d => d.Contains("newer version", StringComparison.Ordinal));
        Assert.Equal(updated, game.Files.File.ReadAllBytes(game.InGame("binkw32.dll")));
        Assert.False(game.Files.File.Exists(game.InGame("relight_bink.dll")));
        Assert.Equal(RelightStatus.NotInstalled, rig.Inspector.Inspect(null).Relight.Status);
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
        Assert.Equal(updated, game.Files.File.ReadAllBytes(game.InGame("relight_bink.dll")));
    }

    [Fact]
    public void Another_mods_loader_is_left_alone_with_the_kept_original_and_the_way_on_is_said()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install();
        game.Files.File.WriteAllBytes(game.InGame("binkw32.dll"), FakeDll.ForeignProxy());

        var result = Uninstall(rig);

        Assert.Equal(ChangeOutcome.Incomplete, result.Outcome);
        Assert.Contains(result.Problems, p => p.Contains("another mod", StringComparison.Ordinal) && p.Contains("Verify integrity", StringComparison.Ordinal));
        Assert.Equal(FakeDll.ForeignProxy(), game.Files.File.ReadAllBytes(game.InGame("binkw32.dll")));
        Assert.True(game.Files.File.Exists(game.InGame("relight_bink.dll"))); // not ours to judge whether the other mod needs it

        game.SteamVerify(); // the way on that the message names
        Assert.Equal(ChangeOutcome.Done, Uninstall(rig).Outcome);
        Assert.Equal(RelightStatus.NotInstalled, rig.Inspector.Inspect(null).Relight.Status);
        AssertGameCanStart(game, rig);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(300)]
    public void A_video_library_emptied_or_cut_short_is_replaced_by_the_games_own(int length)
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install();
        game.Files.File.WriteAllBytes(game.InGame("binkw32.dll"), new byte[length]);

        Assert.Equal(ChangeOutcome.Done, Uninstall(rig).Outcome);

        Assert.Equal(FakeDll.Original(), game.Files.File.ReadAllBytes(game.InGame("binkw32.dll")));
        Assert.False(game.Files.File.Exists(game.InGame("relight_bink.dll")));
    }

    [Fact]
    public void Install_repairs_a_missing_kept_original_from_the_backup()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install();
        game.Files.File.Delete(game.InGame("relight_bink.dll"));
        Assert.Equal(RelightStatus.Damaged, rig.Inspector.Inspect(null).Relight.Status);

        var plan = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t");
        Assert.Empty(plan.Refusals);
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(plan).Outcome);

        Assert.Equal(FakeDll.Original(), game.Files.File.ReadAllBytes(game.InGame("relight_bink.dll")));
        Assert.Equal(RelightStatus.Installed, rig.Inspector.Inspect(null).Relight.Status);
    }

    [Fact]
    public void An_unreadable_record_no_longer_sends_the_user_in_a_circle()
    {
        var game = FakeGame.Create();
        game.Add("saves/000001 - Game1/savenfo.res", "a save");
        var rig = game.Rig();
        rig.Install();
        game.Files.File.WriteAllText(JournalPath(game), "{ not json");

        var state = rig.Inspector.Inspect(null);
        Assert.Equal(RelightStatus.Damaged, state.Relight.Status);
        Assert.Contains(state.Relight.Problems, p => p.Contains("--forget-record", StringComparison.Ordinal));
        Assert.Contains(rig.Planner.Plan(state, new InstallOptions(), "t").Refusals, r => r.Contains("--forget-record", StringComparison.Ordinal));
        Assert.Contains(rig.Removal.Plan(state, new RemovalOptions(false), "t").Refusals, r => r.Contains("--forget-record", StringComparison.Ordinal));
        Assert.Contains(rig.Removal.Plan(state, new RemovalOptions(true, ForgetRecord: true), "t").Refusals, r => r.Contains("cannot be restored", StringComparison.Ordinal));

        Assert.Equal(ChangeOutcome.Done, Uninstall(rig, new RemovalOptions(false, ForgetRecord: true)).Outcome);

        Assert.Equal(FakeDll.Original(), game.Files.File.ReadAllBytes(game.InGame("binkw32.dll")));
        Assert.False(game.Files.Directory.Exists(game.InGame("relight")));
        Assert.Contains(game.Files.AllFiles, f => f.Contains("journal.set-aside-", StringComparison.Ordinal)); // kept, not deleted
        Assert.Single(rig.Removal.SavesBackups(game.GameFolder));                                               // and still in view
        Assert.Equal(RelightStatus.NotInstalled, rig.Inspector.Inspect(null).Relight.Status);
        Assert.Equal(ChangeOutcome.Done, rig.Install().Outcome);
    }

    [Fact]
    public void Purge_keeps_a_record_set_aside_and_says_so()
    {
        // H-C21 (rule 4a: a record set aside is never deleted): --forget-record --purge --delete-saves-backup.
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install();
        game.Files.File.WriteAllText(JournalPath(game), "{ not json");
        var options = new RemovalOptions(false, Purge: true, DeleteSavesBackup: true, ForgetRecord: true);

        var plan = rig.Removal.Plan(rig.Inspector.Inspect(null), options, "t");
        Assert.Empty(plan.Refusals);
        Assert.False(plan.LeavesNothing);
        Assert.Equal(["the record set aside"], plan.Kept);
        Assert.Contains(plan.Notes, n => n.Contains("set aside", StringComparison.Ordinal) && n.Contains("kept", StringComparison.Ordinal));
        rig.Journals.SetAside(plan.GamePath!, "stamp");
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Remove(plan.Journal!, false).Outcome);
        var purged = rig.Engine.Purge(plan.GamePath!, deleteSavesBackup: true);

        Assert.Equal(ChangeOutcome.Done, purged.Outcome);
        Assert.Single(game.Files.AllFiles, f => f.Contains("journal.set-aside-stamp.json", StringComparison.Ordinal));
        Assert.Empty(rig.Removal.SavesBackups(game.GameFolder));
        Assert.DoesNotContain(purged.Done, d => d.Contains("copy of your saves stays", StringComparison.Ordinal));

        // Asked again, purge still keeps it, and says so.
        var again = rig.Removal.Plan(rig.Inspector.Inspect(null), new RemovalOptions(false, Purge: true, DeleteSavesBackup: true), "t");
        Assert.False(again.LeavesNothing);
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Purge(game.GameFolder, deleteSavesBackup: true).Outcome);
        Assert.Single(game.Files.AllFiles, f => f.Contains("journal.set-aside-stamp.json", StringComparison.Ordinal));
    }

    [Fact]
    public void A_record_from_a_newer_relight_is_called_that_even_when_this_one_cannot_parse_it()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install();
        var path = JournalPath(game);
        var text = game.Files.File.ReadAllText(path).Replace("\"schema\": 1", "\"schema\": 3", StringComparison.Ordinal).Replace("\"kind\": \"File\"", "\"kind\": \"SomethingNew\"", StringComparison.Ordinal);
        Assert.Contains("\"schema\": 3", text, StringComparison.Ordinal); // format 2 is this Relight's own (M5e A2)
        game.Files.File.WriteAllText(path, text);

        var state = rig.Inspector.Inspect(null);

        Assert.Contains("newer Relight", state.Relight.Summary, StringComparison.Ordinal);
        Assert.Contains(rig.Planner.Plan(state, new InstallOptions(), "t").Refusals, r => r.Contains("newer Relight", StringComparison.Ordinal));
        Assert.Contains(rig.Removal.Plan(state, new RemovalOptions(false), "t").Refusals, r => r.Contains("newer Relight", StringComparison.Ordinal));
        Assert.Equal(ChangeOutcome.Done, Uninstall(rig, new RemovalOptions(false, ForgetRecord: true)).Outcome); // the last resort still works
        AssertGameCanStart(game, rig);
    }

    /// <summary>Ways a record on disk can be damaged or edited so that, believed, it would make undo do harm (H-C4).</summary>
    public static TheoryData<string> DamagedRecords => ["an ini change names the exe", "an ini change names another top-level file", "a section with a bracket", "a section with a line break", "a key with an equals sign", "a key with a line break", "a value with a line break", "a null change", "a change without a target", "a change without its value", "an ini change without a key", "an original fingerprint that is not one", "a file fingerprint that is not one", "an empty game path", "a phase that is not one", "a registry change for another word", "a registry value with a line break", "a registry change for another exe in the game folder"];

    private static void Damage(System.Text.Json.Nodes.JsonObject journal, string how)
    {
        var ops = journal["ops"]!.AsArray();
        var ini = ops.Select(o => o!.AsObject()).First(o => (string?)o["kind"] == "IniKey" && (string?)o["key"] == "V-Sync");
        switch (how)
        {
            case "an ini change names the exe":
                // Undo would rewrite swkotor.exe through the ini editor: "before" set, "after" absent.
                ini["target"] = "swkotor.exe";
                ini["before"] = "x";
                ini["after"] = null;
                break;
            case "an ini change names another top-level file":
                ini["target"] = "K1DriverCompat.ini";
                break;
            case "a section with a bracket":
                ini["section"] = "Graphics Options]";
                break;
            case "a section with a line break":
                ini["section"] = "Graphics Options\r\n[Other";
                break;
            case "a key with an equals sign":
                ini["key"] = "V-Sync=0";
                break;
            case "a key with a line break":
                ini["key"] = "V-Sync\nWidth";
                break;
            case "a value with a line break":
                ini["before"] = "0\r\n[Graphics Options]\r\nWidth=99999";
                break;
            case "a null change":
                ops.Insert(0, null);
                break;
            case "a change without a target":
                ops.Select(o => o!.AsObject()).First(o => (string?)o["kind"] == "File")["target"] = null;
                break;
            case "a change without its value":
                ini["after"] = null;
                break;
            case "an original fingerprint that is not one":
                journal["originalBinkSha256"] = "relight_bink.dll";
                break;
            case "a file fingerprint that is not one":
                ops.Select(o => o!.AsObject()).First(o => (string?)o["kind"] == "File")["after"] = "anything";
                break;
            case "an empty game path":
                // Path.GetFullPath("") throws ArgumentException, which nothing catches: exit 70 (H-C36).
                journal["gamePath"] = string.Empty;
                break;
            case "a phase that is not one":
                // The enum reader takes numbers too; 9 is no phase.
                journal["phase"] = 9;
                break;
            case "a registry change for another word":
                // Undo writes "before" into the exe's compatibility flags: only Relight's own word is believed.
                ops.Select(o => o!.AsObject()).First(o => (string?)o["kind"] == "RegistryToken")["key"] = "RUNASADMIN";
                break;
            case "a registry change for another exe in the game folder":
                // Undo would take a word out of another program's flags: only the game's own exe is believed (M5e A3).
                var flag = ops.Select(o => o!.AsObject()).First(o => (string?)o["kind"] == "RegistryToken");
                flag["target"] = ((string)flag["target"]!).Replace("swkotor.exe", "swupdate.exe", StringComparison.Ordinal);
                break;
            case "a registry value with a line break":
                ops.Select(o => o!.AsObject()).First(o => (string?)o["kind"] == "RegistryToken")["before"] = "~ WIN98\nRUNASADMIN";
                break;
            default:
                ini["key"] = null;
                break;
        }
    }

    [Theory]
    [MemberData(nameof(DamagedRecords))]
    public void A_damaged_record_is_never_believed_and_forget_record_still_removes_everything(string how)
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        var exe = game.Files.File.ReadAllBytes(game.InGame("swkotor.exe"));
        rig.Install();
        var path = JournalPath(game);
        var journal = System.Text.Json.Nodes.JsonNode.Parse(game.Files.File.ReadAllText(path))!.AsObject();
        Damage(journal, how);
        game.Files.File.WriteAllText(path, journal.ToJsonString());

        Assert.Throws<InvalidDataException>(() => rig.Journals.Read(game.GameFolder));
        var state = rig.Inspector.Inspect(null);
        Assert.Equal(RelightStatus.Damaged, state.Relight.Status);
        Assert.Contains(rig.Planner.Plan(state, new InstallOptions(), "t").Refusals, r => r.Contains("--forget-record", StringComparison.Ordinal));
        Assert.Contains(rig.Removal.Plan(state, new RemovalOptions(false), "t").Refusals, r => r.Contains("--forget-record", StringComparison.Ordinal));

        Assert.Equal(ChangeOutcome.Done, Uninstall(rig, new RemovalOptions(false, ForgetRecord: true)).Outcome);

        Assert.Equal(exe, game.Files.File.ReadAllBytes(game.InGame("swkotor.exe")));
        Assert.Equal(FakeDll.Original(), game.Files.File.ReadAllBytes(game.InGame("binkw32.dll")));
        Assert.False(game.Files.Directory.Exists(game.InGame("relight")));
        Assert.Equal(RelightStatus.NotInstalled, rig.Inspector.Inspect(null).Relight.Status);
    }

    [Fact]
    public void A_record_that_calls_the_loader_the_games_own_file_never_costs_the_game_its_library()
    {
        // H-C20: originalBinkSha256 edited to the loader's fingerprint. Believed, undo would "put back" the
        // loader over itself and then delete relight_bink.dll: the game could not start.
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install();
        var path = JournalPath(game);
        var journal = System.Text.Json.Nodes.JsonNode.Parse(game.Files.File.ReadAllText(path))!.AsObject();
        journal["originalBinkSha256"] = GameFiles.Fingerprint(game.Files.File.ReadAllBytes(game.InGame("binkw32.dll")));
        game.Files.File.WriteAllText(path, journal.ToJsonString());

        var planned = rig.Removal.Plan(rig.Inspector.Inspect(null), new RemovalOptions(false), "t");

        Assert.Empty(planned.Refusals);
        var result = rig.Engine.Remove(planned.Journal!, false);
        // The plan goes through (the record reads as whole); the engine stops at the video library, which it will
        // not "put back" from a copy that is the loader itself.
        Assert.Equal(ChangeOutcome.Incomplete, result.Outcome);
        Assert.Equal(2, result.Problems.Count);
        Assert.StartsWith("binkw32.dll: No copy of the game's own binkw32.dll", result.Problems[0], StringComparison.Ordinal);
        Assert.StartsWith("relight_bink.dll was kept, because binkw32.dll is ", result.Problems[1], StringComparison.Ordinal);
        Assert.Equal(BinkKind.RelightProxy, rig.Reader.Describe(game.InGame("binkw32.dll")).Kind);
        Assert.Equal(FakeDll.Original(), game.Files.File.ReadAllBytes(game.InGame("relight_bink.dll")));
        Assert.Equal(FakeDll.Original(), game.Files.File.ReadAllBytes(rig.Journals.BackupPath(game.GameFolder, "binkw32.dll")));
    }

    [Fact]
    public void Another_mods_loader_without_forwarders_that_renamed_relights_loader_is_left_alone()
    {
        // H-C23: a GetProcAddress-style proxy (no PE forwarders, no Relight marker) put in as binkw32.dll, with
        // Relight's loader renamed to be the "original" it loads. It is not the game's own newer library.
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install();
        game.Files.File.Move(game.InGame("binkw32.dll"), game.InGame("binkw32_orig.dll"));
        var proxy = FakeDll.Build(FakeDll.BinkExports, null, seed: 9);
        game.Files.File.WriteAllBytes(game.InGame("binkw32.dll"), proxy);

        var result = Uninstall(rig);

        Assert.Equal(ChangeOutcome.Incomplete, result.Outcome);
        Assert.Contains(result.Problems, p => p.Contains("another mod", StringComparison.Ordinal) && p.Contains("Verify integrity", StringComparison.Ordinal));
        Assert.Equal(proxy, game.Files.File.ReadAllBytes(game.InGame("binkw32.dll")));
        Assert.Equal(FakeDll.Original(), game.Files.File.ReadAllBytes(game.InGame("relight_bink.dll")));
        Assert.Equal(FakeDll.Original(), game.Files.File.ReadAllBytes(rig.Journals.BackupPath(game.GameFolder, "binkw32.dll")));

        // The way on that the message names: remove that mod (its file, and Relight's loader back under its name).
        game.Files.File.Delete(game.InGame("binkw32.dll"));
        game.Files.File.Move(game.InGame("binkw32_orig.dll"), game.InGame("binkw32.dll"));
        Assert.Equal(ChangeOutcome.Done, Uninstall(rig).Outcome);
        Assert.Equal(FakeDll.Original(), game.Files.File.ReadAllBytes(game.InGame("binkw32.dll")));
    }

    [Fact]
    public void Files_without_a_record_and_without_the_kept_original_are_not_reported_as_cleanly_removed()
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install();
        game.Files.Directory.Delete(game.Environment.DataFolder, recursive: true);
        game.Files.File.Delete(game.InGame("relight_bink.dll"));

        var result = Uninstall(rig);

        Assert.Equal(ChangeOutcome.Incomplete, result.Outcome);
        Assert.Contains(result.Problems, p => p.Contains("still Relight's loader", StringComparison.Ordinal) && p.Contains("Verify integrity", StringComparison.Ordinal));

        game.SteamVerify();
        Assert.Equal(ChangeOutcome.Done, Uninstall(rig).Outcome);
        Assert.Equal(RelightStatus.NotInstalled, rig.Inspector.Inspect(null).Relight.Status);
    }

    [Fact]
    public void With_the_game_in_two_libraries_removal_asks_which_one_and_touches_neither()
    {
        var game = FakeGame.Create(new FakeGameOptions { SecondLibrary = true });
        game.Files.AddFile(game.Files.Path.Combine(game.SteamRoot, "steamapps", "appmanifest_32370.acf"), new("\"AppState\"\n{\n\t\"installdir\"\t\t\"swkotor\"\n}\n"));
        game.Files.AddFile(game.Files.Path.Combine(game.SteamRoot, "steamapps", "common", "swkotor", "swkotor.exe"), new("x"));
        var rig = game.Rig();
        var state = rig.Inspector.Inspect(null);
        Assert.True(state.Location.Ambiguous);

        var plan = rig.Removal.Plan(state, new RemovalOptions(false, Purge: true), "t");

        Assert.Contains(plan.Refusals, r => r.Contains("--game-dir", StringComparison.Ordinal));
        Assert.Null(plan.Journal);
        Assert.Empty(rig.Removal.Plan(rig.Inspector.Inspect(game.GameFolder), new RemovalOptions(false), "t").Refusals);
    }

    [Fact]
    public void From_every_state_some_command_makes_progress()
    {
        // Each entry damages a fresh install in one way; afterwards one of the listed ways must
        // lead back to "installed" or "not installed" with a game that can start.
        var damage = new Dictionary<string, Action<FakeGame>>
        {
            ["installed"] = _ => { },
            ["steam put its file back"] = g => g.SteamVerify(),
            ["the game was updated"] = g => g.Files.File.WriteAllBytes(g.InGame("binkw32.dll"), FakeDll.Original(seed: 3)),
            ["kept original missing"] = g => g.Files.File.Delete(g.InGame("relight_bink.dll")),
            ["graphics fix missing"] = g => g.Files.File.Delete(g.InGame("relight/k1-modern-driver-compatibility.asi")),
            ["loader emptied"] = g => g.Files.File.WriteAllBytes(g.InGame("binkw32.dll"), []),
            ["record unreadable"] = g => g.Files.File.WriteAllText(JournalPath(g), "garbage"),
            ["record lost"] = g => g.Files.Directory.Delete(g.Environment.DataFolder, recursive: true),
            ["record lost and steam put its file back"] = g => { g.Files.Directory.Delete(g.Environment.DataFolder, recursive: true); g.SteamVerify(); },
        };
        foreach (var (name, apply) in damage)
        {
            var game = FakeGame.Create();
            var rig = game.Rig();
            rig.Install();
            apply(game);

            var settled = false;
            foreach (var attempt in new Func<bool>[]
            {
                () => rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t") is { Refusals.Count: 0 } plan && rig.Engine.Install(plan).Outcome == ChangeOutcome.Done,
                () => rig.Removal.Plan(rig.Inspector.Inspect(null), new RemovalOptions(false), "t") is { Refusals.Count: 0 } && Uninstall(rig).Outcome == ChangeOutcome.Done,
                () => rig.Removal.Plan(rig.Inspector.Inspect(null), new RemovalOptions(false, ForgetRecord: true), "t") is { Refusals.Count: 0 } && Uninstall(rig, new RemovalOptions(false, ForgetRecord: true)).Outcome == ChangeOutcome.Done,
            })
            {
                if (attempt())
                {
                    settled = true;
                    break;
                }
            }

            var status = rig.Inspector.Inspect(null).Relight.Status;
            Assert.True(settled && status is RelightStatus.Installed or RelightStatus.NotInstalled, $"'{name}' ended as {status}");
            var kind = rig.Reader.Describe(game.InGame("binkw32.dll")).Kind;
            Assert.True(kind is BinkKind.Original or BinkKind.RelightProxy, $"'{name}': binkw32.dll is {kind}");
            if (kind == BinkKind.RelightProxy)
            {
                Assert.Equal(BinkKind.Original, rig.Reader.Describe(game.InGame("relight_bink.dll")).Kind);
            }
        }
    }

    [Fact]
    public void A_settings_file_saved_as_utf16_is_refused_not_wrecked()
    {
        var game = FakeGame.Create();
        var ini = game.InGame("swkotor.ini");
        var utf16 = System.Text.Encoding.Unicode.GetPreamble().Concat(System.Text.Encoding.Unicode.GetBytes(FakeGame.Ini)).ToArray();
        game.Files.File.WriteAllBytes(ini, utf16);
        var rig = game.Rig();

        var plan = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t");

        Assert.Contains(plan.Refusals, r => r.Contains("not a plain text file", StringComparison.Ordinal) && r.Contains("Save As", StringComparison.Ordinal));
        Assert.Equal(utf16, game.Files.File.ReadAllBytes(ini));
        Assert.True(IniEditor.IsPlainText(System.Text.Encoding.UTF8.GetBytes(FakeGame.Ini)));
        Assert.True(IniEditor.IsPlainText([0xEF, 0xBB, 0xBF, (byte)'[', (byte)'a', (byte)']']));
        Assert.False(IniEditor.IsPlainText([(byte)'a', 0, (byte)'b']));
    }

    [Theory]
    [InlineData("~ DPIUNAWARE")]
    [InlineData("~ GDIDPISCALING DPIUNAWARE")]
    public void A_dpi_setting_the_user_chose_is_left_alone(string theirs)
    {
        var game = FakeGame.Create(new FakeGameOptions { CompatibilityFlags = theirs });
        var rig = game.Rig();
        var before = game.Snapshot();
        var key = game.InGame("swkotor.exe");

        var plan = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(), "t");
        Assert.Contains(plan.Notes, n => n.Contains("left as it is", StringComparison.Ordinal));
        Assert.DoesNotContain(plan.Journal!.Ops, o => o.Kind == OpKind.RegistryToken);
        rig.Engine.Install(plan);

        Assert.Equal(theirs, game.Registry.ReadString(GameFiles.LayersKey, key));
        rig.Uninstall();
        Assert.Equal(theirs, game.Registry.ReadString(GameFiles.LayersKey, key));
        Assert.Equal(before, game.Snapshot());
    }

    [Theory]
    [InlineData("~ DPIUNAWARE")]
    [InlineData("~ GDIDPISCALING DPIUNAWARE")]
    public void A_dpi_setting_the_user_chose_after_install_is_left_alone_by_an_update(string theirs)
    {
        // H-C35: the user switched the DPI override in the exe's properties after install (Windows replaced
        // HIGHDPIAWARE); a later install must not add it back next to theirs.
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install();
        var key = game.InGame("swkotor.exe");
        game.Registry.Set(GameFiles.LayersKey, key, theirs);

        var plan = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(CrashFixes: false), "t");
        Assert.Contains(plan.Notes, n => n.Contains("left as it is", StringComparison.Ordinal));
        Assert.DoesNotContain(plan.Journal!.Ops, o => o.Kind == OpKind.RegistryToken);
        Assert.Equal(ChangeOutcome.Done, rig.Engine.Install(plan).Outcome);

        Assert.Equal(theirs, game.Registry.ReadString(GameFiles.LayersKey, key));
        Assert.Equal(ChangeOutcome.Done, rig.Uninstall().Outcome);
        Assert.Equal(theirs, game.Registry.ReadString(GameFiles.LayersKey, key));
    }

    [Fact]
    public void A_compatibility_value_that_was_there_and_empty_is_empty_again_after_uninstall()
    {
        var game = FakeGame.Create(new FakeGameOptions { CompatibilityFlags = string.Empty });
        var rig = game.Rig();
        var key = game.InGame("swkotor.exe");

        rig.Install();
        Assert.Equal("~ HIGHDPIAWARE", game.Registry.ReadString(GameFiles.LayersKey, key));
        rig.Uninstall();

        Assert.Equal(string.Empty, game.Registry.ReadString(GameFiles.LayersKey, key));
    }

    [Fact]
    public void A_screen_size_relight_does_not_set_gets_advice_that_can_be_followed()
    {
        var game = FakeGame.Create();
        game.Display.Connect(new Relight.Core.Ports.DisplayMode(2560, 1080, 32, 60), new Relight.Core.Ports.DisplayMode(1920, 1080, 32, 60), new Relight.Core.Ports.DisplayMode(640, 480, 32, 60));
        var rig = game.Rig();

        var plan = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(Resolution: ResolutionChoice.Native), "t");

        var refusal = Assert.Single(plan.Refusals);
        Assert.Contains("2560x1080 is not a size Relight sets", refusal, StringComparison.Ordinal);
        Assert.Contains("relight install --resolution 1920x1080", refusal, StringComparison.Ordinal);
        var followed = rig.Planner.Plan(rig.Inspector.Inspect(null), new InstallOptions(Resolution: ResolutionChoice.Exact, Size: new ScreenSize(1920, 1080)), "t");
        Assert.Empty(followed.Refusals);
    }

    [Fact]
    public void An_old_windows_mode_set_for_all_users_is_seen_by_doctor()
    {
        var game = FakeGame.Create();
        game.Registry.Machine[GameFiles.LayersKey + "|" + game.InGame("swkotor.exe")] = "~ WINXPSP3";

        var result = new Relight.Core.Doctor.CompatibilityModeCheck(game.Registry, game.Profiles).Run(game.Rig().Inspector.Inspect(null));

        Assert.Equal(Relight.Core.Doctor.CheckStatus.Warn, result.Status);
        Assert.Contains("for all users", result.Detail, StringComparison.Ordinal);
        Assert.Contains("WINXPSP3", result.Detail, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("extra")]      // every name of the game's library and one more
    [InlineData("fewer")]      // one name short
    [InlineData("ordinals")]   // the same names under other numbers
    [InlineData("unrelated")]  // some other 32-bit library put there under the name
    public void A_plain_library_with_another_export_table_is_called_what_it_is(string how)
    {
        // M5c/X3: any plain 32-bit DLL counted as the game's own binkw32.dll (only Relight's marker and forwarders
        // were told apart), so a stub-style proxy or a stray DLL passed status and doctor. The game's library is now
        // recognised by its export table: the names and numbers the bundled loader forwards.
        string[] exports = how switch
        {
            "extra" => [.. FakeDll.BinkExports, "_BinkXtra@4"],
            "fewer" => [.. FakeDll.BinkExports.Skip(1)],
            "ordinals" => [.. FakeDll.BinkExports.Reverse()],
            _ => ["DllCanUnloadNow", "DllGetClassObject"],
        };
        var game = FakeGame.Create();
        var rig = game.Rig();
        Assert.Equal(BinkKind.Original, rig.Inspector.Inspect(null).Bink.Kind);
        Assert.Equal(CheckStatus.Pass, new VideoLibraryCheck().Run(rig.Inspector.Inspect(null)).Status);
        var before = game.Snapshot();
        game.Files.File.WriteAllBytes(game.InGame("binkw32.dll"), FakeDll.Build(exports, null, seed: 9));
        var odd = game.Snapshot();

        var state = rig.Inspector.Inspect(null);
        var doctor = new VideoLibraryCheck().Run(state);
        var plan = rig.Planner.Plan(state, new InstallOptions(), "t");

        Assert.Equal(BinkKind.Other, state.Bink.Kind);
        Assert.Equal(CheckStatus.Fail, doctor.Status);
        Assert.StartsWith("binkw32.dll is not the game's own video library", doctor.Detail, StringComparison.Ordinal);
        Assert.Contains("Verify integrity of game files", doctor.Advice, StringComparison.Ordinal);
        Assert.Null(plan.Journal);
        var refusal = Assert.Single(plan.Refusals);
        Assert.StartsWith("binkw32.dll is not the game's own video library", refusal, StringComparison.Ordinal);
        Assert.Equal(how is "extra", refusal.Contains("does not pass on: _BinkXtra@4", StringComparison.Ordinal));
        Assert.Equal(odd, game.Snapshot());
        Assert.NotEqual(before, odd);
    }

    [Fact]
    public void Removal_treats_a_library_with_another_export_table_as_it_treated_any_plain_library()
    {
        // The other half of M5c/X3: uninstall's rules (7e978cc, H-C23) were written for "a library with its own code".
        // A game update that brings a library with a new export table is still the game's own file to it: left as it is.
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install();
        var updated = FakeDll.Build([.. FakeDll.BinkExports, "_BinkNewIn2027@4"], null, seed: 5);
        game.Files.File.WriteAllBytes(game.InGame("binkw32.dll"), updated);
        Assert.Equal(BinkKind.Other, rig.Inspector.Inspect(null).Bink.Kind);

        var result = Uninstall(rig);

        Assert.Equal(ChangeOutcome.Done, result.Outcome);
        Assert.Contains("binkw32.dll is the game's own file in a newer version: left as it is", result.Done);
        Assert.Equal(updated, game.Files.File.ReadAllBytes(game.InGame("binkw32.dll")));
    }
}
