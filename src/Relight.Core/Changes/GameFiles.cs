using System.Security.Cryptography;

namespace Relight.Core.Changes;

/// <summary>The names of everything Relight puts in the game folder. One place, so nothing is spelled twice.</summary>
public static class GameFiles
{
    /// <summary>The game's video library. After install this is Relight's loader.</summary>
    public const string Proxy = "binkw32.dll";

    /// <summary>The game's own video library, kept untouched under this name while Relight is installed.</summary>
    public const string Original = "relight_bink.dll";

    /// <summary>Relight's folder inside the game folder.</summary>
    public const string Folder = "relight";

    /// <summary>Synchro's graphics fix.</summary>
    public const string Fix = "relight/k1-modern-driver-compatibility.asi";

    /// <summary>The loader's settings.</summary>
    public const string Config = "relight/relight.cfg";

    /// <summary>Licence texts for the installed files.</summary>
    public const string Licences = "relight/LICENSES.txt";

    /// <summary>Written by the loader each time the game starts.</summary>
    public const string LoaderLog = "relight/relight.log";

    /// <summary>Written by the graphics fix each time the game starts.</summary>
    public const string FixLog = "logs/K1DriverCompat.log";

    /// <summary>
    /// The loader's log of an earlier start, kept when install resets the crash guard (the generation
    /// before it goes to <see cref="PreviousLog2"/>): the evidence of what went wrong must outlive the
    /// repair. The loader never reads it.
    /// </summary>
    public const string PreviousLog = "relight/relight.previous.log";

    /// <summary>
    /// The generation before <see cref="PreviousLog"/>: a second reset of the crash guard moves the first kept log
    /// here, so the log of a start that crashed survives the next reset too (M5f). The loader never reads it.
    /// </summary>
    public const string PreviousLog2 = "relight/relight.previous2.log";

    /// <summary>The export by which Relight recognises its own loader.</summary>
    public const string MarkerExport = "RelightLoader";

    /// <summary>
    /// The file that marks a folder named by RELIGHT_HOME as Relight's own, written on its first use (M5e A3). Such a
    /// folder must be empty, missing or marked: purge and tidy delete there. Purge removes the mark with the folder.
    /// </summary>
    public const string DataFolderMarker = "relight-data-folder.txt";

    /// <summary>The refusal when one of Relight's own folders is a junction or link: writes would land in another folder (M5e A3).</summary>
    public static string LinkRefusal(string folder) => $"{folder} is a junction or link to another folder. Relight writes and deletes only in folders of its own, so it stops here. Delete that link (deleting a junction removes only the link, not the folder it points to), then run this again.";

    /// <summary>Why a changing command refuses an elevated run, and what to do (M5e A1). Shared by the planners and doctor.</summary>
    public const string ElevatedAdvice = "Close this terminal and run Relight from a normal, not-as-administrator terminal. An elevated run keeps its record in another profile, where a later uninstall cannot find it.";

    /// <summary>The refusal of an elevated run.</summary>
    public const string ElevatedRefusal = "Relight is running as administrator (an elevated terminal), and changes nothing that way. " + ElevatedAdvice;

    /// <summary>What `run` without a new size says when elevated: starting the game changes nothing, so it is not refused (M5e audit L6).</summary>
    public const string ElevatedRunWarning = "Relight is running as administrator, so a game it starts directly runs as administrator too. Close this terminal and start the game from Steam or from a normal, not-as-administrator terminal.";

    /// <summary>The compatibility flag that stops Windows from scaling the game a second time.</summary>
    public const string DpiToken = "HIGHDPIAWARE";

    /// <summary>
    /// True for a word of the compatibility flags that is an old compatibility mode: an older Windows (WIN95 to
    /// WIN8RTM, VISTA*, NT4*, WINSRV*), 640x480, or reduced colour. Those break in-memory patching (M5e A2).
    /// </summary>
    public static bool IsCompatibilityMode(string word) =>
        word is not null && (ModePrefixes.Any(p => word.StartsWith(p, StringComparison.OrdinalIgnoreCase)) || ModeWords.Contains(word, StringComparer.OrdinalIgnoreCase));

    /// <summary>True for a compatibility mode that names a Windows version (WINXPSP3, VISTASP2, NT4SP5): two at once contradict each other.</summary>
    public static bool IsWindowsVersionMode(string word) =>
        word is not null && ModePrefixes.Any(p => word.StartsWith(p, StringComparison.OrdinalIgnoreCase));

    private static readonly string[] ModePrefixes = ["WIN", "VISTA", "NT4"];

    private static readonly string[] ModeWords = ["640X480", "256COLOR", "16BITCOLOR"];

    /// <summary>The registry key that holds per-user compatibility flags, by exe path.</summary>
    public const string LayersKey = @"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers";

    /// <summary>
    /// The per-user compatibility flags stored as another kind of registry value than the plain text Windows writes (a
    /// list, a number): what it is. Relight cannot tell what such a value says, so it never writes or deletes it (rule 1).
    /// </summary>
    public static string FlagsOfOtherKind(string exeName) =>
        $"Windows' compatibility settings for {exeName} are stored as another kind of registry value than the plain text Windows writes, so Relight cannot tell what they say.";

    /// <summary>The way out of <see cref="FlagsOfOtherKind"/>: the value is the player's to remove; Relight never does.</summary>
    public static string FlagsOfOtherKindAdvice(string exeName) =>
        $"Open the Registry Editor, go to HKEY_CURRENT_USER\\{LayersKey} and delete the value named after {exeName}'s full path (no administrator needed). Then set again any setting you want under right-click {exeName} > Properties > Compatibility, and run 'relight doctor'.";

