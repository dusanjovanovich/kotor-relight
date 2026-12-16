using Relight.Core.Doctor;
using Relight.Core.Games;
using Relight.TestKit;

namespace Relight.Core.Tests;

public class DoctorTests
{
    private static IDoctorCheck[] AllChecks(FakeGame game) =>
    [
        new PlatformCheck(), new GameFoundCheck(), new ExeBuildCheck(), new GameNotRunningCheck(),
        new ConflictsCheck(), new CompatibilityModeCheck(game.Registry, game.Profiles), new FaultTolerantHeapCheck(game.Registry, game.Profiles), new SettingsFileCheck(), new GamePathCheck(),
    ];

    private static DoctorReport Run(FakeGameOptions? options = null, string? gameDir = null)
    {
        var game = FakeGame.Create(options);
        var inspector = game.Rig().Inspector;
        return new DoctorRunner(AllChecks(game)).Run(inspector.Inspect(gameDir));
    }

    private static CheckStatus Status(DoctorReport report, string id) => report.Checks.Single(c => c.Id == id).Status;

    [Fact]
    public void A_clean_steam_game_passes_every_check()
    {
        var report = Run();

        Assert.True(report.Healthy);
        Assert.All(report.Checks, c => Assert.Equal(CheckStatus.Pass, c.Status));
    }

    [Fact]
    public void A_virtualstore_copy_of_the_settings_saves_or_relight_is_named_with_its_folder()
    {
        var game = FakeGame.Create();
        var local = game.Files.Path.Combine(game.Root, "Users", "Jane", "AppData", "Local");
        game.Environment.Variables["LOCALAPPDATA"] = local;
        var check = new VirtualStoreCheck(game.Files, game.Environment, game.Profiles);
        var state = game.Rig().Inspector.Inspect(null);
        Assert.Equal(new CheckResult("virtualstore", "VirtualStore", CheckStatus.Pass, "No copies of the game's files in Windows' VirtualStore."), check.Run(state));

        // The game folder without its drive, under VirtualStore.
        var store = game.Files.Path.Combine(local, "VirtualStore", game.GameFolder[game.Files.Path.GetPathRoot(game.GameFolder)!.Length..]);
        game.Files.Directory.CreateDirectory(game.Files.Path.Combine(store, "saves", "000001 - Game1"));
        game.Files.File.WriteAllText(game.Files.Path.Combine(store, "swkotor.ini"), "[Graphics Options]\nWidth=640\n");
        game.Files.Directory.CreateDirectory(game.Files.Path.Combine(store, "relight"));

        var result = check.Run(state);

        Assert.Equal(CheckStatus.Warn, result.Status);
        Assert.Equal($"Windows keeps its own copies of swkotor.ini, saves, relight in {store}. The game may read those instead of the ones in the game folder, so settings, saves or Relight's files there win over what Relight installed.", result.Detail);
        Assert.Equal("Do not delete that folder blindly: your newest saves may be there. Copy what you want to keep from it into the game folder, then move the VirtualStore folder away and start the game. See the user guide, \"VirtualStore\".", result.Advice);
    }

    [Fact]
    public void Virtualstore_is_skipped_where_there_is_no_local_app_data()
    {
        var game = FakeGame.Create();
        game.Environment.Variables.Remove("LOCALAPPDATA");

        var result = new VirtualStoreCheck(game.Files, game.Environment, game.Profiles).Run(game.Rig().Inspector.Inspect(null));

        Assert.Equal(CheckStatus.Skip, result.Status);
    }

    [Fact]
    public void No_game_fails_once_and_skips_the_rest()
    {
        var report = Run(new FakeGameOptions { NoSteam = true });

        Assert.False(report.Healthy);
        Assert.Equal(CheckStatus.Fail, Status(report, "game-found"));
        Assert.All(report.Checks.Where(c => c.Id is not ("platform" or "game-found")), c => Assert.Equal(CheckStatus.Skip, c.Status));
    }

    [Fact]
    public void An_unknown_exe_fails_and_a_known_other_build_warns()
    {
        Assert.Equal(CheckStatus.Fail, Status(Run(new FakeGameOptions { Exe = FakeExeChoice.Unknown }), "exe-build"));
        Assert.Equal(CheckStatus.Warn, Status(Run(new FakeGameOptions { Exe = FakeExeChoice.Clean }), "exe-build"));
    }

