using Relight.Core.Changes;
using Relight.Core.Games;

namespace Relight.Core.Doctor;

/// <summary>Is this Windows, or a development simulation?</summary>
public sealed class PlatformCheck : IDoctorCheck
{
    public string Id => "platform";

    public string Title => "Windows";

    public bool NeedsGame => false;

    public CheckResult Run(GameState state) => state.Simulated
        ? new CheckResult(Id, Title, CheckStatus.Warn, "Not running on Windows: registry and process checks are simulated.", "Use this only for development. The game itself needs Windows 11.")
        : new CheckResult(Id, Title, CheckStatus.Pass, "Running on Windows.");
}

/// <summary>Is Relight run as a normal user? An elevated run is refused by the changing commands (M5e A1).</summary>
public sealed class ElevationCheck : IDoctorCheck
{
    public string Id => "not-elevated";

    public string Title => "Not run as administrator";

    public bool NeedsGame => false;

    public CheckResult Run(GameState state) => state.Elevated
        ? new CheckResult(Id, Title, CheckStatus.Fail, "Relight is running as administrator (an elevated terminal). install, uninstall, restore and run --resolution refuse to work that way.", GameFiles.ElevatedAdvice)
        : new CheckResult(Id, Title, CheckStatus.Pass, "Relight runs as a normal user.");
}

/// <summary>Is this copy of Relight whole: does it carry the loader it would install?</summary>
public sealed class ThisCopyCheck(Ports.IPayloadStore payload) : IDoctorCheck
{
    public string Id => "this-copy";

    public string Title => "This copy of Relight";

    public bool NeedsGame => false;

    public CheckResult Run(GameState state)
    {
        if (!payload.Complete)
        {
            return new CheckResult(Id, Title, CheckStatus.Fail, "A developer build, made without the loader. It cannot install anything.", "Use a release zip, or build the loader first (eng/native.ps1).");
        }

        try
        {
            foreach (var item in payload.Items)
            {
                _ = payload.Read(item.Id);
            }
        }
        catch (InvalidDataException e)
        {
            return new CheckResult(Id, Title, CheckStatus.Fail, e.Message, "Download Relight again and compare the zip with SHA256SUMS.txt.");
        }

        var loader = payload.Items.First(i => i.Id == "loader");
        return new CheckResult(Id, Title, CheckStatus.Pass, $"Whole. Loader {loader.Sha256[..8]}...{loader.Sha256[^8..]}, graphics fix {payload.Items.First(i => i.Id == "k1dc").Version}.");
    }
}

/// <summary>Was the game found?</summary>
public sealed class GameFoundCheck : IDoctorCheck
{
    public string Id => "game-found";

    public string Title => "Game folder";

    public bool NeedsGame => false;

    public CheckResult Run(GameState state) =>
        !state.Location.Found ? new CheckResult(Id, Title, CheckStatus.Fail, state.Location.Detail, "Install the game from Steam, or point at it with --game-dir.")
        // Two copies and none chosen: install, uninstall, restore and run all refuse, so doctor must not call the PC
        // good (it passed the first copy and ended "Everything looks good.": M6 end-to-end bug 2).
        : state.Location.Ambiguous ? new CheckResult(Id, Title, CheckStatus.Fail, state.Location.Detail, "Relight never guesses which copy to change: run the command again with --game-dir <folder> for the copy you mean.")
        : new CheckResult(Id, Title, CheckStatus.Pass, state.Location.Path!);
}

/// <summary>Is the exe one Relight knows, and is it Steam's?</summary>
public sealed class ExeBuildCheck : IDoctorCheck
{
    public string Id => "exe-build";

    public string Title => "Game exe";

    public bool NeedsGame => true;

