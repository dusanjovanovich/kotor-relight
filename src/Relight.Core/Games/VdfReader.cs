using System.Text;

namespace Relight.Core.Games;

/// <summary>
/// Reads Valve's text "KeyValues" files (libraryfolders.vdf, appmanifest_*.acf) just far enough
/// to list the values stored under a given key name, at any depth.
/// </summary>
public static class VdfReader
{
    /// <summary>All string values whose key equals <paramref name="key"/> (case-insensitive), in file order.</summary>
    public static IReadOnlyList<string> FindValues(string text, string key)
    {
        var tokens = Tokenize(text);
        var values = new List<string>();
        var i = 0;
        while (i < tokens.Count)
        {
            if (!tokens[i].IsString)
            {
                i++;
                continue;
            }

            // tokens[i] is a key. It is followed by a string value, or by "{" opening a nested block.
            if (i + 1 < tokens.Count && tokens[i + 1].IsString)
            {
                if (string.Equals(tokens[i].Text, key, StringComparison.OrdinalIgnoreCase))
                {
                    values.Add(tokens[i + 1].Text);
                }

                i += 2;
            }
            else
            {
                i++;
            }
        }

        return values;
    }

    private static List<Token> Tokenize(string text)
    {
        var tokens = new List<Token>();
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (c == '"')
            {
                var builder = new StringBuilder();
                i++;
                while (i < text.Length && text[i] != '"')
                {
                    if (text[i] == '\\' && i + 1 < text.Length)
                    {
                        i++;
                    }

                    builder.Append(text[i]);
                    i++;
                }

                i++;
                tokens.Add(new Token(builder.ToString(), true));
            }
            else if (c is '{' or '}')
            {
                tokens.Add(new Token(c.ToString(), false));
                i++;
            }
            else if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
            {
                while (i < text.Length && text[i] != '\n')
                {
                    i++;
                }
            }
            else
            {
                i++;
            }
        }

        return tokens;
    }

    private readonly record struct Token(string Text, bool IsString);
}
