namespace Relight.Core.Games;

/// <summary>
/// A read-only view of an ini file. Section and key names are matched without regard to case,
/// as the game does. The first occurrence of a key wins.
/// </summary>
public sealed class IniDocument
{
    private readonly Dictionary<string, Dictionary<string, string>> sections = new(StringComparer.OrdinalIgnoreCase);

    private IniDocument()
    {
    }

    /// <summary>Parses ini text. Lines that are neither a section nor key=value are ignored.</summary>
    public static IniDocument Parse(string text)
    {
        var document = new IniDocument();
        Dictionary<string, string>? current = null;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == ';' || line[0] == '#')
            {
                continue;
            }

            if (line[0] == '[' && line[^1] == ']')
            {
                var name = line[1..^1].Trim();
                if (!document.sections.TryGetValue(name, out current))
                {
                    current = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    document.sections[name] = current;
                }

                continue;
            }

            var equals = line.IndexOf('=', StringComparison.Ordinal);
            if (equals <= 0 || current is null)
            {
                continue;
            }

            current.TryAdd(line[..equals].Trim(), line[(equals + 1)..].Trim());
        }

        return document;
    }

    /// <summary>The value of a key, or null when the section or key is missing.</summary>
    public string? Get(string section, string key) =>
        sections.TryGetValue(section, out var keys) && keys.TryGetValue(key, out var value) ? value : null;
}