    public CheckResult Run(GameState state) => state.Exe switch
    {
        { Kind: ExeKind.Known, Supported: true } exe => new CheckResult(Id, Title, CheckStatus.Pass, exe.Label),
        { Kind: ExeKind.Known } exe => new CheckResult(Id, Title, CheckStatus.Warn, exe.Label, "Relight targets Steam's own exe. Steam > Properties > Installed Files > Verify integrity puts it back."),
        { Kind: ExeKind.Unknown } => new CheckResult(Id, Title, CheckStatus.Fail, "The exe is not a build Relight knows (it may have been patched).", "Relight never changes a game it cannot identify. Steam's \"Verify integrity of game files\" restores the original."),
        _ => new CheckResult(Id, Title, CheckStatus.Fail, "The exe is missing.", "Steam's \"Verify integrity of game files\" restores it."),
    };
}

/// <summary>Is the game closed?</summary>
public sealed class GameNotRunningCheck : IDoctorCheck
{
    public string Id => "game-closed";

    public string Title => "Game is closed";

    public bool NeedsGame => true;

    public CheckResult Run(GameState state) => state.GameRunning
        ? new CheckResult(Id, Title, CheckStatus.Warn, "The game is running.", "Close it before installing or restoring anything.")
        : new CheckResult(Id, Title, CheckStatus.Pass, "The game is not running.");
}

/// <summary>Are there other mods that change the same things?</summary>
public sealed class ConflictsCheck : IDoctorCheck
{
    public string Id => "other-mods";

    public string Title => "Other mods";

    public bool NeedsGame => true;

    public CheckResult Run(GameState state)
    {
        var conflicts = state.Components.Where(c => c.Kind == SignatureKind.Conflict).ToList();
        if (conflicts.Count > 0)
        {
            return new CheckResult(Id, Title, CheckStatus.Fail, "Found: " + string.Join("; ", conflicts.Select(c => c.Name)) + ".", "Remove these first (use their own uninstall, or Steam's \"Verify integrity of game files\").");
        }

        var loaders = state.Components.Where(c => c.Kind == SignatureKind.Loader).ToList();
        return loaders.Count > 0
            ? new CheckResult(Id, Title, CheckStatus.Warn, "Found: " + string.Join("; ", loaders.Select(c => c.Name)) + ".", "These load other code into the game. They may overlap with Relight's fixes.")
            : new CheckResult(Id, Title, CheckStatus.Pass, "No conflicting mods found.");
    }
}

/// <summary>
/// What Windows keeps about the game's exe under AppCompatFlags\Layers: for this user (HKCU, in the snapshot) and
/// for all users (HKLM, read only). Shared by the compatibility-mode check, the Fault Tolerant Heap check and
/// the save fix's rules.
/// </summary>
public static class CompatibilityLayers
{
    /// <summary>The words Windows puts on the exe when its Fault Tolerant Heap has taken over (H-K1).</summary>
    public const string FaultTolerantHeap = "FaultTolerantHeap";

    /// <summary>The words of a compatibility-flags value that one of the tests accepts.</summary>
    public static List<string> Tokens(string? flags, Func<string, bool> wanted) =>
        [.. (flags ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(wanted)];

    /// <summary>The value for all users of this PC ("Change settings for all users" writes there), or null.</summary>
    public static string? ForAllUsers(Ports.IRegistryStore registry, Ports.IGameProfileProvider profiles, GameState state)
    {
        var exe = state.Location.Path is null ? null : System.IO.Path.Combine(state.Location.Path, profiles.Profile.ExeName).Replace('/', System.IO.Path.DirectorySeparatorChar);
        return exe is null ? null : registry.ReadMachineString(Changes.GameFiles.LayersKey, exe);
    }

    /// <summary>Where Windows' Fault Tolerant Heap is on for the game's exe: "for your user", "for all users of this PC", or none.</summary>
    public static IReadOnlyList<string> FaultTolerantHeapOn(Ports.IRegistryStore registry, Ports.IGameProfileProvider profiles, GameState state)
    {
        static bool Fth(string token) => token.Equals(FaultTolerantHeap, StringComparison.OrdinalIgnoreCase);
        var where = new List<string>();
        if (Tokens(state.CompatibilityFlags, Fth).Count > 0)
        {
            where.Add("for your user");
        }

        if (Tokens(ForAllUsers(registry, profiles, state), Fth).Count > 0)
        {
            where.Add("for all users of this PC");
        }

        return where;
    }
}

/// <summary>Is a Windows compatibility mode set on the exe? Those break in-memory patching.</summary>
public sealed class CompatibilityModeCheck(Ports.IRegistryStore registry, Ports.IGameProfileProvider profiles) : IDoctorCheck
{
    public string Id => "compat-mode";

