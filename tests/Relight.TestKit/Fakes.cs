using System.IO.Abstractions;
using Relight.Core;
using Relight.Core.Changes;
using Relight.Core.Games;
using Relight.Core.Ports;

namespace Relight.TestKit;

/// <summary>An in-memory per-user registry.</summary>
public sealed class FakeRegistry : IRegistryStore
{
    private readonly Dictionary<string, string> values = new(StringComparer.OrdinalIgnoreCase);

    public bool IsSimulated { get; set; }

    /// <summary>Values of the machine-wide registry, which the tool may only read.</summary>
    public Dictionary<string, string> Machine { get; } = [];

    public string? ReadMachineString(string keyPath, string valueName) => Machine.GetValueOrDefault(keyPath + "|" + valueName);

    private readonly Dictionary<string, string> others = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Values of another kind that <see cref="ReadString"/> still reads as text: REG_EXPAND_SZ, expanded.</summary>
    private readonly Dictionary<string, string> expanded = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Thrown by every per-user call when set: a key closed to this user, as the Windows adapter reports it
    /// (an <see cref="UnauthorizedAccessException"/>, M11-N1).
    /// </summary>
    public Exception? Fault { get; set; }

    public string? ReadString(string keyPath, string valueName)
    {
        ThrowFault();
        return values.TryGetValue(keyPath + "|" + valueName, out var value) ? value : expanded.GetValueOrDefault(keyPath + "|" + valueName);
    }

    public RegistryValue ReadValue(string keyPath, string valueName)
    {
        ThrowFault();
        return others.ContainsKey(keyPath + "|" + valueName) ? RegistryValue.OtherKind
            : values.TryGetValue(keyPath + "|" + valueName, out var text) ? RegistryValue.Of(text) : RegistryValue.Absent;
    }

    public void Set(string keyPath, string valueName, string value)
    {
        others.Remove(keyPath + "|" + valueName);
        expanded.Remove(keyPath + "|" + valueName);
        values[keyPath + "|" + valueName] = value;
    }

    /// <summary>
    /// A value of another kind than a plain string (as Windows' REG_MULTI_SZ or REG_DWORD): <see cref="ReadString"/>
    /// reads it as null, as the Windows adapter does. <paramref name="data"/> stands for its content in <see cref="All"/>.
    /// </summary>
    public void SetOtherKind(string keyPath, string valueName, string data = "REG_MULTI_SZ: ~|WINXPSP3")
    {
        values.Remove(keyPath + "|" + valueName);
        expanded.Remove(keyPath + "|" + valueName);
        others[keyPath + "|" + valueName] = data;
    }

    /// <summary>
    /// A REG_EXPAND_SZ value, as the Windows adapter reads it (M11-N2): <see cref="ReadValue"/> says another kind, and
    /// <see cref="ReadString"/> gives its text with the variables expanded (Windows' GetValue expands by default).
    /// </summary>
    public void SetExpandString(string keyPath, string valueName, string raw, string expandedText)
    {
        values.Remove(keyPath + "|" + valueName);
        others[keyPath + "|" + valueName] = "REG_EXPAND_SZ: " + raw;
        expanded[keyPath + "|" + valueName] = expandedText;
    }

    public void WriteString(string keyPath, string valueName, string value)
    {
        ThrowFault();
        Set(keyPath, valueName, value);
    }

    public void DeleteValue(string keyPath, string valueName)
    {
        ThrowFault();
        values.Remove(keyPath + "|" + valueName);
        others.Remove(keyPath + "|" + valueName);
        expanded.Remove(keyPath + "|" + valueName);
    }

    private void ThrowFault()
    {
        if (Fault is not null)
        {
            throw Fault;
        }
    }

    /// <summary>Everything in the registry, for "nothing changed" checks; a value of another kind as "(other kind) " and its data.</summary>
    public IReadOnlyDictionary<string, string> All =>
        others.Count == 0 ? values : values.Concat(others.Select(o => KeyValuePair.Create(o.Key, "(other kind) " + o.Value))).ToDictionary(StringComparer.OrdinalIgnoreCase);
}

