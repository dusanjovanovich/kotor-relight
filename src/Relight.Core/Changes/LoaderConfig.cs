using System.Globalization;

namespace Relight.Core.Changes;

/// <summary>
/// The loader's settings file (relight\relight.cfg) as the loader itself understands it. This is
/// the C# twin of native/loader/cfg.c; the files in tests/contract/cfg are read by the tests of
/// both, so the two cannot drift apart unnoticed.
///
/// The file is settings, not a pinned file: the guide tells people to edit it to switch parts
/// off. What counts is what the loader will do with it.
/// </summary>
/// <param name="Enabled">The master switch.</param>
/// <param name="GraphicsFix">Load the graphics fix.</param>
/// <param name="CrashFixes">Apply the crash guards.</param>
/// <param name="Wide">The widescreen size in effect, or null.</param>
/// <param name="InterfaceScale">The interface scale the file asks for and the contract reads (2 or 4), or 0. Dormant: the loader
/// ignores it since interface scaling was retired (<see cref="GameFiles.InterfaceScalingRetired"/>).</param>
/// <param name="Ignored">What the file asks for and the loader will not do, in words.</param>
/// <param name="Unknown">Lines that are not settings the loader knows.</param>
public sealed record LoaderConfig(bool Enabled, bool GraphicsFix, bool CrashFixes, ScreenSize? Wide, int InterfaceScale, IReadOnlyList<string> Ignored, IReadOnlyList<string> Unknown)
{
    /// <summary>Text is enlarged with the interface (only ever with a scale in effect).</summary>
    public bool Fonts { get; init; }

    /// <summary>Row heights are enlarged with the interface (only ever with a scale in effect).</summary>
    public bool Rows { get; init; }

    /// <summary>The save fix: 0 off, 1 frees the forgotten buffer, 2 only observes (docs/adr/0016).</summary>
    public int SaveFix { get; init; }

    /// <summary>Pin the game's HUD to the screen's edges (hud=1, exactly "1"); the loader does so only with widescreen in.</summary>
    public bool Hud { get; init; }

