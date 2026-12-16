using System.Globalization;
using System.Text.RegularExpressions;
using Relight.Core.Changes;

namespace Relight.TestKit;

/// <summary>
/// The loader's log (relight\relight.log) as an everyday start of the game leaves it: the stand-in for "the game was
/// started" on a simulated PC, where no loader runs. Every line comes from <see cref="LoaderLogBuilder"/>, the one
/// place that writes the loader's wording; this class only names the starts the end-to-end tests keep needing.
/// </summary>
public static partial class LoaderLog
{
    /// <summary>The log format of the loader 1.0.0-rc.8 installed: the nul guard, and the interface scaler still at work.</summary>
    public const int Rc8 = 7;

    /// <summary>The log format of the loader 1.0.0-rc.9 installed: the HUD pinned, the scaler retired.</summary>
    public const int Rc9 = 8;

    /// <summary>What the graphics fix writes to logs\K1DriverCompat.log on a start that went well.</summary>
    public const string FixLog = LoaderLogBuilder.FixLog;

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
    public static string Header(int version, int strikes = 0, bool interfaceStepOff = false) => Start(version, null, strikes, interfaceStepOff).FirstLine() + "\r\n";

    /// <summary>
    /// The start of a log: this loader, with widescreen at this size or without, the HUD pinning asked for (loader
    /// <see cref="Rc9"/> on, with widescreen). The builder to go on from, for a start none of the methods here names.
    /// </summary>
    public static LoaderLogBuilder Start(int version, ScreenSize? wide = null, int strikes = 0, bool interfaceStepOff = false)
    {
        var log = LoaderLogBuilder.For(version).Strikes(strikes);
        log = interfaceStepOff ? log.GuardKeepsHudOff() : log;
        return wide is null ? log : log.Wide(wide.ToString());
    }

    /// <summary>
    /// A start that went well and was closed in the ordinary way after a minute and a half. With a widescreen size, a
    /// loader from <see cref="Rc9"/> on pins the HUD (<paramref name="hud"/>) or says it is off; the <see cref="Rc8"/>
    /// loader enlarges the interface instead when <paramref name="scaler"/> is set (the size's whole number, 2 or 4).
    /// </summary>
    public static string Played(int version, ScreenSize? wide = null, bool hud = true, bool scaler = false, bool graphicsFix = true, int strikes = 0)
    {
        var log = Start(version, wide, strikes);
        log = graphicsFix ? log : log.GraphicsFixOff();
        if (version >= Rc9 && wide is not null)
        {
            log = hud ? log.HudPinned(Moved, Kept) : log.HudOff();
        }
        else if (scaler && wide?.Width is 1920 or 3840)
        {
            log = log.Scaler(wide.Width == 3840 ? 4 : 2).ScalerPanels();   // the factors of loader 7 and older
        }

        log = log.Healthy();
        return (graphicsFix && version >= Rc8 ? log.NulGuardCounts(1, 67, 67) : log).Exit(95000);
    }

    /// <summary>The elements the everyday HUD here has: moved to an edge, and left where they were.</summary>
    public const int Moved = 67;

    /// <inheritdoc cref="Moved"/>
    public const int Kept = 13;

    /// <summary>
    /// A start that began changing the game and died: the log ends in the middle, with no "healthy" and no "exit"
    /// (the game was killed, or crashed hard). The crash guard counts it against the next start. With a widescreen
    /// size a loader from <see cref="Rc9"/> on had its HUD pinning ready, but the game never showed a HUD.
    /// </summary>
    public static string Died(int version, ScreenSize? wide = null, int strikes = 0) => Start(version, wide, strikes);

    /// <summary>
    /// A start that died right after the HUD was pinned (loader <see cref="Rc9"/> on): the crash guard switches only
    /// the pinning off, and the next start's first line says ui=off.
    /// </summary>
    public static string DiedWithTheHudPinned(int version, ScreenSize wide) => Start(version, wide).HudPinned(Moved, Kept, held: false);

    /// <summary>The start after one that died: the crash guard keeps every change out for this one start.</summary>
    public static string SkippedOnce(int version) => Start(version, strikes: 1).SkippedByGuard().Exit(61000);

    /// <summary>The start after two in a row that died: the crash guard keeps Relight off until 'relight install' is run.</summary>
    public static string SwitchedOff(int version) => Start(version, strikes: 2).SkippedByGuard().Exit(61000);
}