    [Fact]
    public void Conflicting_mods_fail()
    {
        Assert.Equal(CheckStatus.Fail, Status(Run(new FakeGameOptions { Kmrp = true }), "other-mods"));

        // Since M2 Relight carries the graphics fix itself, so a second copy of it is a conflict, not a note.
        Assert.Equal(CheckStatus.Fail, Status(Run(new FakeGameOptions { AsiLoader = true }), "other-mods"));
    }

    [Theory]
    [InlineData("~ WINXPSP3", CheckStatus.Warn)]
    [InlineData("~ HIGHDPIAWARE WIN8RTM", CheckStatus.Warn)]
    [InlineData("~ HIGHDPIAWARE DISABLEDXMAXIMIZEDWINDOWEDMODE", CheckStatus.Pass)]
    public void Old_windows_compatibility_modes_warn(string flags, CheckStatus expected) =>
        Assert.Equal(expected, Status(Run(new FakeGameOptions { CompatibilityFlags = flags }), "compat-mode"));

    [Theory]
    [InlineData("~ FaultTolerantHeap", null, CheckStatus.Warn, "for your user")]
    [InlineData("~ HIGHDPIAWARE faulttolerantheap", null, CheckStatus.Warn, "for your user")]
    [InlineData(null, "FaultTolerantHeap", CheckStatus.Warn, "for all users")]
    [InlineData("~ HIGHDPIAWARE", "~ WINXPSP3", CheckStatus.Pass, "not switched on")]
    [InlineData("~ FaultTolerantHeapX", null, CheckStatus.Pass, "not switched on")]
    public void Windows_fault_tolerant_heap_on_the_game_is_a_warning_that_says_what_it_means(string? user, string? machine, CheckStatus expected, string says)
    {
        // H-K1: Windows switches it on by itself after a few crashes; it can hide the double free the save
        // fix's observe run is meant to catch.
        var game = FakeGame.Create(new FakeGameOptions { CompatibilityFlags = user });
        if (machine is not null)
        {
            game.Registry.Machine[Relight.Core.Changes.GameFiles.LayersKey + "|" + game.InGame("swkotor.exe")] = machine;
        }

        var result = new DoctorRunner(AllChecks(game)).Run(game.Rig().Inspector.Inspect(null)).Checks.Single(c => c.Id == "fault-tolerant-heap");

        Assert.Equal(expected, result.Status);
        Assert.Contains(says, result.Detail, StringComparison.Ordinal);
        if (expected == CheckStatus.Warn)
        {
            Assert.Contains("save fix", result.Advice, StringComparison.Ordinal);
            // Microsoft's own words (learn.microsoft.com, "Fault Tolerant Heap", Win7 app quality): the command,
            // from an elevated command prompt, clears every program from the list, so others may crash again.
            // Nothing says that reset removes the game's own entry; Raymond Chen (The Old New Thing, 2012-01-25)
            // puts it in AppCompatFlags\Layers and says to delete it there (final safety review #3).
            Assert.EndsWith("To clear it, run Rundll32.exe fthsvc.dll,FthSysprepSpecialize from an elevated command prompt (a terminal opened as administrator). This clears Windows' list for every program, so another program it was protecting may begin to crash again. Then start the game again. If 'relight doctor' still warns, open the Registry Editor and remove the word FaultTolerantHeap from the value named after swkotor.exe's full path, under HKEY_CURRENT_USER\\Software\\Microsoft\\Windows NT\\CurrentVersion\\AppCompatFlags\\Layers (no administrator needed) or the same key under HKEY_LOCAL_MACHINE (as administrator); keep the value's other words.", result.Advice, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Running_game_missing_ini_and_simulation_warn()
    {
        var report = Run(new FakeGameOptions { Running = true, Ini = false });

        Assert.Equal(CheckStatus.Warn, Status(report, "game-closed"));
        Assert.Equal(CheckStatus.Warn, Status(report, "settings-file"));
        Assert.True(report.Healthy);
    }

    [Fact]
    public void Every_warning_and_failure_comes_with_advice()
    {
        var reports = new[]
        {
            Run(new FakeGameOptions { NoSteam = true }),
            Run(new FakeGameOptions { Exe = FakeExeChoice.Unknown, Kmrp = true, Running = true, Ini = false, CompatibilityFlags = "WINXPSP2" }),
            Run(new FakeGameOptions { Exe = FakeExeChoice.Clean, AsiLoader = true }),
        };

        Assert.All(reports.SelectMany(r => r.Checks).Where(c => c.Status is CheckStatus.Warn or CheckStatus.Fail), c => Assert.False(string.IsNullOrWhiteSpace(c.Advice)));
    }

    [Fact]
    public void Check_ids_are_unique()
    {
        var checks = AllChecks(FakeGame.Create());

        Assert.Equal(checks.Length, checks.Select(c => c.Id).Distinct().Count());
    }

    [Fact]
    public void A_bundled_file_that_fails_its_fingerprint_fails_this_copy_and_says_to_download_again()
    {
        var game = FakeGame.Create();
        var state = game.Rig().Inspector.Inspect(null);

        var result = new ThisCopyCheck(new DamagedPayload(game.Payload)).Run(state);

        Assert.Equal(new CheckResult("this-copy", "This copy of Relight", CheckStatus.Fail, DamagedPayload.Message, "Download Relight again and compare the zip with SHA256SUMS.txt."), result);
    }

    [Fact]
    public void An_unknown_exe_and_a_missing_one_fail_with_advice()
    {
        var game = FakeGame.Create(new FakeGameOptions { Exe = FakeExeChoice.Unknown });
        var state = game.Rig().Inspector.Inspect(null);

        Assert.Equal(new CheckResult("exe-build", "Game exe", CheckStatus.Fail, "The exe is not a build Relight knows (it may have been patched).", "Relight never changes a game it cannot identify. Steam's \"Verify integrity of game files\" restores the original."), new ExeBuildCheck().Run(state));

        // The locator finds a folder only with the exe in it, so a missing exe reaches the check only when it goes
        // between finding the folder and reading the exe: the state is made by hand here.
        var missing = state with { Exe = new ExeInfo(ExeKind.Missing, 0, null, null, "No exe.", false) };
        Assert.Equal(new CheckResult("exe-build", "Game exe", CheckStatus.Fail, "The exe is missing.", "Steam's \"Verify integrity of game files\" restores it."), new ExeBuildCheck().Run(missing));
    }

    [Fact]
    public void Another_loader_alone_is_a_warning_that_names_it()
    {
        var game = FakeGame.Create();
        game.Add("dinput8.dll", "stub");

        var result = new ConflictsCheck().Run(game.Rig().Inspector.Inspect(null));

        Assert.Equal(new CheckResult("other-mods", "Other mods", CheckStatus.Warn, "Found: ASI loader (dinput8.dll).", "These load other code into the game. They may overlap with Relight's fixes."), result);
    }

    [Theory]
    [InlineData(180, CheckStatus.Pass)]
    [InlineData(181, CheckStatus.Warn)]
    public void A_long_game_path_warns_past_180_characters(int length, CheckStatus expected)
    {
        var game = FakeGame.Create();
        var state = game.Rig().Inspector.Inspect(null);
        var prefix = game.Files.Path.Combine(game.Root, "Games") + game.Files.Path.DirectorySeparatorChar;
        var path = prefix + new string('a', length - prefix.Length);

        var result = new GamePathCheck().Run(state with { Location = state.Location with { Path = path } });

        Assert.Equal(expected, result.Status);
        if (expected == CheckStatus.Warn)
        {
            Assert.Equal("The path is 181 characters long.", result.Detail);
            Assert.Equal("Old games and Windows limit paths to about 260 characters. A shorter Steam library path is safer.", result.Advice);
        }
    }

    [Fact]
    public void A_game_path_outside_plain_ascii_warns()
    {
        var game = FakeGame.Create();
        var state = game.Rig().Inspector.Inspect(null);
        var path = game.Files.Path.Combine(game.Root, "Igre", "Šah", "swkotor");

        var result = new GamePathCheck().Run(state with { Location = state.Location with { Path = path } });

        Assert.Equal(new CheckResult("game-path", "Folder location", CheckStatus.Warn, "The path contains characters outside plain ASCII.", "The game's engine handles such paths poorly. A Steam library in a plain-named folder is safer."), result);
    }

    [Fact]
    public void Another_mods_proxy_and_a_file_that_is_not_a_library_fail_the_video_library()
    {
        var foreign = FakeGame.Create(new FakeGameOptions { ForeignProxy = true });
        Assert.Equal(new CheckResult("video-library", "Video library", CheckStatus.Fail, "binkw32.dll has been replaced by another mod's loader.", "Remove that mod first, or use Steam's \"Verify integrity of game files\"."), new VideoLibraryCheck().Run(foreign.Rig().Inspector.Inspect(null)));

        var text = FakeGame.Create();
        text.Add("binkw32.dll", "this is not a Windows library");
        var state = text.Rig().Inspector.Inspect(null);
        Assert.Equal(BinkKind.Invalid, state.Bink.Kind);
        Assert.Equal(new CheckResult("video-library", "Video library", CheckStatus.Fail, "binkw32.dll is not a 32-bit Windows library.", "Steam's \"Verify integrity of game files\" restores it."), new VideoLibraryCheck().Run(state));
    }

    [Theory]
    [InlineData("reverted", CheckStatus.Warn, "Installed, but the game's own video library is back (Steam's file check does this), so Relight does not load.", "Run 'relight install' to put the loader back, or 'relight uninstall' to remove the rest.")]
    [InlineData("interrupted", CheckStatus.Warn, "An install did not finish.", "Run 'relight install' to finish it, or 'relight uninstall' to undo it.")]
    [InlineData("orphaned", CheckStatus.Warn, "Relight's files are here, but its record of the install is missing.", "Run 'relight uninstall' to remove the files, then install again.")]
    [InlineData("damaged", CheckStatus.Fail, "Installed, but some files are not as Relight left them. relight/LICENSES.txt has been changed.", "Run 'relight install' to repair it, or 'relight restore' to put the game back as it was.")]
    public void An_install_that_is_not_whole_is_named_with_the_way_out(string shape, CheckStatus expected, string detail, string advice)
    {
        var game = FakeGame.Create();
        var rig = game.Rig();
        rig.Install();
        switch (shape)
        {
            case "reverted":
                game.SteamVerify();
                break;
            case "interrupted":
                rig.Journals.Write(rig.Journals.Read(game.GameFolder)! with { Phase = Relight.Core.Changes.JournalPhase.Installing });
                break;
            case "orphaned":
                game.Files.Directory.Delete(game.Environment.DataFolder, recursive: true);
                break;
            default:
                game.Add(Relight.Core.Changes.GameFiles.Licences, "edited by hand");
                break;
        }

        var result = new RelightInstallCheck().Run(rig.Inspector.Inspect(null));

        Assert.Equal(new CheckResult("relight", "Relight", expected, detail, advice), result);
    }

    [Fact]
    public void Checks_that_need_the_game_skip_under_their_own_id_and_title_when_there_is_none()
    {
        var game = FakeGame.Create(new FakeGameOptions { NoSteam = true });
        IDoctorCheck[] needGame = [new VideoLibraryCheck(), new RelightInstallCheck(), new LastRunCheck(), new ScreenCheck(), new GraphicsCardCheck(game.Registry)];

        var report = new DoctorRunner(needGame).Run(game.Rig().Inspector.Inspect(null));

        Assert.Equal(
            [("video-library", "Video library"), ("relight", "Relight"), ("last-run", "Last game start"), ("screen", "Screen"), ("graphics-card", "Graphics card")],
            report.Checks.Select(c => (c.Id, c.Title)));
        Assert.All(report.Checks, c => Assert.Equal(new CheckResult(c.Id, c.Title, CheckStatus.Skip, "Skipped: the game was not found."), c));
    }

    /// <summary>A payload whose loader no longer matches its fingerprint, as a damaged download would be.</summary>
    private sealed class DamagedPayload(Relight.Core.Ports.IPayloadStore inner) : Relight.Core.Ports.IPayloadStore
    {
        public const string Message = "The bundled file 'loader' does not match its fingerprint. This copy of Relight is damaged.";

        public bool Complete => inner.Complete;

        public IReadOnlyList<Relight.Core.Ports.PayloadItem> Items => inner.Items;

        public string Licences => inner.Licences;

        public byte[] Read(string id) => id == "loader" ? throw new InvalidDataException(Message) : inner.Read(id);
    }
}
