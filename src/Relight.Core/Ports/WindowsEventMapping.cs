using System.Globalization;


namespace Relight.Core.Ports;

/// <summary>
/// Turns what Windows' event logs hold into <see cref="CrashRecord"/>s. Kept apart from the reading (which runs on
/// Windows only, in Relight.Infrastructure.Windows) so that it can be tested anywhere.
/// </summary>
public static class WindowsEventMapping
{
    /// <summary>The graphics fix the loader loads: Windows may refuse it, unsigned, as it may refuse the loader.</summary>
    public const string GraphicsFix = "k1-modern-driver-compatibility.asi";

    /// <summary>
    /// Event 1000 of "Application Error": the program, its version and stamp, the faulting module, its version and
    /// stamp, the exception code, the offset, then (when there) the process number and the process's creation time
    /// as a FILETIME, both in hex. Null when it is about another program or too short. The code is written as
    /// Windows prints it, lower case without "0x" (c0000374), the form verify compares.
    /// </summary>
    public static CrashRecord? ApplicationError(IReadOnlyList<object?> values, DateTimeOffset when, string exeName)
    {
        if (values is null || values.Count <= 6 || !string.Equals(values[0] as string, exeName, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var code = values[6] switch
        {
            uint number => number.ToString("x8", CultureInfo.InvariantCulture),
            int number => unchecked((uint)number).ToString("x8", CultureInfo.InvariantCulture),
            string text => text.Trim().ToLowerInvariant() is var lower && lower.StartsWith("0x", StringComparison.Ordinal) ? lower[2..] : text.Trim().ToLowerInvariant(),
            _ => "?",
        };
        var created = values.Count > 9 ? Number(values[9]) : null;
        var module = Printable(values[3] as string);
        return new CrashRecord(when, false, module.Length == 0 ? "?" : module, Printable(code))
        {
            Offset = values.Count > 7 && values[7] is { } offset ? Printable(Convert.ToString(offset, CultureInfo.InvariantCulture)) : string.Empty,
            ProcessId = values.Count > 8 && Number(values[8]) is { } id and > 0 and <= int.MaxValue ? (int)id : null,
            // Below the end of year 9999 only: FromFileTime throws past it, and a throw here would end the reader's
            // whole scan, losing the older records (C# review 5).
            ProcessStarted = created is > 0 and < LastFileTime ? new DateTimeOffset(DateTime.FromFileTimeUtc((long)created.Value), TimeSpan.Zero) : null,
        };
    }

    /// <summary>The longest text taken from an event: a module name, an offset and a code are far shorter.</summary>
    private const int MaxText = 64;

    /// <summary>
    /// An event's text as Relight keeps and shows it: trimmed, printable ASCII only (anything else becomes '?': an
    /// escape character would otherwise reach the terminal, and the report), at most <see cref="MaxText"/> characters
    /// with "..." for the rest. Done once, here, so every later user is safe without remembering to be (F2).
    /// </summary>
    private static string Printable(string? text)
    {
        var printable = new string([.. (text ?? string.Empty).Trim().Select(c => c is >= ' ' and <= '~' ? c : '?')]).Trim();
        return printable.Length > MaxText ? printable[..MaxText] + "..." : printable;
    }

    /// <summary>The FILETIME of DateTime.MaxValue (the end of year 9999): no date lies at or past it.</summary>
    private const ulong LastFileTime = 2_650_467_743_999_999_999;

    /// <summary>A number as the event gives it: an integer, or text in hex ("0x1a2c") or decimal; null for anything else.</summary>
    private static ulong? Number(object? value) => value switch
    {
        uint n => n,
        int n when n >= 0 => (ulong)n,
        ulong n => n,
        long n when n >= 0 => (ulong)n,
        string text when text.Trim() is var t && t.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            && ulong.TryParse(t[2..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var hex) => hex,
        string text when ulong.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var plain) => plain,
        _ => null,
    };

    /// <summary>
    /// A code-integrity event (3033, 3077): "... (the program) attempted to load (a file) that did not meet the ...
    /// signing level requirements". A record only when the game tried to load Relight's loader or the graphics fix.
    /// </summary>
    public static CrashRecord? CodeIntegrity(string text, DateTimeOffset when, string exeName, string loaderName)
    {
        if (text is null || !text.Contains(Path.GetFileNameWithoutExtension(exeName), StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        foreach (var file in new[] { loaderName, GraphicsFix })
        {
            if (text.Contains(file, StringComparison.OrdinalIgnoreCase))
            {
                return new CrashRecord(when, true, file, string.Empty);
            }
        }

        return null;
    }
}