    /// <summary>
    /// The settings the file gives a value for (a known key followed by '='), whatever the value. A setting it
    /// does not mention takes the loader's default; `install` repairs only those (finding H-C5).
    /// </summary>
    public IReadOnlySet<string> Present { get; init; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>The effective values in the form the contract files use (tests/contract/cfg/*.expect); hud is last (loader 8).</summary>
    public string Effective() => string.Create(CultureInfo.InvariantCulture, $"enabled={(Enabled ? 1 : 0)} k1dc={(GraphicsFix ? 1 : 0)} memfix={(CrashFixes ? 1 : 0)} width={Wide?.Width ?? 0} height={Wide?.Height ?? 0} ui={InterfaceScale} uifonts={(Fonts ? 1 : 0)} uirows={(Rows ? 1 : 0)} savefix={SaveFix} hud={(Hud ? 1 : 0)}");

    private static readonly string[] Switches = ["enabled", "k1dc", "memfix", "uifonts", "uirows", "hud"];
    private static readonly string[] Numbers = ["width", "height", "ui", "savefix"];

    /// <summary>How much of the file the loader reads.</summary>
    public const int MaxBytes = 4096;

    /// <summary>True when the file holds only settings the loader knows and will honour as written.</summary>
    public bool Sound => Ignored.Count == 0 && Unknown.Count == 0;

    /// <summary>What the loader will do, as the plan and status word it.</summary>
    public string Describe() =>
        !Enabled ? "switched off (enabled is not 1)"
        : $"graphics fix {(GraphicsFix ? "on" : "off")}, crash fixes {(CrashFixes ? "on" : "off")}, widescreen {Wide?.ToString() ?? "off"}{(Wide is null ? string.Empty : Hud ? ", HUD pinned to the screen edges" : ", HUD original layout")}{SaveFix switch { 1 => ", save fix ON", 2 => ", save fix observing", _ => string.Empty }}";

    /// <summary>
    /// A line of the file as the user is shown it: printable ASCII only (anything else, an escape character
    /// say, becomes '?'), at most 40 characters (M5e audit L3).
    /// </summary>
    private static string Shown(string line)
    {
        var printable = new string([.. line.Select(c => c is >= ' ' and <= '~' ? c : '?')]);
        return printable.Length > 40 ? printable[..40] + "..." : printable;
    }

    /// <summary>Reads the file's text the way the loader does: line by line, the last value of a key wins.</summary>
    public static LoaderConfig Parse(string text) => Parse(text, GameFiles.InterfaceScalingRetired);

    /// <summary>
    /// <see cref="Parse(string)"/> with the interface scaler's switch given: what is read is the same, only what is
    /// held against the file (<see cref="Ignored"/>) differs. For <see cref="StateReader"/>, and through it the tests
    /// of the dormant scaler code.
    /// </summary>
    internal static LoaderConfig Parse(string text, bool interfaceScalingRetired)
    {
        var on = new Dictionary<string, bool>(StringComparer.Ordinal);
        var number = new Dictionary<string, int>(StringComparer.Ordinal);
        var unknown = new List<string>();
        // The loader reads the first 4096 bytes and no more (RL_CFG_MAX in native/loader/rl.h), a
        // byte-order mark among them, and only then skips the mark: so cut first, then remove it.
        // The mark, whether the text was decoded as UTF-8 (one character for its three bytes) or
        // byte for byte (three characters, as StateReader reads the file).
        const string DecodedMark = "\uFEFF";
        const string ByteWiseMark = "\u00EF\u00BB\u00BF";
        if (text.StartsWith(DecodedMark, StringComparison.Ordinal))
        {
            text = text[1..];
            text = text.Length > MaxBytes - ByteWiseMark.Length ? text[..(MaxBytes - ByteWiseMark.Length)] : text;
        }
        else
        {
            text = text.Length > MaxBytes ? text[..MaxBytes] : text;
            text = text.StartsWith(ByteWiseMark, StringComparison.Ordinal) ? text[ByteWiseMark.Length..] : text;
        }

        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r', ' ', '\t');
            if (line.Length == 0)
            {
                continue;
            }

            var equals = line.IndexOf('=', StringComparison.Ordinal);
            if (equals < 0)
            {
                // The loader ignores a line without '='; so does this.
                if (!Switches.Contains(line, StringComparer.Ordinal) && !Numbers.Contains(line, StringComparer.Ordinal))
                {
                    unknown.Add(Shown(line));
                }

                continue;
            }

            var key = line[..equals];
            var value = line[(equals + 1)..];
            if (Switches.Contains(key, StringComparer.Ordinal))
            {
                on[key] = value == "1"; // exactly "1" is on; anything else is off
            }
            else if (Numbers.Contains(key, StringComparer.Ordinal))
            {
                // Up to five digits, as in the loader; anything else is no number.
                number[key] = value.Length is > 0 and <= 5 && value.All(char.IsAsciiDigit) ? int.Parse(value, CultureInfo.InvariantCulture) : 0;
            }
            else
            {
                unknown.Add(Shown(line));
            }
        }

        bool On(string key) => on.GetValueOrDefault(key);
        var ignored = new List<string>();
        var width = number.GetValueOrDefault("width");
        var height = number.GetValueOrDefault("height");
        ScreenSize? wide = new ScreenSize(width, height);
        if (!wide.IsAllowed)
        {
            if (width != 0 || height != 0)
            {
                ignored.Add($"width={width} and height={height} are not a size Relight sets: widescreen stays off");
            }

            wide = null;
        }

        var asked = number.GetValueOrDefault("ui");
        var scale = asked;
        var fits = scale == 0 || (wide is not null && scale == wide.InterfaceScale);
        if (asked != 0 && interfaceScalingRetired)
        {
            // Read as the contract reads it, but the loader does nothing with it since 1.0.0-rc.9 (ADR 0018). Not
            // "ignored": an rc.8 install wrote these keys itself, and a file that still has them is in order (the
            // loader logs "ui retired: ignored"; StateReader says that 'relight install' removes them). M5h review.
        }
        else if (!fits)
        {
            ignored.Add(wide is null ? $"ui={scale} needs a widescreen size: the interface keeps its original size" : wide.InterfaceScale == 0 ? $"ui={scale} does not go with {wide} (no interface scale fits that size): the interface keeps its original size" : $"ui={scale} does not go with {wide} (that size takes ui={wide.InterfaceScale}): the interface keeps its original size");
        }

        scale = fits ? scale : 0;
        if (!interfaceScalingRetired && scale == 0 && (On("uifonts") || On("uirows")))
        {
            ignored.Add("uifonts and uirows do nothing without ui");
        }

        var saveFix = number.GetValueOrDefault("savefix");
        if (saveFix is not (0 or 1 or 2))
        {
            ignored.Add($"savefix={saveFix} is not a mode (1 = on, 2 = observe): the save fix stays off");
            saveFix = 0;
        }

        var present = new HashSet<string>(on.Keys.Concat(number.Keys), StringComparer.Ordinal);
        return new LoaderConfig(On("enabled"), On("k1dc"), On("memfix"), wide, scale, ignored, unknown) { Fonts = scale != 0 && On("uifonts"), Rows = scale != 0 && On("uirows"), SaveFix = saveFix, Hud = On("hud"), Present = present };
    }
}