    public string Title => "Windows compatibility mode";

    public bool NeedsGame => true;

    public CheckResult Run(GameState state)
    {
        static List<string> Modes(string? flags) => CompatibilityLayers.Tokens(flags, GameFiles.IsCompatibilityMode);

        // "Change settings for all users" in the same dialog writes to the machine-wide key.
        var forAll = Modes(CompatibilityLayers.ForAllUsers(registry, profiles, state));
        const string ForAllAdvice = "Turn it off: right-click swkotor.exe > Properties > Compatibility > Change settings for all users (this needs an administrator; Relight never changes machine-wide settings). Old-Windows, 640x480 and reduced-colour modes cause black screens with modern fixes.";
        var forAllText = "Set on the exe for all users of this PC: " + string.Join(", ", forAll) + ".";
        if (state.CompatibilityFlagsOfOtherKind)
        {
            // Rule 1: not read as "none". Install refuses until the value is plain text again or gone. A mode for all
            // users is still said beside it: the per-user value says nothing about the machine-wide one.
            return new CheckResult(
                Id,
                Title,
                CheckStatus.Warn,
                GameFiles.FlagsOfOtherKind(profiles.Profile.ExeName) + " 'relight install' refuses until they are." + (forAll.Count == 0 ? string.Empty : " " + forAllText),
                GameFiles.FlagsOfOtherKindAdvice(profiles.Profile.ExeName) + (forAll.Count == 0 ? string.Empty : " For the mode set for all users: " + ForAllAdvice));
        }

        if (forAll.Count > 0)
        {
            return new CheckResult(Id, Title, CheckStatus.Warn, forAllText, ForAllAdvice);
        }

        var modes = Modes(state.CompatibilityFlags);
        return modes.Count > 0
            ? new CheckResult(Id, Title, CheckStatus.Warn, "Set on the exe: " + string.Join(", ", modes) + ".", "'relight install' takes it off for you ('relight uninstall' puts it back), or turn it off yourself: right-click swkotor.exe > Properties > Compatibility. Old-Windows, 640x480 and reduced-colour modes cause black screens with modern fixes.")
            : new CheckResult(Id, Title, CheckStatus.Pass, "No old compatibility mode is set.");
    }
}

/// <summary>
/// Has Windows' Fault Tolerant Heap taken over the game's memory? Windows does that by itself after a program has
/// crashed a few times. It hides some memory faults instead of letting the program crash, which can hide the very
/// fault the save fix's observe run looks for (H-K1, docs/adr/0016).
/// </summary>
public sealed class FaultTolerantHeapCheck(Ports.IRegistryStore registry, Ports.IGameProfileProvider profiles) : IDoctorCheck
{
    public string Id => "fault-tolerant-heap";

    public string Title => "Fault Tolerant Heap";

    public bool NeedsGame => true;

