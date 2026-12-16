using Spectre.Console;

namespace Relight.Cli.Terminal;

/// <summary>
/// A console to draw on plus the decisions already made about it: colour or plain, and which symbols.
/// Commands never talk to Spectre.Console directly; they call the renderers in this folder.
/// </summary>
internal sealed class Screen
{
    private const int DefaultWidth = 100;

    private Screen(IAnsiConsole console, bool rich)
    {
        Console = console;
        Rich = rich;
        Glyphs = rich ? Glyphs.Rich : Glyphs.Plain;
    }

    public IAnsiConsole Console { get; }

    /// <summary>True when colour and box-drawing characters are in use.</summary>
    public bool Rich { get; }

    public Glyphs Glyphs { get; }

    /// <summary>
    /// Colour is used only on a real terminal, and never when --no-color, NO_COLOR or TERM=dumb say otherwise, or the
    /// console cannot show escape codes (a Windows console with them off, M5c/X5): it is asked last, only then.
    /// </summary>
    public static Screen For(TextWriter writer, AppHost host, bool noColorOption)
    {
        var wanted = host.OutIsTerminal
            && !noColorOption
            && string.IsNullOrEmpty(host.Environment.GetVariable("NO_COLOR"))
            && !string.Equals(host.Environment.GetVariable("TERM"), "dumb", StringComparison.OrdinalIgnoreCase);
        // Spectre's own detection is not used: on Windows it also switches the console's line endings and never puts
        // either back. AnsiSupport.Yes writes escape codes without asking, so the console is asked here.
        var rich = host.ForceColor || (wanted && (host.Escapes?.Enable() ?? true));

        var console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Ansi = rich ? AnsiSupport.Yes : AnsiSupport.No,
            ColorSystem = rich ? ColorSystemSupport.TrueColor : ColorSystemSupport.NoColors,
            Interactive = InteractionSupport.No,
            Out = new AnsiConsoleOutput(writer),
        });
        console.Profile.Capabilities.Unicode = rich;
        if (host.Width is { } width)
        {
            console.Profile.Width = width;
        }
        else if (!host.OutIsTerminal)
        {
            console.Profile.Width = DefaultWidth;
        }

        return new Screen(console, rich);
    }

    public void Line(string markup = "") => Console.MarkupLine(markup);

    public void Heading(string text) => Console.MarkupLine(Rich ? Theme.Bold(Theme.Accent, text.ToUpperInvariant()) : Markup.Escape(text.ToUpperInvariant()));

    public string Muted(string text) => Rich ? Theme.Paint(Theme.Muted, text) : Markup.Escape(text);

    public string Strong(string text) => Rich ? Theme.Bold(Theme.Primary, text) : Markup.Escape(text);
}