/// <summary>A console whose answer to escape codes the test sets; it counts each question and each restore.</summary>
public sealed class FakeConsoleEscapes : IConsoleEscapes
{
    /// <summary>What <see cref="Enable"/> answers.</summary>
    public bool Answer { get; set; } = true;

    /// <summary>How often the console was asked.</summary>
    public int Asked { get; private set; }

    /// <summary>How often the console's mode was put back.</summary>
    public int Restored { get; private set; }

    public bool Enable()
    {
        Asked++;
        return Answer;
    }

    public void Restore() => Restored++;
}

/// <summary>A process list that says what the test tells it to.</summary>
public sealed class FakeProcesses : IProcessInspector
{
    public HashSet<string> Running { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The process <see cref="Watch"/> hands out while the game runs; null: it cannot be held, as for another user's.</summary>
    public FakeWatchedProcess? Game { get; set; }

    /// <summary>Every process a caller took hold of, in order.</summary>
    public List<FakeWatchedProcess> Watched { get; } = [];

    public bool IsRunning(string processName) => Running.Contains(processName);

    public IWatchedProcess? Watch(string processName, string exePath)
    {
        if (!Running.Contains(processName) || Game is null)
        {
            return null;
        }

        Watched.Add(Game);
        return Game;
    }
}

/// <summary>A held process whose start, end and exit code the test sets.</summary>
public sealed class FakeWatchedProcess(int id, DateTimeOffset started) : IWatchedProcess
{
    public int Id { get; } = id;

    public DateTimeOffset Started { get; } = started;

    /// <summary>Set by the test when the process has ended.</summary>
    public ProcessEnd? Ended { get; set; }

    public bool Disposed { get; private set; }

    public ProcessEnd? Ending() => Ended;

    public void Dispose() => Disposed = true;
}

/// <summary>Relight's own process rights, as the test says: a token without elevation (UAC on, not elevated) unless told.</summary>
public sealed class FakeProcessToken : IProcessToken
{
    public TokenElevation Elevation { get; set; } = TokenElevation.Limited;
}

/// <summary>
/// Which folder a path is, on the pretend PC: <see cref="Links"/> maps a folder (a junction or link) to the folder it
/// leads to, and a path under it is followed through it. A path in <see cref="CannotTell"/> gets no answer; with
/// <see cref="Off"/> nothing does (as on a system that cannot tell). Every other path is its own final path.
/// </summary>
public sealed class FakeFolderIdentity : IFolderIdentity
{
    public Dictionary<string, string> Links { get; } = new(StringComparer.OrdinalIgnoreCase);

    public HashSet<string> CannotTell { get; } = new(StringComparer.OrdinalIgnoreCase);

    public bool Off { get; set; }

    /// <summary>The paths asked about, in order.</summary>
    public List<string> Asked { get; } = [];

    public string? FinalPath(string folder)
    {
        Asked.Add(folder);
        if (Off || CannotTell.Contains(folder.TrimEnd('/', '\\')))
        {
            return null;
        }

        var path = folder.TrimEnd('/', '\\');
        for (var hops = 0; hops < 8; hops++)
        {
            var link = Links.Keys
                .Where(l => path.Equals(l, StringComparison.OrdinalIgnoreCase)
                    || path.StartsWith(l + "/", StringComparison.OrdinalIgnoreCase)
                    || path.StartsWith(l + "\\", StringComparison.OrdinalIgnoreCase))
                .MaxBy(l => l.Length);
            if (link is null)
            {
                return path;
            }

            path = Links[link] + path[link.Length..];
        }

        return null; // a loop of links: cannot tell
    }
}

/// <summary>An environment with only the variables the test sets.</summary>
public sealed class FakeEnvironment(string dataFolder) : IEnvironment
{
    public Dictionary<string, string> Variables { get; } = new(StringComparer.OrdinalIgnoreCase);

    public bool IsWindows { get; set; } = true;

    public string DataFolder { get; } = dataFolder;

    /// <summary>How often a command claimed the data folder (only commands that change something may).</summary>
    public int Claims { get; private set; }

    public string? GetVariable(string name) => Variables.TryGetValue(name, out var value) ? value : null;