    public CheckResult Run(GameState state)
    {
        var where = CompatibilityLayers.FaultTolerantHeapOn(registry, profiles, state);
        return where.Count == 0
            ? new CheckResult(Id, Title, CheckStatus.Pass, "Windows' Fault Tolerant Heap is not switched on for the game.")
            : new CheckResult(Id, Title, CheckStatus.Warn, $"Windows' Fault Tolerant Heap is switched on for {profiles.Profile.ExeName} ({string.Join(" and ", where)}). Windows does this by itself after the game has crashed a few times: it quietly works around some memory faults instead of letting the game crash.",
                "The game runs with it, but the save fix's observe run cannot be judged while it is on, so 'relight install --save-fix on' is refused. To clear it, run Rundll32.exe fthsvc.dll,FthSysprepSpecialize from an elevated command prompt (a terminal opened as administrator). This clears Windows' list for every program, so another program it was protecting may begin to crash again. Then start the game again. If 'relight doctor' still warns, open the Registry Editor and remove the word FaultTolerantHeap from the value named after " + profiles.Profile.ExeName + "'s full path, under HKEY_CURRENT_USER\\" + GameFiles.LayersKey + " (no administrator needed) or the same key under HKEY_LOCAL_MACHINE (as administrator); keep the value's other words.");
    }
}

/// <summary>Does the settings file exist yet?</summary>
public sealed class SettingsFileCheck : IDoctorCheck
{
    public string Id => "settings-file";

    public string Title => "Settings file";

    public bool NeedsGame => true;

    public CheckResult Run(GameState state) => state.IniExists
        ? new CheckResult(Id, Title, CheckStatus.Pass, "swkotor.ini exists.")
        : new CheckResult(Id, Title, CheckStatus.Warn, "swkotor.ini does not exist yet.", "Start the game once from Steam so it writes its settings.");
}

/// <summary>Is the game folder somewhere that is known to cause trouble?</summary>
public sealed class GamePathCheck : IDoctorCheck
{
    private const int LongPath = 180;

    public string Id => "game-path";

    public string Title => "Folder location";

    public bool NeedsGame => true;

    public CheckResult Run(GameState state)
    {
        var path = state.Location.Path!;
        if (path.Length > LongPath)
        {
            return new CheckResult(Id, Title, CheckStatus.Warn, $"The path is {path.Length} characters long.", "Old games and Windows limit paths to about 260 characters. A shorter Steam library path is safer.");
        }

        if (path.Any(c => c > 127))
        {
            return new CheckResult(Id, Title, CheckStatus.Warn, "The path contains characters outside plain ASCII.", "The game's engine handles such paths poorly. A Steam library in a plain-named folder is safer.");
        }

        return path.Contains("OneDrive", StringComparison.OrdinalIgnoreCase) || path.Contains("Documents", StringComparison.OrdinalIgnoreCase)
            ? new CheckResult(Id, Title, CheckStatus.Warn, "The game is inside a synced or protected folder.", "OneDrive sync and Windows \"Controlled folder access\" can block or undo changes there.")
            : new CheckResult(Id, Title, CheckStatus.Pass, "Nothing unusual about the folder.");
    }
}

/// <summary>Is binkw32.dll something Relight can work with?</summary>
public sealed class VideoLibraryCheck : IDoctorCheck
{
    public string Id => "video-library";

    public string Title => "Video library";

    public bool NeedsGame => true;

    public CheckResult Run(GameState state) => state.Bink.Kind switch
    {
        BinkKind.Original => new CheckResult(Id, Title, CheckStatus.Pass, "binkw32.dll is the game's own."),
        BinkKind.RelightProxy => new CheckResult(Id, Title, CheckStatus.Pass, "binkw32.dll is Relight's loader."),
        BinkKind.ForeignProxy => new CheckResult(Id, Title, CheckStatus.Fail, "binkw32.dll has been replaced by another mod's loader.", "Remove that mod first, or use Steam's \"Verify integrity of game files\"."),
        // Its own code, but not the game's export table (M5c/X3). With an exe that is not Steam's build the library may
        // simply be that edition's: a warning there, as the exe's own row is.
        BinkKind.Other => new CheckResult(Id, Title, state.Exe.Supported ? CheckStatus.Fail : CheckStatus.Warn,
            "binkw32.dll is not the game's own video library: its export table is not the Steam game's (another mod's file, another version of the library, or some other DLL under that name)." + (state.Exe.Supported ? string.Empty : " With another edition of the game that can be normal."),
            "If a mod put it there, remove that mod; Steam's \"Verify integrity of game files\" puts the game's own file back. 'relight status --json' lists what it exports."),
        BinkKind.Missing => new CheckResult(Id, Title, CheckStatus.Fail, "binkw32.dll is missing; the game will not start.", "Run 'relight uninstall' if Relight is installed; otherwise Steam's \"Verify integrity of game files\" restores it."),
        _ => new CheckResult(Id, Title, CheckStatus.Fail, "binkw32.dll is not a 32-bit Windows library.", "Steam's \"Verify integrity of game files\" restores it."),
    };
}

/// <summary>Is Relight installed, and is the install whole?</summary>
public sealed class RelightInstallCheck : IDoctorCheck
{
    public string Id => "relight";

