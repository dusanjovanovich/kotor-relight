using Spectre.Console;

namespace Relight.Cli.Terminal;

/// <summary>
/// The only place colours and symbols are defined. One blue carries the interface (headings, the
/// product name, plan numbers), in the manner of the game's cyan-blue panels without using any of
/// its art; amber is kept for warnings and red for failures, so those two never mean anything else.
/// </summary>
internal static class Theme
{
    public static readonly Color Primary = new(79, 195, 247);
    public static readonly Color Accent = new(79, 168, 245);
    public static readonly Color Ok = new(96, 165, 250);
    public static readonly Color Warn = new(242, 193, 78);
    public static readonly Color Fail = new(229, 72, 77);
    public static readonly Color Muted = new(138, 143, 152);

    /// <summary>The start screen's prompt sign: darker than <see cref="Muted"/>.</summary>
    public static readonly Color Dim = new(92, 99, 112);

    /// <summary>The emblem's ramp, dark to bright (- = + * # % @): four blues and the steps between them.</summary>
    public static readonly Color[] Emblem =
    [
        new(27, 53, 86), new(37, 81, 132), new(47, 109, 179), new(63, 138, 212), new(79, 168, 245), new(151, 205, 250), new(223, 243, 255),
    ];

    public static string Hex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    public static string Paint(Color color, string text) => $"[{Hex(color)}]{Markup.Escape(text)}[/]";

    public static string Bold(Color color, string text) => $"[bold {Hex(color)}]{Markup.Escape(text)}[/]";

    /// <summary>Bold in the terminal's own text colour.</summary>
    public static string Bold(string text) => $"[bold]{Markup.Escape(text)}[/]";
}

/// <summary>Symbols, with a plain-text set for pipes, files and terminals without colour.</summary>
internal sealed record Glyphs(string Pass, string Warn, string Fail, string Skip, string Bullet, string Rule, string Separator)
{
    public static readonly Glyphs Rich = new("✓", "!", "✗", "–", "›", "─", "·");

    public static readonly Glyphs Plain = new("[ok]", "[warn]", "[FAIL]", "[skip]", "-", "-", "-");
}
