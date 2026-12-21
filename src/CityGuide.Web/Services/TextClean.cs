using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CityGuide.Web.Services;

/// <summary>
/// Cleans text that visitors and the admin type before it is stored or used in a search (decision 054).
/// Removes what no honest text contains and what is dangerous to keep: NUL and other control characters (PostgreSQL refuses a NUL
/// and fails with a server error), broken surrogate pairs (the database driver refuses them too), and the invisible "direction override"
/// characters that make text show backwards to hide what it really says. Normal Arabic, emoji and the harmless left/right marks stay.
/// This is not HTML-escaping: output is escaped where it is shown (React, JSON), so text is stored as the person wrote it.
/// </summary>
public static class TextClean
{
    /// <summary>The text without forbidden characters; tabs and line breaks stay (CR LF become LF).</summary>
    public static string Basic(string? s)
    {
        if (string.IsNullOrEmpty(s))
            return "";
        if (IsClean(s))
            return s;

        var sb = new StringBuilder(s.Length);
        for (var i = 0; i < s.Length; i++)
        {
            var c = s[i];
            if (char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
            {
                sb.Append(c).Append(s[++i]); // a real pair (emoji, rare letters)
                continue;
            }
            if (char.IsSurrogate(c))
                continue; // a lone half: invalid text
            if (c == '\r')
            {
                if (i + 1 < s.Length && s[i + 1] == '\n') continue; // CR LF counts as one break
                sb.Append('\n');
            }
            else if (c is '\u2028' or '\u2029')
                sb.Append('\n');
            else if (!IsForbidden(c))
                sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>A one-line value (name, address, title): <see cref="Basic"/>, line breaks and tabs become spaces, repeated spaces shrink, trimmed.</summary>
    public static string Line(string? s)
    {
        var t = Basic(s);
        if (t.Length == 0)
            return t;
        var sb = new StringBuilder(t.Length);
        var space = false;
        foreach (var c in t)
        {
            if (c is '\n' or '\t' or ' ')
            {
                space = sb.Length > 0;
                continue;
            }
            if (space) sb.Append(' ');
            space = false;
            sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>A longer text (description, message): <see cref="Basic"/>, trimmed, never more than one empty line in a row.</summary>
    public static string Block(string? s)
    {
        var t = Basic(s).Trim();
        while (t.Contains("\n\n\n"))
            t = t.Replace("\n\n\n", "\n\n");
        return t;
    }

    private static bool IsClean(string s)
    {
        for (var i = 0; i < s.Length; i++)
        {
            var c = s[i];
            if (char.IsSurrogate(c))
            {
                if (char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) { i++; continue; }
                return false;
            }
            if (c is '\r' or '\u2028' or '\u2029' || IsForbidden(c))
                return false;
        }
        return true;
    }

    private static bool IsForbidden(char c) =>
        (c < ' ' && c is not ('\n' or '\t')) // NUL, bell, escape... (CR is handled by the callers)
        || c is >= '\u007F' and <= '\u009F'  // DEL and the C1 controls
        || c is >= '\u202A' and <= '\u202E'  // embedding / override: LRE RLE PDF LRO RLO
        || c is >= '\u2066' and <= '\u2069'  // isolates: LRI RLI FSI PDI
        || c == '\uFEFF';                    // zero-width no-break space / byte-order mark
}

/// <summary>Every text in a JSON request body is cleaned (<see cref="TextClean.Basic"/>) as it is read, whichever endpoint it is for.</summary>
public sealed class CleanStringConverter : JsonConverter<string>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.Null ? null : TextClean.Basic(reader.GetString());

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) => writer.WriteStringValue(value);
}