    public string Title => "Relight";

    public bool NeedsGame => true;

    public CheckResult Run(GameState state)
    {
        var info = state.Relight;
        var detail = info.Problems.Count > 0 ? info.Summary + " " + string.Join(" ", info.Problems) : info.Summary;
        return info.Status switch
        {
            RelightStatus.NotInstalled or RelightStatus.Installed => new CheckResult(Id, Title, CheckStatus.Pass, detail),
            RelightStatus.RevertedBySteam => new CheckResult(Id, Title, CheckStatus.Warn, detail, "Run 'relight install' to put the loader back, or 'relight uninstall' to remove the rest."),
            RelightStatus.Interrupted => new CheckResult(Id, Title, CheckStatus.Warn, detail, "Run 'relight install' to finish it, or 'relight uninstall' to undo it."),
            RelightStatus.Orphaned => new CheckResult(Id, Title, CheckStatus.Warn, detail, "Run 'relight uninstall' to remove the files, then install again."),
            // A record that cannot be used: install and restore both refuse there, so the advice is verify's (M6 end-to-end bug 3).
            _ when info.Summary == StateReader.RecordByNewer => new CheckResult(Id, Title, CheckStatus.Fail, detail, StateReader.RecordByNewerAdvice),
            _ when info.Summary == StateReader.RecordUnreadable => new CheckResult(Id, Title, CheckStatus.Fail, detail, StateReader.RecordUnreadableAdvice),
            _ => new CheckResult(Id, Title, CheckStatus.Fail, detail, "Run 'relight install' to repair it, or 'relight restore' to put the game back as it was."),
        };
    }
}

/// <summary>What did the loader report the last time the game started?</summary>
public sealed class LastRunCheck : IDoctorCheck
{
    public string Id => "last-run";

    public string Title => "Last game start";

    public bool NeedsGame => true;

    public CheckResult Run(GameState state) => LastRun.Check(state);
}

/// <summary>Can the screen show what the game's settings ask for?</summary>
public sealed class ScreenCheck : IDoctorCheck
{
    public string Id => "screen";

    public string Title => "Screen";

    public bool NeedsGame => true;

