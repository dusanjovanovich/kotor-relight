using System.Text;

namespace Relight.Core.Games;

/// <summary>
/// Changes single values in an ini file and leaves everything else exactly as it was: every other
/// line, the order, comments, blank lines and the file's own line endings. The file is handled as
/// bytes (one byte per character), so text in any old Windows code page survives untouched.
/// </summary>
public sealed class IniEditor
{
    private const string Bom = "\u00EF\u00BB\u00BF"; // a UTF-8 byte-order mark, seen as three single-byte characters
    private static readonly Encoding Bytes = Encoding.Latin1;
    private readonly List<string> lines;
    private readonly List<string> endings;
    private readonly string newline;
    private readonly string prefix;

    private IniEditor(List<string> lines, List<string> endings, string newline, string prefix)
    {
        this.lines = lines;
        this.endings = endings;
        this.newline = newline;
        this.prefix = prefix;
    }

    /// <summary>
    /// False for a file this editor must not touch: one saved as UTF-16 (a two-byte mark at the
    /// start) or holding zero bytes. Editing such a file as plain text would wreck it.
    /// </summary>
    public static bool IsPlainText(ReadOnlySpan<byte> file) =>
        !(file.Length >= 2 && ((file[0] == 0xFF && file[1] == 0xFE) || (file[0] == 0xFE && file[1] == 0xFF))) && !file.Contains((byte)0);

    /// <summary>Reads a file's bytes. Every line keeps its own line ending.</summary>
    public static IniEditor Parse(byte[] file)
    {
        var text = Bytes.GetString(file);
        var prefix = text.StartsWith(Bom, StringComparison.Ordinal) ? Bom : string.Empty;
        text = text[prefix.Length..];
        var newline = text.Contains("\r\n", StringComparison.Ordinal) || !text.Contains('\n', StringComparison.Ordinal) ? "\r\n" : "\n";
        var lines = new List<string>();
        var endings = new List<string>();
        var start = 0;
        while (start < text.Length)
        {
            var end = text.IndexOf('\n', start);
            if (end < 0)
            {
                lines.Add(text[start..]);
                endings.Add(string.Empty);
                break;
            }

            var crlf = end > start && text[end - 1] == '\r';
            lines.Add(text[start..(crlf ? end - 1 : end)]);
            endings.Add(crlf ? "\r\n" : "\n");
            start = end + 1;
        }

        return new IniEditor(lines, endings, newline, prefix);
    }

    /// <summary>The value of a key, or null. Names are matched without regard to case; the first match wins.</summary>
    public string? Get(string section, string key)
    {
        var index = Find(section, key, out _);
        return index < 0 ? null : lines[index][(lines[index].IndexOf('=', StringComparison.Ordinal) + 1)..].Trim();
    }

    /// <summary>Sets a key, adding the key (and the section) if needed. Returns false when nothing changed.</summary>
    public bool Set(string section, string key, string value)
    {
        var index = Find(section, key, out var sectionEnd);
        if (index >= 0)
        {
            if (Get(section, key) == value)
            {
                return false;
            }

            lines[index] = lines[index][..(lines[index].IndexOf('=', StringComparison.Ordinal) + 1)] + value;
            return true;
        }

        if (sectionEnd < 0)
        {
            if (lines.Count > 0 && lines[^1].Trim().Length > 0)
            {
                Insert(lines.Count, string.Empty);
            }

            Insert(lines.Count, $"[{section}]");
            sectionEnd = lines.Count;
        }

        Insert(sectionEnd, $"{key}={value}");
        return true;
    }

    /// <summary>Removes a key. Returns false when it was not there.</summary>
    public bool Remove(string section, string key)
    {
        var index = Find(section, key, out _);
        if (index < 0)
        {
            return false;
        }

        lines.RemoveAt(index);
        endings.RemoveAt(index);
        return true;
    }

    /// <summary>The file's bytes with the changes made.</summary>
    public byte[] ToBytes() => Bytes.GetBytes(prefix + string.Concat(lines.Select((line, i) => line + endings[i])));

    /// <summary>Adds a line, ended like the rest of the file. A last line without an ending gets one first.</summary>
    private void Insert(int index, string line)
    {
        if (index > 0 && endings[index - 1].Length == 0)
        {
            endings[index - 1] = newline;
        }

        lines.Insert(index, line);
        endings.Insert(index, newline);
    }

    /// <summary>Finds the line of a key. sectionEnd is where a new key of that section belongs (-1: no such section).</summary>
    private int Find(string section, string key, out int sectionEnd)
    {
        sectionEnd = -1;
        var inside = false;
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i].Trim();
            var close = line.IndexOf(']', StringComparison.Ordinal);
            if (line.Length > 1 && line[0] == '[' && close > 0)
            {
                if (inside)
                {
                    return -1; // the first section of that name has ended
                }

                // Anything after the closing bracket (a comment, say) is not part of the name.
                inside = string.Equals(line[1..close].Trim(), section, StringComparison.OrdinalIgnoreCase);
                if (inside)
                {
                    sectionEnd = i + 1;
                }

                continue;
            }

            if (!inside || line.Length == 0)
            {
                continue;
            }

            sectionEnd = i + 1; // after the last non-blank line of the section
            var equals = line.IndexOf('=', StringComparison.Ordinal);
            if (equals > 0 && line[0] != ';' && line[0] != '#' && string.Equals(line[..equals].Trim(), key, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }
}
