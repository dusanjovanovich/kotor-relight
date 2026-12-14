using System.Text.RegularExpressions;

namespace Relight.TestKit;

/// <summary>
/// The words the loader can write to its log, read from its source (the text in the C files of native/loader) when a
/// test first asks. <see cref="LoaderLogBuilder"/> holds every line it writes against them, so a fixture cannot use a
/// wording the loader does not have; LoaderLogWordingTests holds the tool's reader against them.
/// </summary>
public static partial class LoaderWords
{
    private static readonly Lazy<(IReadOnlyList<string> All, IReadOnlyList<string> Logged)> Source = new(Read);

    /// <summary>Every text in the loader's source, with C's escapes resolved ("\r\n" is a carriage return and a line feed).</summary>
    public static IReadOnlyList<string> All => Source.Value.All;

    /// <summary>
    /// The texts the loader hands to log_text: those written inside a log_text(...) call, and the reasons of the
    /// "why" tables that are passed to it by index (interface.c).
    /// </summary>
    public static IReadOnlyList<string> Logged => Source.Value.Logged;

    /// <summary>True when the loader's source has this text inside one it logs.</summary>
    public static bool Logs(string text) => Logged.Any(l => l.Contains(text, StringComparison.Ordinal));

    /// <summary>
    /// What of a log line is not the loader's wording, or null when all of it is: the line's fixed pieces (what is
    /// left between its numbers, sizes, addresses, bytes and names) must each be part of a text in the loader's source.
    /// </summary>
    public static string? Unknown(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        foreach (var piece in Variable().Split(line))
        {
            if (piece.Trim().Length >= 2 && !Written(piece))
            {
                return piece;
            }
        }

        return null;
    }

    /// <summary>
    /// Pieces of lines the native lane has announced and this branch's loader does not write yet: for loader 10, the
    /// new last count of the Intel workaround's line (" declined="). Allowed in a built log until the source has it;
    /// LoaderLogWordingTests fails when both are true, so this list is emptied then.
    /// </summary>
    public static IReadOnlyList<string> Announced { get; } = [" declined="];

    /// <summary>
    /// True when the loader can write this piece of a line: it is part of one text, or it runs over several texts
    /// written one after the other (the end of one, whole ones, the start of the next), as "hud not pinned: " and its
    /// reason are, or a patch group's name and " not applied: ...".
    /// </summary>
    private static bool Written(string piece)
    {
        if (All.Any(text => text.Contains(piece, StringComparison.Ordinal)) || Announced.Contains(piece, StringComparer.Ordinal))
        {
            return true;
        }

        for (var cut = piece.Length - 1; cut > 0; cut--)
        {
            var head = piece[..cut];
            if (All.Any(text => text.TrimEnd('\r', '\n').EndsWith(head, StringComparison.Ordinal)) && Starts(piece[cut..]))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>True when a text starts with this, or this starts with a whole text and goes on with the start of another.</summary>
    private static bool Starts(string rest) =>
        All.Any(text => text.StartsWith(rest, StringComparison.Ordinal))
        || All.Any(text => text.Length > 0 && text.Length < rest.Length && rest.StartsWith(text, StringComparison.Ordinal) && Starts(rest[text.Length..]));

    // A size (1920x1200), an address (0x0A3F1C20), bytes in hex (8B 4E 04), a number (also negative), a layout's or a font's name.
    [GeneratedRegex(@"\b\d+x\d+\b|0x[0-9A-Fa-f]+|\b[0-9A-F]{2}(?: [0-9A-F]{2})+\b|-?\b\d+\b|\b(?:mipc|mainmenu|fnt_)\w+")]
    private static partial Regex Variable();

    [GeneratedRegex("\"((?:[^\"\\\\\\n]|\\\\.)*)\"")]
    private static partial Regex Literal();

    // The whole argument of a call, up to its closing bracket: a text may itself hold ");" ("... like free(); nothing ...").
    [GeneratedRegex("\\blog_text\\s*\\(((?:\"(?:[^\"\\\\]|\\\\.)*\"|[^;\"])*)\\);", RegexOptions.Singleline)]
    private static partial Regex LogCall();

    [GeneratedRegex(@"\bwhy\[\]\s*=\s*\{(.*?)\};", RegexOptions.Singleline)]
    private static partial Regex WhyTable();

    private static (IReadOnlyList<string> All, IReadOnlyList<string> Logged) Read()
    {
        var all = new List<string>();
        var logged = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(RepoPaths.Root, "native", "loader"), "*.c").Order(StringComparer.Ordinal))
        {
            var source = File.ReadAllText(file);
            all.AddRange(Literals(source));
            foreach (Match call in LogCall().Matches(source))
            {
                logged.AddRange(Literals(call.Groups[1].Value));
            }

            foreach (Match table in WhyTable().Matches(source))
            {
                logged.AddRange(Literals(table.Groups[1].Value));
            }
        }

        return (all, logged);
    }

    private static IEnumerable<string> Literals(string source) => Literal().Matches(source).Select(m => Regex.Unescape(m.Groups[1].Value));
}
