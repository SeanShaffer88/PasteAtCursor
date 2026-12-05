using System.Text.Json;

namespace PasteAtCursor.Core;

public enum AddFolderResult { Added, AlreadyListed, InvalidFile, Error }

/// <summary>
/// Adds a folder to settings.json without disturbing the rest of the file: the new entry is inserted
/// into the raw text, so the user's comments and formatting survive. A file that doesn't parse is never
/// modified, and the write goes through a temp file so a crash can't leave a half-written settings file.
/// </summary>
public static class SettingsEditor
{
    public static (AddFolderResult Result, string? Detail) AddFolder(string folderPath, string? name = null, string? settingsPath = null)
    {
        settingsPath ??= AppPaths.SettingsFile;
        string text;
        Settings settings;
        try
        {
            text = File.ReadAllText(settingsPath);
            settings = Settings.Parse(text);
        }
        catch (JsonException ex)
        {
            var where = ex.LineNumber is long line ? $" on line {line + 1}" : "";
            return (AddFolderResult.InvalidFile, $"settings.json has an error{where}. Nothing was changed; fix the file and try again.");
        }
        catch (Exception ex)
        {
            Log.Error($"Couldn't read {settingsPath}", ex);
            return (AddFolderResult.Error, ex.Message);
        }

        var normalized = Settings.NormalizePath(folderPath);
        if (settings.Destinations.Any(d => string.Equals(d.Path, normalized, StringComparison.OrdinalIgnoreCase)))
        {
            return (AddFolderResult.AlreadyListed, null);
        }

        var updated = InsertDestination(text, normalized, name);
        if (updated is null)
        {
            return (AddFolderResult.Error, "Couldn't find where to add the folder in settings.json.");
        }

        try
        {
            var temp = settingsPath + ".tmp";
            File.WriteAllText(temp, updated);
            File.Move(temp, settingsPath, overwrite: true);
        }
        catch (Exception ex)
        {
            Log.Error($"Couldn't write {settingsPath}", ex);
            return (AddFolderResult.Error, ex.Message);
        }
        Log.Info($"Added {normalized} to {settingsPath}");
        return (AddFolderResult.Added, null);
    }

    static string? InsertDestination(string text, string path, string? name)
    {
        var entry = name is null
            ? JsonSerializer.Serialize(path)
            : "{ \"name\": " + JsonSerializer.Serialize(name) + ", \"path\": " + JsonSerializer.Serialize(path) + " }";

        if (!TryScanRoot(text, out var rootOpen, out var rootClose, out var props))
        {
            return null;
        }

        var dest = props.LastOrDefault(p => string.Equals(p.Name, "destinations", StringComparison.OrdinalIgnoreCase));
        if (dest.Name is not null)
        {
            if (text[dest.ValueStart] == '[')
            {
                return InsertIntoArray(text, dest.ValueStart, dest.ValueEnd, entry);
            }
            if (dest.ValueEnd - dest.ValueStart == 4 && text.AsSpan(dest.ValueStart, 4).SequenceEqual("null"))
            {
                return text[..dest.ValueStart] + "[ " + entry + " ]" + text[dest.ValueEnd..];
            }
            // Any other value here already failed Settings.Parse above.
            return null;
        }

        return InsertProperty(text, rootOpen, rootClose, props, entry);
    }

    /// <summary>Inserts the entry as the last element of the destinations array, keeping its layout.</summary>
    static string InsertIntoArray(string text, int open, int end, string entry)
    {
        var close = end - 1; // ']'
        var i = open + 1;
        var firstContent = -1;
        var lastContentEnd = -1;
        var trailingComma = false;
        while (SkipTrivia(text, ref i) && i < close)
        {
            if (firstContent < 0)
            {
                firstContent = i;
            }
            SkipValue(text, ref i);
            lastContentEnd = i;
            trailingComma = false;
            var j = i;
            if (SkipTrivia(text, ref j) && j < close && text[j] == ',')
            {
                trailingComma = true;
                lastContentEnd = j + 1;
                i = j + 1;
            }
        }

        if (lastContentEnd < 0)
        {
            // Empty array: stay on one line unless the brackets already span lines.
            var gap = text[(open + 1)..close];
            var emptySep = gap.Contains('\n') ? "\n" + IndentOf(text, close) + "  " : "";
            return text[..close] + emptySep + entry + text[close..];
        }

        var between = text[lastContentEnd..close];
        string sep;
        if (between.Contains('\n'))
        {
            var indent = firstContent >= 0 ? IndentOf(text, firstContent) : IndentOf(text, close) + "  ";
            sep = "\n" + indent;
        }
        else
        {
            sep = " ";
        }
        var comma = trailingComma ? "" : ",";
        return text[..lastContentEnd] + comma + sep + entry + text[lastContentEnd..];
    }