    public CheckResult Run(GameState state)
    {
        if (state.Display.Modes.Count == 0)
        {
            return new CheckResult(Id, Title, CheckStatus.Skip, "The screen's modes cannot be read here.");
        }

        string? Setting(string key) => state.Settings.FirstOrDefault(s => s.Key == key)?.Value;
        var size = ScreenSize.Parse($"{Setting("Width")}x{Setting("Height")}");
        if (size is null)
        {
            return new CheckResult(Id, Title, CheckStatus.Skip, "No size is set in the game's settings yet.");
        }

        // Advice names a command that works in the state found: with a record that cannot be used, install refuses,
        // so the way out of that comes first, as the Relight row gives it (M6/TL-SCREEN).
        var record = state.Relight.Summary;
        string Install(string run) => record switch
        {
            StateReader.RecordByNewer => StateReader.RecordByNewerAdvice,
            StateReader.RecordUnreadable => "Run 'relight uninstall --forget-record' first (install refuses while Relight's record cannot be read), then run" + run[3..],
            _ => run,
        };
        var unknown = record is StateReader.RecordByNewer or StateReader.RecordUnreadable;

        // Advice may only name a size Relight would really set: one of its own that this screen offers.
        var settable = ScreenSize.OfferedBy(state.Display); // the size in use now comes last = first choice
        var widen = settable.Count == 0
            ? "This screen offers none of the sizes Relight sets (" + string.Join(", ", ScreenSize.Allowed) + "); pick a size it offers in the game's options."
            : Install($"Run 'relight install --resolution {settable[^1]}'" + (settable.Count > 1 ? $" (this screen also offers {string.Join(", ", settable.Take(settable.Count - 1))})." : "."));
        var wideSetUp = state.Relight.Wide == size.ToString();
        if (!state.Display.Offers(size.Width, size.Height))
        {
            return new CheckResult(Id, Title, CheckStatus.Warn, $"The game is set to {size}, which this screen does not offer. It will fall back to a small 4:3 size.", wideSetUp
                ? "Connect the screen it was set up for, or set a size for this one. " + widen
                : "Pick a size this screen offers in the game's options. " + widen);
        }

        var fourByThree = size.Width * 3 == size.Height * 4 || size is { Width: 1280, Height: 1024 };
        if (!fourByThree && !wideSetUp)
        {
            return new CheckResult(Id, Title, CheckStatus.Warn, $"The game is set to {size}, which it only accepts with Relight's widescreen switched on. " + (unknown ? "Whether it is on cannot be told without Relight's record of this install." : "It will fall back to a small 4:3 size."), size.IsAllowed ? Install($"Run 'relight install --resolution {size}' if that is the size you want.") : $"{size} is not a size Relight sets. " + widen);
        }

        var rates = state.Display.RatesFor(size.Width, size.Height);
        if (int.TryParse(Setting("RefreshRate"), out var rate) && !rates.Contains(rate))
        {
            return new CheckResult(Id, Title, CheckStatus.Warn, $"The game is set to {size} at {rate} Hz; this screen offers that size at {string.Join(", ", rates)} Hz. It will fall back to a small 4:3 size.", Install("Run 'relight install' to set a refresh rate the screen offers."));
        }

        return state.Display.Offers(640, 480)
            ? new CheckResult(Id, Title, CheckStatus.Pass, $"{size} is offered by this screen.")
            : new CheckResult(Id, Title, CheckStatus.Warn, $"{size} is offered, but this screen does not offer 640x480, which the game switches to for its movies. Without it the movies may not show, and the game can crash when one starts.",
                "Give the screen a 640x480 mode: in the graphics driver's settings, let the graphics card do the scaling (Intel Graphics Command Center: Display, Scale; NVIDIA Control Panel: Adjust desktop size and position, Perform scaling on GPU; AMD Software: Display, GPU Scaling), or add 640x480 as a custom resolution there. Then run 'relight doctor' again.");
    }
}

/// <summary>
/// Is the graphics fix safe on this graphics card? On Intel Arc graphics, Intel's current OpenGL driver read past the
/// graphics fix's shader programs and crashed a few seconds after start (M5f; docs/known-issues.md). Since loader 7
/// (1.0.0-rc.8, M5g) Relight hands the driver NUL-terminated copies (the nul guard), which worked on the maintainer's Arc PC
/// (rc.8 test), so since 1.0.0-rc.9 the fix is on by default there too. With the fix on: a pass once the last start
/// shows the guard at work (in, programs handed over terminated, none passed on unterminated, a good end); a pass with
/// a mild note before that; a warning only when the guard was not in or a start died. Shared by doctor and verify
/// (verify shows it only as a warning).
/// </summary>
public sealed class GraphicsCardCheck(Ports.IRegistryStore registry) : IDoctorCheck
{
    public const string CheckId = "graphics-card";

    public const string CheckTitle = "Graphics card";

    public string Id => CheckId;

    public string Title => CheckTitle;