    public void ClaimDataFolder() => Claims++;
}

/// <summary>A profile that can be given the fingerprints of synthetic exes.</summary>
public sealed class FakeProfiles(GameProfile profile) : IGameProfileProvider
{
    public GameProfile Profile { get; } = profile;
}

/// <summary>A payload of synthetic files with real fingerprints.</summary>
public sealed class FakePayloadStore : IPayloadStore
{
    private readonly Dictionary<string, byte[]> files = new()
    {
        ["loader"] = FakeDll.RelightLoader(),
        ["k1dc"] = "a stand-in for the graphics fix"u8.ToArray(),
    };

    public bool Complete { get; set; } = true;

    public IReadOnlyList<PayloadItem> Items =>
    [
        new PayloadItem("k1dc", "K1 Modern Driver Compatibility", GameFiles.Fingerprint(files["k1dc"]), files["k1dc"].Length, "2.0.1", "MPL-2.0", "https://example.invalid/source"),
        .. Complete ? [new PayloadItem("loader", "Relight loader", GameFiles.Fingerprint(files["loader"]), files["loader"].Length, "4", "GPL-3.0-only", "built from source")] : Array.Empty<PayloadItem>(),
    ];

    public string Licences => "Licence texts would be here.\r\n";

    public byte[] Read(string id) => files[id];

    /// <summary>Swaps a payload file, as a newer Relight would bring a newer loader.</summary>
    public void Replace(string id, byte[] bytes) => files[id] = bytes;
}

/// <summary>A screen the test can describe. By default: a 1920x1200 laptop panel at 60 Hz.</summary>
public sealed class FakeDisplay : IDisplayModes
{
    public DisplayMode? Current { get; set; } = new(1920, 1200, 32, 60);

    public List<DisplayMode> Offered { get; } =
    [
        new(640, 480, 32, 60), new(800, 600, 32, 60), new(1024, 768, 32, 60), new(1280, 960, 32, 60), new(1280, 1024, 32, 60),
        new(1600, 1200, 32, 60), new(1920, 1080, 32, 60), new(1920, 1200, 32, 60),
    ];

    public IReadOnlyList<DisplayMode> Modes => Offered;

    /// <summary>Swaps the screen for another one: its modes and what it is running at.</summary>
    public void Connect(DisplayMode current, params DisplayMode[] others)
    {
        Offered.Clear();
        Offered.Add(new DisplayMode(640, 480, 32, 60));
        Offered.Add(new DisplayMode(800, 600, 32, 60));
        Offered.Add(new DisplayMode(1280, 960, 32, 60));
        Offered.Add(current);
        Offered.AddRange(others);
        Current = current;
    }
}

/// <summary>A lock the test can mark as taken.</summary>
public sealed class FakeLock : IInstanceLock
{
    public bool Busy { get; set; }

    /// <summary>Set to make taking the lock fail the way a broken data folder would.</summary>
    public Exception? Fault { get; set; }

    /// <summary>Called when the lock is let go: a test looks at the disk at that moment.</summary>
    public Action? OnRelease { get; set; }

    /// <summary>Called when the lock is taken, after the user's yes and before the plan is made again: a test changes the PC here.</summary>
    public Action? OnAcquire { get; set; }

    public IDisposable? TryAcquire(string folder)
    {
        if (Fault is not null)
        {
            throw Fault;
        }

        if (Busy)
        {
            return null;
        }

        OnAcquire?.Invoke();
        return new Held(this);
    }

    private sealed class Held(FakeLock owner) : IDisposable
    {
        public void Dispose() => owner.OnRelease?.Invoke();
    }
}

/// <summary>A pretend "start the game": remembers how it was asked, and lets a test say what the game then does.</summary>
public sealed class FakeLauncher : IGameLauncher
{
    public bool Available { get; set; } = true;

    /// <summary>Every start asked for: the folder and, when through Steam, Steam's number for the game.</summary>
    public List<(string GamePath, string? SteamAppId)> Started { get; } = [];

    /// <summary>Run when the game is started (for example: mark it as running, write the loader's log).</summary>
    public Action? OnStart { get; set; }

    /// <summary>Set to make starting fail the way Windows does when there is no handler for steam://.</summary>
    public Exception? Fault { get; set; }

