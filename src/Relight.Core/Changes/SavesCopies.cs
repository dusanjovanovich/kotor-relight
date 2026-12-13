using System.Globalization;

namespace Relight.Core.Changes;

/// <summary>
/// The names of the copies of the game's saves folder in a game's backups folder
/// (<see cref="JournalStore.BackupsFolder"/>): <c>incomplete-saves-(time)</c> while one is being made,
/// then <c>saves-(time)[-n][-suffix]</c>, where n is the next free number when the name is taken (H-C13)
/// and the suffix says why it was made (<see cref="BeforeSaveFix"/>). The one place these names are spelled.
/// </summary>
public static class SavesCopies
{
    /// <summary>The start of a finished copy's name.</summary>
    public const string Prefix = "saves-";

    /// <summary>The start of a copy's name while it is being made. Never offered as a backup.</summary>
    public const string UnfinishedPrefix = "incomplete-saves-";

    /// <summary>The suffix of the copy made when the save fix is switched on (rule 8b).</summary>
    public const string BeforeSaveFix = "before-save-fix";

    /// <summary>Every finished copy, for a folder search.</summary>
    public const string Pattern = Prefix + "*";

    /// <summary>Every copy made for the save fix, for a folder search.</summary>
    public const string BeforeSaveFixPattern = Prefix + "*-" + BeforeSaveFix;

    /// <summary>Every copy cut short, for a folder search.</summary>
    public const string UnfinishedPattern = UnfinishedPrefix + "*";

    private const string StampFormat = "yyyyMMdd-HHmmss";

    /// <summary>The time part of a copy's name.</summary>
    public static string Stamp(DateTimeOffset utc) => utc.ToString(StampFormat, CultureInfo.InvariantCulture);

    /// <summary>A finished copy's name: the first try (n = 1), or the nth when the earlier names are taken.</summary>
    /// <param name="suffix">Empty, or "-" and the reason (<see cref="BeforeSaveFix"/>).</param>
    public static string Name(string stamp, int n, string suffix) => n < 2 ? Prefix + stamp + suffix : $"{Prefix}{stamp}-{n}{suffix}";

    /// <summary>The name of a copy while it is being made.</summary>
    public static string UnfinishedName(string stamp) => UnfinishedPrefix + stamp;

    /// <summary>True for the name of a finished copy.</summary>
    public static bool IsCopy(string name) => name.StartsWith(Prefix, StringComparison.Ordinal);

    /// <summary>
    /// What orders copies' names as they were made: the time in the name, then n. Not the text, where "-10" and
    /// "-2" sort before "-before-save-fix" (final differential review F4). A name without a time comes first.
    /// </summary>
    public static (DateTime Made, int N) Order(string name) => (MadeAt(name) ?? DateTime.MinValue, Number(name));

    /// <summary>The n of a finished copy's name (1 when it has none, the first try).</summary>
    public static int Number(string name)
    {
        var at = Prefix.Length + StampFormat.Length;
        if (name.Length <= at + 1 || name[at] != '-')
        {
            return 1;
        }

        var end = name.IndexOf('-', at + 1);
        var digits = name.AsSpan(at + 1, (end < 0 ? name.Length : end) - at - 1);
        return int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 1;
    }

    /// <summary>When a finished copy was made, read from its name; null when the name holds no time.</summary>
    public static DateTime? MadeAt(string name) =>
        name.Length >= Prefix.Length + StampFormat.Length && DateTime.TryParseExact(name.AsSpan(Prefix.Length, StampFormat.Length), StampFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var made)
            ? made
            : null;
}
