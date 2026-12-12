using System.Text;

namespace Relight.Core.Games;

/// <summary>
/// Changes single values in an ini file and leaves everything else exactly as it was: every other
/// line, the order, comments, blank lines and the file's own line endings. The file is handled as
/// bytes (one byte per character), so text in any old Windows code page survives untouched.
/// </summary>
public sealed class IniEditor
{
    private static readonly Encoding Bytes = Encoding.Latin1;
    private readonly List<string> lines;
    private readonly string newline;
    private readonly bool endsWithNewline;

    private IniEditor(List<string> lines, string newline, bool endsWithNewline)
    {
        this.lines = lines;
        this.newline = newline;
        this.endsWithNewline = endsWithNewline;
    }

    /// <summary>Reads a file's bytes.</summary>
    public static IniEditor Parse(byte[] file)
    {
        var text = Bytes.GetString(file);
        var newline = text.Contains("\r\n", StringComparison.Ordinal) || !text.Contains('\n', StringComparison.Ordinal) ? "\r\n" : "\n";
        var endsWithNewline = text.EndsWith('\n');
        var lines = text.Split('\n').Select(l => l.EndsWith('\r') ? l[..^1] : l).ToList();
        if (endsWithNewline || text.Length == 0)
        {
            lines.RemoveAt(lines.Count - 1); // the empty piece after the last line break (or of an empty file)
        }

        return new IniEditor(lines, newline, endsWithNewline || text.Length == 0);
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
                lines.Add(string.Empty);
            }

            lines.Add($"[{section}]");
            sectionEnd = lines.Count;
        }

        lines.Insert(sectionEnd, $"{key}={value}");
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
        return true;
    }

    /// <summary>The file's bytes with the changes made.</summary>
    public byte[] ToBytes() => Bytes.GetBytes(string.Join(newline, lines) + (endsWithNewline && lines.Count > 0 ? newline : string.Empty));

    /// <summary>Finds the line of a key. sectionEnd is where a new key of that section belongs (-1: no such section).</summary>
    private int Find(string section, string key, out int sectionEnd)
    {
        sectionEnd = -1;
        var inside = false;
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i].Trim();
            if (line.Length > 1 && line[0] == '[' && line[^1] == ']')
            {
                if (inside)
                {
                    return -1; // the first section of that name has ended
                }

                inside = string.Equals(line[1..^1].Trim(), section, StringComparison.OrdinalIgnoreCase);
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