    /// <summary>Adds a missing "destinations" property to the root object.</summary>
    static string InsertProperty(string text, int rootOpen, int rootClose,
        List<(string Name, int ValueStart, int ValueEnd)> props, string entry)
    {
        var prop = "\"destinations\": [ " + entry + " ]";
        if (props.Count == 0)
        {
            var gap = text[(rootOpen + 1)..rootClose];
            if (gap.Length == 0)
            {
                return text[..rootClose] + " " + prop + " " + text[rootClose..];
            }
            if (gap.Contains('\n'))
            {
                var indent = IndentOf(text, rootClose);
                return text[..rootClose] + "\n" + indent + "  " + prop + "\n" + indent + text[rootClose..];
            }
            return text[..rootClose] + " " + prop + " " + text[rootClose..];
        }

        var last = props[^1];
        var i = last.ValueEnd;
        var trailingComma = false;
        var j = i;
        if (SkipTrivia(text, ref j) && j < rootClose && text[j] == ',')
        {
            trailingComma = true;
            i = j + 1;
        }
        var between = text[i..rootClose];
        var sep = between.Contains('\n') ? "\n" + IndentOf(text, props[0].ValueStart) : " ";
        var comma = trailingComma ? "" : ",";
        return text[..i] + comma + sep + prop + text[i..];
    }

    // ---- minimal JSON scanner (strings, // and /* */ comments, trailing commas) --------------------

    /// <summary>Scans the root object: its span and each property's name and value span.</summary>
    static bool TryScanRoot(string s, out int rootOpen, out int rootClose,
        out List<(string Name, int ValueStart, int ValueEnd)> props)
    {
        props = new List<(string, int, int)>();
        rootOpen = rootClose = -1;
        var i = 0;
        if (!SkipTrivia(s, ref i) || i >= s.Length || s[i] != '{')
        {
            return false;
        }
        rootOpen = i++;
        while (true)
        {
            if (!SkipTrivia(s, ref i))
            {
                return false;
            }
            if (i < s.Length && s[i] == '}')
            {
                rootClose = i;
                return true;
            }
            if (i >= s.Length || s[i] != '"')
            {
                return false;
            }
            var nameStart = i;
            SkipValue(s, ref i);
            var name = JsonSerializer.Deserialize<string>(s[nameStart..i]) ?? "";
            if (!SkipTrivia(s, ref i) || i >= s.Length || s[i] != ':')
            {
                return false;
            }
            i++;
            if (!SkipTrivia(s, ref i))
            {
                return false;
            }
            var valueStart = i;
            SkipValue(s, ref i);
            props.Add((name, valueStart, i));
            if (!SkipTrivia(s, ref i))
            {
                return false;
            }
            if (i < s.Length && s[i] == ',')
            {
                i++;
                continue;
            }
            if (i < s.Length && s[i] == '}')
            {
                rootClose = i;
                return true;
            }
            return false;
        }
    }

    /// <summary>Advances past whitespace and comments. Returns false at the end of the text.</summary>
    static bool SkipTrivia(string s, ref int i)
    {
        while (i < s.Length)
        {
            var c = s[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }
            if (c == '/' && i + 1 < s.Length && s[i + 1] == '/')
            {
                i += 2;
                while (i < s.Length && s[i] != '\n')
                {
                    i++;
                }
                continue;
            }
            if (c == '/' && i + 1 < s.Length && s[i + 1] == '*')
            {
                i += 2;
                while (i + 1 < s.Length && !(s[i] == '*' && s[i + 1] == '/'))
                {
                    i++;
                }
                i = Math.Min(i + 2, s.Length);
                continue;
            }
            return true;
        }
        return false;
    }

    /// <summary>Advances past one JSON value (string, number, literal, object or array). Call after SkipTrivia.</summary>
    static void SkipValue(string s, ref int i)
    {
        var c = s[i];
        if (c == '"')
        {
            i++;
            while (i < s.Length)
            {
                if (s[i] == '\\')
                {
                    i += 2;
                    continue;
                }
                if (s[i] == '"')
                {
                    i++;
                    return;
                }
                i++;
            }
            return;
        }
        if (c is '{' or '[')
        {
            var openCh = c;
            var closeCh = c == '{' ? '}' : ']';
            var depth = 0;
            while (i < s.Length)
            {
                var ch = s[i];
                if (ch == '"')
                {
                    SkipValue(s, ref i);
                    continue;
                }
                if (ch == '/' && i + 1 < s.Length && (s[i + 1] == '/' || s[i + 1] == '*'))
                {
                    SkipTrivia(s, ref i);
                    continue;
                }
                if (ch == openCh)
                {
                    depth++;
                }
                else if (ch == closeCh)
                {
                    depth--;
                    i++;
                    if (depth == 0)
                    {
                        return;
                    }
                    continue;
                }
                i++;
            }
            return;
        }
        // number, true, false, null
        while (i < s.Length && s[i] is not (',' or '}' or ']' or '/') && !char.IsWhiteSpace(s[i]))
        {
            i++;
        }
    }

    /// <summary>The leading whitespace of the line containing <paramref name="idx"/>.</summary>
    static string IndentOf(string s, int idx)
    {
        var lineStart = s.LastIndexOf('\n', Math.Max(idx - 1, 0)) + 1;
        var end = lineStart;
        while (end < s.Length && (s[end] == ' ' || s[end] == '\t'))
        {
            end++;
        }
        return s[lineStart..end];
    }
}