    public bool NeedsGame => true;

    public CheckResult Run(GameState state) => Check(registry, state);

    /// <summary>The check itself, for verify too.</summary>
    public static CheckResult Check(Ports.IRegistryStore registry, GameState state)
    {
        var adapters = GraphicsAdapters.Read(registry);
        if (adapters.Count == 0)
        {
            return new CheckResult(CheckId, CheckTitle, CheckStatus.Skip, "The graphics adapters cannot be read here.");
        }

        var arc = adapters.FirstOrDefault(a => a.IsIntelArc);
        var other = adapters.FirstOrDefault(a => a.IsAmdOrNvidia);
        if (arc is not null && other is not null)
        {
            return new CheckResult(CheckId, CheckTitle, CheckStatus.Pass, $"{other.Name}, with Intel Arc graphics ({arc.Name}) beside it: the graphics fix is meant for {other.Name}. Should the game run on the Intel Arc, Relight works around Intel's OpenGL driver bug (it worked on a real Arc PC); if it still closes a few seconds after start, switch the fix off ('relight install --graphics-fix off').");
        }

        if (arc is null)
        {
            return new CheckResult(CheckId, CheckTitle, CheckStatus.Pass, string.Join(", ", adapters.Select(a => a.Name).Distinct()) + ": nothing known against the graphics fix.");
        }

        if (!state.RelightInstalled)
        {
            return new CheckResult(CheckId, CheckTitle, CheckStatus.Pass, $"Intel Arc graphics ({arc.Name}): the graphics fix goes on with Relight's workaround for Intel's OpenGL driver (worked on a real Arc PC).");
        }

        if (!state.Relight.GraphicsFix)
        {
            return new CheckResult(CheckId, CheckTitle, CheckStatus.Pass, $"Intel Arc graphics ({arc.Name}) with the graphics fix off. '--graphics-fix auto' switches it on with Relight's workaround (worked on a real Arc PC).");
        }

        var run = state.Relight.LastRun;
        // Only a start that was still running after half a minute ("healthy") proves it: the game's C runtime turns a
        // crash into an orderly close, which the crash guard only calls a death in the first ten seconds. And every
        // program must have gone over terminated (M5g review), with no lookup declined (loader 10 counts those).
        if (run.NulGuard is { In: true, Terminated: > 0, NoMem: 0, Missing: 0, Declined: 0 } guard && run.Lines.Contains("healthy") && !run.DiedAfterApplying())
        {
            return new CheckResult(CheckId, CheckTitle, CheckStatus.Pass, $"Intel Arc graphics ({arc.Name}) with the graphics fix on: Relight's workaround for Intel's OpenGL driver was in at the last start ({guard.Terminated} program(s) handed over terminated) and the game ran on normally.");
        }

        // Not yet seen at work is no warning: the workaround worked on a real Arc PC. Only a guard that was not in, or a
        // start that died, is.
        var notIn = run.NulGuard is { In: false } ? $" At the last start the workaround was not in: {run.NulGuard.Problem ?? "no reason given"}." : null;
        var died = run.DiedAfterApplying() && !state.GameRunning;
        if (notIn is null && !died)
        {
            return new CheckResult(CheckId, CheckTitle, CheckStatus.Pass, $"Intel Arc graphics ({arc.Name}) with the graphics fix on, with Relight's workaround for Intel's OpenGL driver (it worked on a real Arc PC). The last start does not show it at work yet: play past the first half minute, then run 'relight doctor' again.");
        }

        return new CheckResult(CheckId, CheckTitle, CheckStatus.Warn, $"Intel Arc graphics ({arc.Name}) with the graphics fix on, with Relight's workaround for Intel's OpenGL driver.{notIn ?? " The last start did not finish."}",
            "If the game closes within seconds of starting, 'relight install --graphics-fix off' switches the fix off on this PC; the game then runs with its own, plainer drawing. 'relight report' collects the logs.");
    }
}
