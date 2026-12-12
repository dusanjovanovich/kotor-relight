using Spectre.Console;

namespace Relight.Cli.Terminal;

/// <summary>
/// The only place colours and symbols are defined. The palette nods to the game's own interface
/// (cyan-blue panels, gold highlights) without using any of its art.
/// </summary>
internal static class Theme
{
    public static readonly Color Primary = new(79, 195, 247);
    public static readonly Color Accent = new(242, 193, 78);
    public static readonly Color Ok = new(96, 165, 250);
    public static readonly Color Warn = new(242, 193, 78);
    public static readonly Color Fail = new(229, 72, 77);
    public static readonly Color Muted = new(138, 143, 152);

    public static string Hex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    public static string Paint(Color color, string text) => $"[{Hex(color)}]{Markup.Escape(text)}[/]";

    public static string Bold(Color color, string text) => $"[bold {Hex(color)}]{Markup.Escape(text)}[/]";
}

/// <summary>Symbols, with a plain-text set for pipes, files and terminals without colour.</summary>
internal sealed record Glyphs(string Pass, string Warn, string Fail, string Skip, string Bullet, string Rule)
{
    public static readonly Glyphs Rich = new("✓", "!", "✗", "–", "›", "─");

    public static readonly Glyphs Plain = new("[ok]", "[warn]", "[FAIL]", "[skip]", "-", "-");
}
