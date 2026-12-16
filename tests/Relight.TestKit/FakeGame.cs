using System.IO.Abstractions.TestingHelpers;
using Relight.Core.Games;

namespace Relight.TestKit;

/// <summary>Which exe the fake game folder holds.</summary>
public enum FakeExeChoice
{
    Steam,
    Clean,
    Unknown,
    None,
}

/// <summary>What the fake game should look like.</summary>
public sealed record FakeGameOptions
{
    public FakeExeChoice Exe { get; init; } = FakeExeChoice.Steam;

    public bool Ini { get; init; } = true;

    public bool Kmrp { get; init; }

    public bool AsiLoader { get; init; }

    /// <summary>binkw32.dll is another mod's proxy.</summary>
    public bool ForeignProxy { get; init; }

    public bool Running { get; init; }

    public string? CompatibilityFlags { get; init; }

    /// <summary>Put the game in a second Steam library instead of the main one.</summary>
    public bool SecondLibrary { get; init; }

    /// <summary>Leave Steam out entirely: the game is only reachable with --game-dir.</summary>
    public bool NoSteam { get; init; }
}

/// <summary>
/// A whole pretend PC in memory: a Steam install with its library files, the game folder with a
/// synthetic exe and settings, a registry and a process list. Tests run the real code against it.
/// </summary>
public sealed class FakeGame
{
    public const string Ini = """
        [Graphics Options]
        FullScreen=1
        Width=1280
        Height=960
        RefreshRate=60
        V-Sync=1
        Grass=0
        Soft Shadows=0
        Frame Buffer=0
        Anti Aliasing=0

        [Sound Options]
        EAX=0
        """;

    private const string LayersKey = @"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers";

    private FakeGame(string root)
    {
        Root = root;
        SteamRoot = Files.Path.Combine(root, "Steam");
        Environment = new FakeEnvironment(Files.Path.Combine(root, "RelightData"));
        Environment.Variables["LOCALAPPDATA"] = Files.Path.Combine(root, "LocalAppData");
    }

    public MockFileSystem Files { get; } = new();

    public FakeRegistry Registry { get; } = new();

    public FakeProcesses Processes { get; } = new();

    public FakeEnvironment Environment { get; }

    public FakePayloadStore Payload { get; } = new();

    public FakeLock Lock { get; } = new();

    public FakeCrashLog Crashes { get; } = new();

    public FakeLauncher Launcher { get; } = new();

    /// <summary>Whether Relight runs elevated (as administrator) on this pretend PC.</summary>
    public FakeProcessToken Token { get; } = new();

    /// <summary>Which folder a path is: junctions and links on this pretend PC (H-C36).</summary>
    public FakeFolderIdentity Folders { get; } = new();

    /// <summary>The console's answer to escape codes (colour); yes unless a test says otherwise.</summary>
    public FakeConsoleEscapes Escapes { get; } = new();

    /// <summary>What "waiting a moment" does in a test: nothing by default; a test may advance its pretend game here.</summary>
    public Action? OnWait { get; set; }

    /// <summary>The user's Ctrl+C, for tests that press it.</summary>
    public CancellationToken Stop { get; set; }

    public FakeDisplay Display { get; } = new();

    /// <summary>The clock the engine reads (for the names of saves copies). The real one unless a test sets another.</summary>
    public TimeProvider Clock { get; set; } = TimeProvider.System;

    public FakeProfiles Profiles { get; private set; } = new(new EmbeddedGameProfileProvider().Profile);

    /// <summary>The top of the pretend disk. Different per operating system; scrub it from snapshots.</summary>
    public string Root { get; }

    public string SteamRoot { get; }

    /// <summary>The game folder.</summary>
    public string GameFolder { get; private set; } = string.Empty;

    public static FakeGame Create(FakeGameOptions? options = null)
    {
        options ??= new FakeGameOptions();
        // The same length on both systems, so a path near the screen's 100 columns wraps the same way in every snapshot
        // (C:\FakePC is two characters longer than /FakePC and wrapped the saves line on Windows only).
        var game = new FakeGame(OperatingSystem.IsWindows() ? @"C:\Fake" : "/FakePC");
        var files = game.Files;
        var library = options.SecondLibrary ? files.Path.Combine(game.Root, "Games", "SteamLibrary") : game.SteamRoot;
        game.GameFolder = files.Path.Combine(library, "steamapps", "common", "swkotor");

        files.AddDirectory(files.Path.Combine(game.SteamRoot, "steamapps"));
        files.AddDirectory(game.GameFolder);
        files.AddFile(
            files.Path.Combine(game.SteamRoot, "steamapps", "libraryfolders.vdf"),
            new MockFileData(LibraryFolders(game.SteamRoot, options.SecondLibrary ? library : null)));
        files.AddFile(
            files.Path.Combine(library, "steamapps", "appmanifest_32370.acf"),
            new MockFileData("\"AppState\"\n{\n\t\"appid\"\t\t\"32370\"\n\t\"name\"\t\t\"STAR WARS - Knights of the Old Republic\"\n\t\"installdir\"\t\t\"swkotor\"\n}\n"));
        if (!options.NoSteam)
        {
            game.Registry.Set(@"Software\Valve\Steam", "SteamPath", game.SteamRoot);
        }

        game.AddExe(options.Exe);
        files.AddFile(files.Path.Combine(game.GameFolder, "binkw32.dll"), new MockFileData(options.ForeignProxy ? FakeDll.ForeignProxy() : FakeDll.Original()));
        game.Add("saves/000001 - Game1/SAVEGAME.sav", "save");
        if (options.Ini)
        {
            game.Add("swkotor.ini", Ini);
        }

        if (options.Kmrp)
        {
            game.Add("KotorPatcher.dll", "stub");
            game.Add("binkw32Hooked.dll", "stub");
            game.Add("patch_config.toml", "stub");
            game.Add("patches/kmrp.dll", "stub");
        }

        if (options.AsiLoader)
        {
            game.Add("dinput8.dll", "stub");
            game.Add("k1-modern-driver-compatibility.asi", "stub");
        }

        if (options.Running)
        {
            game.Processes.Running.Add("swkotor");
        }

        if (options.CompatibilityFlags is not null)
        {
            game.Registry.Set(LayersKey, files.Path.Combine(game.GameFolder, "swkotor.exe"), options.CompatibilityFlags);
        }

        return game;
    }