    public void Start(string gamePath, string exeName, string? steamAppId)
    {
        if (Fault is not null)
        {
            throw Fault;
        }

        Started.Add((gamePath, steamAppId));
        OnStart?.Invoke();
    }
}

/// <summary>
/// A pretend Windows crash record. Like the real one it answers only about the game's exe and its loader (the records
/// stand for those), and it remembers what it was asked, so a test can see the filters a caller passes.
/// </summary>
public sealed class FakeCrashLog : ICrashLog
{
    public bool Available { get; set; } = true;

    public List<CrashRecord> Records { get; } = [];

    /// <summary>Every question asked: the exe, the loader and the oldest time.</summary>
    public List<(string Exe, string Loader, DateTimeOffset Since)> Asked { get; } = [];

    /// <summary>The program the records belong to.</summary>
    public string Exe { get; set; } = "swkotor.exe";

    /// <summary>The library whose refusals the records hold.</summary>
    public string Loader { get; set; } = "binkw32.dll";

    public IReadOnlyList<CrashRecord> Recent(string exeName, string loaderName, DateTimeOffset since)
    {
        Asked.Add((exeName, loaderName, since));
        return string.Equals(exeName, Exe, StringComparison.OrdinalIgnoreCase) && string.Equals(loaderName, Loader, StringComparison.OrdinalIgnoreCase)
            ? [.. Records.Where(r => r.When >= since).OrderByDescending(r => r.When)]
            : [];
    }
}

/// <summary>A clock that moves on a minute each time it is read: a run cut off and run again never shares a second with the first.</summary>
public sealed class SteppingClock : TimeProvider
{
    private readonly Lock gate = new();
    private DateTimeOffset now = new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow()
    {
        lock (gate)
        {
            now = now.AddMinutes(1);
            return now;
        }
    }
}

/// <summary>
/// A clock that stands still, in a time zone of its own (five and a half hours ahead of UTC unless told): what a test
/// expects of a date or a file name is then the same on every machine, and never the machine's own zone by accident.
/// </summary>
public sealed class FixedClock(DateTimeOffset now, TimeZoneInfo? zone = null) : TimeProvider
{
    /// <summary>A zone that is neither UTC nor where anyone builds this: UTC+05:30, no daylight saving.</summary>
    public static TimeZoneInfo HalfPastFive { get; } = TimeZoneInfo.CreateCustomTimeZone("Relight test +05:30", TimeSpan.FromMinutes(330), "Relight test +05:30", "Relight test +05:30");

    public override TimeZoneInfo LocalTimeZone { get; } = zone ?? HalfPastFive;

    public override DateTimeOffset GetUtcNow() => now;
}

/// <summary>The Core services wired to a fake PC, as the tool wires them to the real one.</summary>
public sealed class Rig
{
    public Rig(FakeGame game)
        : this(game, game.Files, game.Environment)
    {
    }

    /// <summary>The same wiring on another file system: used to run the engine against a real disk.</summary>
    public Rig(FakeGame game, IFileSystem files, IEnvironment environment)
        : this(game, files, environment, game.Registry)
    {
    }

    /// <summary>The same wiring on another file system and registry: used to put a faulty disk and registry in between.</summary>
    public Rig(FakeGame game, IFileSystem files, IEnvironment environment, IRegistryStore registry)
    {
        Files = files;
        Journals = new JournalStore(files, environment, game.Profiles, game.Folders);
        Reader = new StateReader(files, registry, Journals, game.Payload);
        Inspector = new GameInspector(files, registry, game.Processes, game.Profiles, new GameLocator(files, registry, environment, game.Profiles, game.Folders), Reader, game.Display, game.Token);
        Planner = new InstallPlanner(files, registry, game.Payload, Journals, Reader, game.Profiles);
        Engine = new ChangeEngine(files, registry, game.Payload, Journals, Reader, game.Profiles, game.Clock);
        Removal = new RemovalPlanner(files, Journals, Engine, game.Profiles);
    }

    /// <summary>The file system the services were wired to.</summary>
    public IFileSystem Files { get; }

    public RemovalPlanner Removal { get; }

    public JournalStore Journals { get; }

    public StateReader Reader { get; }

    public GameInspector Inspector { get; }

    public InstallPlanner Planner { get; }

    public ChangeEngine Engine { get; }

