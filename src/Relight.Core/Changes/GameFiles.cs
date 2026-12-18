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

    /// <summary>
    /// The loader's log of a start that died, copied aside by the next start before it writes its own log (loader 13
    /// writes it; M13 T3). The loader never reads it. Added before that loader so that every removal already knows it.
    /// </summary>
    public const string DiedLog = "relight/relight.died.log";

    /// <summary>
    /// The folder, in Relight's data for one game (games\&lt;id&gt;), where a removal and the crash guard's reset keep the
    /// loader's and the graphics fix's logs instead of deleting them (M13 LOG-KEEP): one folder per removal, named by its
    /// UTC time, the newest <see cref="KeptLogSets"/> kept.
    /// </summary>
    public const string KeptLogsFolder = "kept-logs";

    /// <summary>How many sets of kept logs stay in <see cref="KeptLogsFolder"/>; older ones are deleted when a new one is made.</summary>
    public const int KeptLogSets = 3;

    /// <summary>The most of one log that is kept (1 MiB): of a longer file, its end.</summary>
    public const int MaxKeptLogBytes = 1024 * 1024;

    /// <summary>
    /// The run-time files whose content is evidence of a game start: kept in <see cref="KeptLogsFolder"/> by a removal
    /// (not a purge) instead of being deleted. The graphics fix's settings files are not logs and are deleted as before.
    /// </summary>
    public static readonly IReadOnlyList<string> KeptLogs = [LoaderLog, PreviousLog, PreviousLog2, DiedLog, FixLog];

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
    /// Under a second name of the game folder (H-C36, a junction): the values of another kind that recorded changes name
    /// by another path than the exe's path in use now, as a sentence to add to <see cref="FlagsOfOtherKindAdvice"/>, whose
    /// "full path" would otherwise send the player to the value of the name in use. Empty when there is none.
    /// </summary>
    public static string FlagsNamedElsewhere(IEnumerable<string> valueNames, string exePath)
    {
        var elsewhere = valueNames.Where(n => !string.Equals(n, exePath, StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return elsewhere.Count == 0 ? string.Empty : $" The value meant is the one named {string.Join(" and the one named ", elsewhere)}: the game folder by the name it was set up through (a junction or a link), not the name used now, which 'relight doctor' looks at.";
    }

    /// <summary>
    /// Files the loader and the graphics fix create when the game runs. Uninstall removes those
    /// that were not there before install.
    /// </summary>
    public static readonly IReadOnlyList<string> RuntimeFiles =
    [
        LoaderLog,
        PreviousLog,
        PreviousLog2,
        DiedLog,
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
    /// <param name="saveFix">The save fix: 0 off, 1 on, 2 observe (docs/adr/0016).</param>
    /// <param name="hud">The game's HUD, written only with widescreen: true pins it to the screen's edges (hud=1), false keeps
    /// the game's own layout (hud=0, so a later plain install keeps that choice), null writes no line.</param>
    public static string ConfigText(bool graphicsFix, bool crashFixes, ScreenSize? wide = null, int saveFix = 0, bool? hud = null) =>
        $"enabled=1\r\nk1dc={(graphicsFix ? 1 : 0)}\r\nmemfix={(crashFixes ? 1 : 0)}\r\n"
        + (wide is null ? string.Empty : $"width={wide.Width}\r\nheight={wide.Height}\r\n")
        + (wide is null || hud is not { } pinned ? string.Empty : $"hud={(pinned ? 1 : 0)}\r\n")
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