    /// <summary>Adds a file to the game folder (forward slashes are fine).</summary>
    /// <summary>
    /// The game was started: the loader's log (relight\relight.log, usually from <see cref="LoaderLogBuilder"/>) and
    /// the graphics fix's own log beside it, as a good start of the fix leaves it unless another is given.
    /// </summary>
    public void Played(string loaderLog, string fixLog = LoaderLogBuilder.FixLog)
    {
        Add("relight/relight.log", loaderLog);
        Add("logs/K1DriverCompat.log", fixLog);
    }

    public void Add(string relativePath, string content) =>
        Files.AddFile(Files.Path.Combine(GameFolder, relativePath.Replace('/', Files.Path.DirectorySeparatorChar)), new MockFileData(content));

    /// <summary>The path of a file in the game folder (forward slashes are fine).</summary>
    public string InGame(string relativePath) => Files.Path.Combine(GameFolder, relativePath.Replace('/', Files.Path.DirectorySeparatorChar));

    /// <summary>What Steam's "Verify integrity of game files" does: the game's own files come back, extra files stay.</summary>
    public void SteamVerify() => Files.File.WriteAllBytes(InGame("binkw32.dll"), FakeDll.Original());

    /// <summary>
    /// Every file and folder on the pretend disk outside Relight's data folder, with each file's bytes and
    /// read-only flag, plus the registry. Folders count: an empty folder left behind is a difference too.
    /// </summary>
    public Dictionary<string, string> Snapshot()
    {
        var all = Files.AllFiles
            .Where(f => !InDataFolder(f))
            .ToDictionary(f => f, f => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Files.File.ReadAllBytes(f)))
                + (Files.File.GetAttributes(f).HasFlag(FileAttributes.ReadOnly) ? " read-only" : string.Empty));
        foreach (var folder in Files.AllDirectories.Where(d => !InDataFolder(d)))
        {
            all["dir:" + folder.TrimEnd('/', '\\')] = "dir";
        }

        foreach (var (key, value) in Registry.All)
        {
            all["registry:" + key] = value;
        }

        return all;
    }

    /// <summary>True for Relight's data folder and everything in it.</summary>
    public bool InDataFolder(string path) =>
        path.TrimEnd('/', '\\') == Environment.DataFolder || path.StartsWith(Environment.DataFolder + Files.Path.DirectorySeparatorChar, StringComparison.Ordinal);

    /// <summary>The services wired to this fake PC.</summary>
    public Rig Rig() => new(this);

    /// <summary>The services wired to this fake PC through a disk and registry that count every change and can fail one.</summary>
    public Rig Rig(Faults faults) => new(this, new FaultyFileSystem(Files, faults), Environment, new FaultyRegistry(Registry, faults));

    /// <summary>Copies the whole pretend disk into a real folder, for tests that run the real program.</summary>
    public string WriteToDisk(string realFolder)
    {
        foreach (var path in Files.AllFiles)
        {
            var relative = path[Root.Length..].TrimStart('/', '\\');
            var target = Path.Combine(realFolder, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllBytes(target, Files.File.ReadAllBytes(path));
        }

        return Path.Combine(realFolder, GameFolder[Root.Length..].TrimStart('/', '\\'));
    }

    private static string LibraryFolders(string steamRoot, string? second)
    {
        static string Escape(string path) => path.Replace("\\", "\\\\", StringComparison.Ordinal);
        var text = "\"libraryfolders\"\n{\n\t\"0\"\n\t{\n\t\t\"path\"\t\t\"" + Escape(steamRoot) + "\"\n\t\t\"apps\"\n\t\t{\n\t\t\t\"228980\"\t\t\"1\"\n\t\t}\n\t}\n";
        if (second is not null)
        {
            text += "\t\"1\"\n\t{\n\t\t\"path\"\t\t\"" + Escape(second) + "\"\n\t\t\"apps\"\n\t\t{\n\t\t\t\"32370\"\t\t\"1\"\n\t\t}\n\t}\n";
        }

        return text + "}\n";
    }

    private void AddExe(FakeExeChoice choice)
    {
        if (choice == FakeExeChoice.None)
        {
            return;
        }

        var steam = FakeExe.Build(FakeExeLayout.Steam);
        var clean = FakeExe.Build(FakeExeLayout.Clean);
        var bytes = choice switch
        {
            FakeExeChoice.Steam => steam,
            FakeExeChoice.Clean => clean,
            _ => FakeExe.Build(FakeExeLayout.Clean, seed: 99),
        };
        Files.AddFile(Files.Path.Combine(GameFolder, "swkotor.exe"), new MockFileData(bytes));

        // Teach the profile the synthetic fingerprints, in place of the real ones.
        var profile = Profiles.Profile;
        Profiles = new FakeProfiles(profile with
        {
            Builds =
            [
                .. profile.Builds.Select(b => b.Id switch
                {
                    "steam" => b with { Sha256 = FakeExe.Fingerprint(steam), Size = steam.Length },
                    "gog" => b with { Sha256 = FakeExe.Fingerprint(clean), Size = clean.Length },
                    _ => b,
                }),
            ],
        });
    }
}