    /// <summary>
    /// Files the loader and the graphics fix create when the game runs. Uninstall removes those
    /// that were not there before install.
    /// </summary>
    public static readonly IReadOnlyList<string> RuntimeFiles =
    [
        LoaderLog,
        PreviousLog,
        PreviousLog2,
        FixLog,
        "K1DriverCompat.ini",
        "K1DriverCompat.toml",
        "K1DriverCompat Troubleshooting.toml",
    ];

    /// <summary>The Windows functions whose first call from the game's own code the loader's start gate waits for.</summary>
    public static readonly IReadOnlyList<string> StartCalls = ["GetVersion", "GetVersionExA", "GetStartupInfoA", "GetCommandLineA"];

    /// <summary>Every file an install writes in the game folder. A journal may name no other.</summary>
    public static readonly IReadOnlyList<string> Installed = [Proxy, Original, Fix, Config, Licences];

    /// <summary>SHA-256 as upper-case hex.</summary>
    public static string Fingerprint(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    /// <summary>The loader's settings file for a choice of components and, for widescreen, a size.</summary>
    /// <param name="graphicsFix">Load the graphics fix.</param>
    /// <param name="crashFixes">Apply the crash guards.</param>
    /// <param name="wide">The widescreen size, or null.</param>
    /// <param name="ui">The interface (ADR 0019), written only with widescreen: 1 observes (ui=1); 2 or 3 enlarges it by
    /// that factor, text and row heights included (ui=N, uifonts=1, uirows=1; the caller passes the size's own
    /// <see cref="ScreenSize.InterfaceScale"/> and hud true); 0 writes nothing.</param>
    /// <param name="saveFix">The save fix: 0 off, 1 on, 2 observe (docs/adr/0016).</param>
    /// <param name="hud">The game's HUD, written only with widescreen: true pins it to the screen's edges (hud=1), false keeps
    /// the game's own layout (hud=0, so a later plain install keeps that choice), null writes no line.</param>
    public static string ConfigText(bool graphicsFix, bool crashFixes, ScreenSize? wide = null, int ui = 0, int saveFix = 0, bool? hud = null) =>
        $"enabled=1\r\nk1dc={(graphicsFix ? 1 : 0)}\r\nmemfix={(crashFixes ? 1 : 0)}\r\n"
        + (wide is null ? string.Empty : $"width={wide.Width}\r\nheight={wide.Height}\r\n")
        + (wide is null || hud is not { } pinned ? string.Empty : $"hud={(pinned ? 1 : 0)}\r\n")
        + (wide is null ? string.Empty : ui switch { 1 => "ui=1\r\n", 2 or 3 => $"ui={ui}\r\nuifonts=1\r\nuirows=1\r\n", _ => string.Empty })
        + (saveFix is 1 or 2 ? $"savefix={saveFix}\r\n" : string.Empty);
}

/// <summary>A screen size in pixels.</summary>
public sealed record ScreenSize(int Width, int Height)
{
    /// <summary>
    /// The widescreen sizes Relight will set; the loader has the same list (native/loader/cfg.c). The common 16:9
    /// and 16:10 sizes from 1600x900 to 3840x2160 (M5f added 1600x900, 1680x1050, 2560x1440 and 2560x1600).
    /// </summary>
    public static readonly IReadOnlyList<ScreenSize> Allowed = [new(1600, 900), new(1680, 1050), new(1920, 1080), new(1920, 1200), new(2560, 1440), new(2560, 1600), new(3840, 2160)];

    /// <summary>
    /// The sizes Relight sets that this screen offers, the one it is running at now last: the last is the first choice
    /// to name in advice (install's refusal of a size and doctor's screen check word it from here).
    /// </summary>
    public static IReadOnlyList<ScreenSize> OfferedBy(Games.DisplayInfo display)
    {
        ArgumentNullException.ThrowIfNull(display);
        return [.. Allowed.Where(s => display.Offers(s.Width, s.Height)).OrderBy(s => display.Current is { } now && now.Width == s.Width && now.Height == s.Height ? 1 : 0)];
    }

    /// <summary>True when this size is on the list.</summary>
    public bool IsAllowed => Allowed.Contains(this);

    /// <summary>
    /// The whole number the interface is enlarged by at this size (ADR 0019): 2 at 2560x1440 and 2560x1600, 3 at
    /// 3840x2160, so that the largest panels, the 800x600 main menu and HUD, fit enlarged. 0 for the other sizes:
    /// 1920x1200 waits for what observe mode shows of the main menu, and the smaller sizes are too small for 2.
    /// The loader's twin is rl_scale_for in native/loader/cfg.c.
    /// </summary>
    public int InterfaceScale => !IsAllowed ? 0 : Width switch { 3840 => 3, 2560 => 2, _ => 0 };

    /// <summary>Reads "1920x1200". Null for anything else.</summary>
    public static ScreenSize? Parse(string? text)
    {
        var parts = (text ?? string.Empty).Split('x', 'X');
        return parts.Length == 2
            && int.TryParse(parts[0], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var width)
            && int.TryParse(parts[1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var height)
            ? new ScreenSize(width, height)
            : null;
    }

    /// <inheritdoc />
    public override string ToString() => $"{Width}x{Height}";
}
