using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Relight.Core.Changes;

namespace Relight.TestKit;

/// <summary>
/// The loader's log (relight\relight.log) as a start of the game leaves it, written line for line as native/loader
/// writes it: the stand-in for "the game was started" on a simulated PC, where no loader runs.
/// </summary>
public static partial class LoaderLog
{
    /// <summary>The log format of the loader 1.0.0-rc.8 installed: the nul guard, and the interface scaler still at work.</summary>
    public const int Rc8 = 7;

    /// <summary>The log format of the loader 1.0.0-rc.9 installed: the HUD pinned, the scaler retired.</summary>
    public const int Rc9 = 8;

    /// <summary>What the graphics fix writes to logs\K1DriverCompat.log on a start that went well.</summary>
    public const string FixLog = "hooks installed=28/28 waited=0.3\ncapability ati_fragment_shader=accepted\n";

    private static readonly Lazy<int> FromSource = new(() =>
    {
        var header = File.ReadAllText(Path.Combine(RepoPaths.Root, "native", "loader", "loader.h"));
        var match = LoaderVersion().Match(header);
        return match.Success
            ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)
            : throw new InvalidOperationException("native/loader/loader.h does not define RELIGHT_LOADER_VERSION as a number.");
    });

    /// <summary>
    /// The log format of the loader this source tree builds (RELIGHT_LOADER_VERSION in native/loader/loader.h, the
    /// number the tool's payload carries too). Tests of "the game was started with this Relight" take it from here.
    /// </summary>
    public static int Current => FromSource.Value;

    [GeneratedRegex("#define RELIGHT_LOADER_VERSION \"(\\d+)\"")]
    private static partial Regex LoaderVersion();

    /// <summary>The log's first line: the format, the crash guard's count, and whether its interface step is switched off.</summary>
    public static string Header(int version, int strikes = 0, bool interfaceStepOff = false) =>
        string.Create(CultureInfo.InvariantCulture, $"relight-loader {version} strikes={strikes} ui={(interfaceStepOff ? "off" : "on")}\r\n");

    /// <summary>
    /// A start that went well and was closed in the ordinary way after a minute and a half. With a widescreen size, a
    /// loader from <see cref="Rc9"/> on pins the HUD (<paramref name="hud"/>) or says it is off; the <see cref="Rc8"/>
    /// loader enlarges the interface instead when <paramref name="scaler"/> is set (the size's whole number, 2 or 4).
    /// </summary>
    public static string Played(int version, ScreenSize? wide = null, bool hud = true, bool scaler = false, bool graphicsFix = true, int strikes = 0)
    {
        var log = new StringBuilder(Began(version, wide, graphicsFix, strikes));
        var pinned = false;
        if (version >= Rc9)
        {
            log.Append("ui off\r\n");
            if (wide is not null && hud)
            {
                log.Append("hud hooks in\r\nhud applied\r\n");
                pinned = true;
            }
            else if (wide is not null)
            {
                log.Append("hud off in relight.cfg\r\n");
            }
        }
        else if (scaler && wide is { InterfaceScale: > 0 })
        {
            log.Append(CultureInfo.InvariantCulture, $"applying ui\r\nui applied s={wide.InterfaceScale}\r\nuiwrap applied\r\nuifonts applied\r\nuirows applied 16/16\r\nuinames applied\r\n");
        }
        else
        {
            log.Append("ui off\r\n");
        }

        log.Append("gate released held=6 ms\r\ndone\r\n");
        if (pinned)
        {
            log.Append(HudPinned(wide!));
        }
        else if (version < Rc9 && scaler && wide is { InterfaceScale: > 0 })
        {
            log.Append("layout 0x0A001000 mainmenu16x12\r\npanel 0x0A001000 0,0,800,600 controls=14 left: not 640x480\r\nfont fnt_d16x16b scaled\r\npanel 0x0A002000 0,0,640,480 controls=37 scaled\r\n");
        }

        log.Append("healthy\r\n");
        if (graphicsFix && version >= Rc8)
        {
            // Loader 10 ends the counts with the lookups it declined.
            log.Append("k1dc nul guard handed=1 calls=67 terminated=67 passed=0 nomem=0 missing=0").Append(version >= 10 ? " declined=0\r\n" : "\r\n");
        }

        return log.Append("\r\nexit t=95000\r\n").ToString();
    }

    /// <summary>
    /// The lines a loader from <see cref="Rc9"/> on writes once the game shows its HUD at a widescreen size: the step
    /// the crash guard watches, the layout pinned, and one line for each of the first elements it moved.
    /// </summary>
    public static string HudPinned(ScreenSize wide, int moved = 67, int kept = 13)
    {
        ArgumentNullException.ThrowIfNull(wide);
        var right = wide.Width - 800;
        var down = wide.Height - 600;
        return string.Create(CultureInfo.InvariantCulture, $"applying hud\r\nhud pinned mipc28x6 800x600 to {wide}: moved={moved} kept={kept}\r\nhud control 700,4 -> {700 + right},4\r\nhud control 4,520 -> 4,{520 + down}\r\nhud control 560,520 -> {560 + right},{520 + down}\r\n");
    }

    /// <summary>
    /// A start that began changing the game and died: the log ends in the middle, with no "healthy" and no "exit"
    /// (the game was killed, or crashed hard). The crash guard counts it against the next start. With a widescreen
    /// size a loader from <see cref="Rc9"/> on had its HUD pinning ready, but the game never showed a HUD.
    /// </summary>
    public static string Died(int version, ScreenSize? wide = null, int strikes = 0) =>
        Began(version, wide, graphicsFix: true, strikes) + "ui off\r\n" + (version >= Rc9 && wide is not null ? "hud hooks in\r\nhud applied\r\n" : string.Empty) + "gate released held=6 ms\r\ndone\r\n";

    /// <summary>
    /// A start that died right after the HUD was pinned (loader <see cref="Rc9"/> on): the crash guard switches only
    /// the pinning off, and the next start's first line says ui=off.
    /// </summary>
    public static string DiedWithTheHudPinned(int version, ScreenSize wide) => Died(version, wide) + HudPinned(wide);

    /// <summary>The start after one that died: the crash guard keeps every change out for this one start.</summary>
    public static string SkippedOnce(int version) =>
        Header(version, strikes: 1) + "stopped: the last start did not finish; nothing is applied this time\r\ndone\r\n\r\nexit t=61000\r\n";

    /// <summary>The start after two in a row that died: the crash guard keeps Relight off until 'relight install' is run.</summary>
    public static string SwitchedOff(int version) =>
        Header(version, strikes: 2) + "stopped: two starts in a row did not finish; switched off until 'relight install' is run\r\ndone\r\n\r\nexit t=61000\r\n";

    private static string Began(int version, ScreenSize? wide, bool graphicsFix, int strikes)
    {
        var log = new StringBuilder(Header(version, strikes));
        log.Append(version >= 6 ? "applying t=31\r\n" : "applying\r\n");
        log.Append(graphicsFix ? "k1dc loaded\r\n" : "k1dc off in relight.cfg\r\n");
        if (graphicsFix && version >= Rc8)
        {
            log.Append("k1dc nul guard in\r\n");
        }

        log.Append("gate reached\r\nmemfix applied 4/4 waited=310 ms\r\nsavefix off\r\n");
        log.Append(wide is null ? "wide off\r\n" : string.Create(CultureInfo.InvariantCulture, $"wide applied {wide}\r\n"));
        return log.ToString();
    }
}