    /// <summary>Plans and applies an install with everything on.</summary>
    public ChangeResult Install(InstallOptions? options = null, string? gameDir = null) =>
        Engine.Install(Planner.Plan(Inspector.Inspect(gameDir), options ?? new InstallOptions(), "0.0.0-test"));

    /// <summary>
    /// An install as 1.0.0-rc.8 made it with '--ui-scale auto' (interface scaling, retired since 1.0.0-rc.9): widescreen,
    /// with the scaler's ui, uifonts and uirows in relight.cfg and no hud line, recorded as Relight's own file. For the
    /// tests of the dormant scaler code, and of an install over such an earlier one.
    /// </summary>
    public ChangeResult InstallWithRetiredScaling(InstallOptions? options = null)
    {
        var plan = Planner.Plan(Inspector.Inspect(null), options ?? new InstallOptions(Resolution: ResolutionChoice.Native), "0.0.0-test");
        var text = System.Text.Encoding.ASCII.GetString(plan.Content[GameFiles.Config]).Replace("hud=1\r\n", string.Empty, StringComparison.Ordinal).Replace("hud=0\r\n", string.Empty, StringComparison.Ordinal);
        var size = LoaderConfig.Parse(text).Wide ?? throw new InvalidOperationException("Interface scaling needs widescreen.");
        var at = text.IndexOf("height=", StringComparison.Ordinal);
        at = text.IndexOf('\n', at) + 1;
        var scale = size.Width switch { 1920 => 2, 3840 => 4, _ => throw new InvalidOperationException("1.0.0-rc.8 scaled at 1920-wide sizes and 3840x2160 only.") };
        var bytes = System.Text.Encoding.ASCII.GetBytes(text[..at] + $"ui={scale}\r\nuifonts=1\r\nuirows=1\r\n" + text[at..]);
        var journal = plan.Journal! with { Ops = [.. plan.Journal!.Ops.Select(o => o.Kind == OpKind.File && o.Target == GameFiles.Config ? o with { After = GameFiles.Fingerprint(bytes) } : o)] };
        return Engine.Install(plan with { Journal = journal, Content = new Dictionary<string, byte[]>(plan.Content) { [GameFiles.Config] = bytes } });
    }

    /// <summary>
    /// An install as 1.1.0-rc.1 made it with '--resolution native --ui-scale on' at 2560x1440 or 2560x1600 (interface
    /// scaling, removed in 1.1.0): the HUD pinned, then the scaler's ui=2, uifonts=1 and uirows=1 in relight.cfg,
    /// recorded as Relight's own file. For the tests of an install over such an earlier one.
    /// </summary>
    public ChangeResult InstallAsRc1()
    {
        var plan = Planner.Plan(Inspector.Inspect(null), new InstallOptions(Resolution: ResolutionChoice.Native, Hud: HudChoice.Pinned), "1.1.0-rc.1");
        var text = System.Text.Encoding.ASCII.GetString(plan.Content[GameFiles.Config]);
        if (LoaderConfig.Parse(text).Wide?.Width != 2560 || !text.Contains("hud=1\r\n", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("1.1.0-rc.1 scaled the interface at 2560x1440 and 2560x1600 (x2) with the HUD pinned only.");
        }

        var bytes = System.Text.Encoding.ASCII.GetBytes(text.Replace("hud=1\r\n", "hud=1\r\nui=2\r\nuifonts=1\r\nuirows=1\r\n", StringComparison.Ordinal));
        var journal = plan.Journal! with { Ops = [.. plan.Journal!.Ops.Select(o => o.Kind == OpKind.File && o.Target == GameFiles.Config ? o with { After = GameFiles.Fingerprint(bytes) } : o)] };
        return Engine.Install(plan with { Journal = journal, Content = new Dictionary<string, byte[]>(plan.Content) { [GameFiles.Config] = bytes } });
    }

    /// <summary>Uninstalls from the journal, keeping the game's logs as the command does without --purge.</summary>
    public ChangeResult Uninstall(bool restoreSettingsFile = false, string? gameDir = null) =>
        Engine.Remove(Journals.Read(Inspector.Inspect(gameDir).Location.Path!)!, restoreSettingsFile, keepLogs: true);
}
