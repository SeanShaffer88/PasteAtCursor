using System.Text.Json;
using System.Text.Json.Serialization;

namespace PasteAtCursor.Core;

/// <summary>One folder in the menu: a path and an optional short label.</summary>
public sealed class Destination
{
    public string Path { get; set; } = "";
    public string? Name { get; set; }

    /// <summary>The label shown in the menu: the name if set, otherwise the full path.</summary>
    [JsonIgnore]
    public string Label => string.IsNullOrWhiteSpace(Name) ? Path : Name.Trim();
}

/// <summary>The user's settings.json. The app reads it but never writes over it once it exists.</summary>
public sealed class Settings
{
    [JsonPropertyName("destinations")]
    public List<Destination> Destinations { get; set; } = new();

    /// <summary>Menu colors: "system" (follow Windows), "light" or "dark".</summary>
    [JsonPropertyName("theme")]
    public string Theme { get; set; } = "system";

    static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new DestinationConverter() }
    };

    /// <summary>
    /// Parses settings JSON and normalizes destinations: blanks dropped, environment variables expanded,
    /// trailing slashes trimmed (a drive root keeps its backslash), duplicates removed.
    /// Throws <see cref="JsonException"/> when the JSON is invalid.
    /// </summary>
    public static Settings Parse(string json)
    {
        var settings = JsonSerializer.Deserialize<Settings>(json, ReadOptions) ?? new Settings();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var clean = new List<Destination>();
        foreach (var d in settings.Destinations ?? new List<Destination>())
        {
            if (d is null || string.IsNullOrWhiteSpace(d.Path))
            {
                continue;
            }
            var path = NormalizePath(d.Path);
            if (seen.Add(path))
            {
                clean.Add(new Destination { Path = path, Name = string.IsNullOrWhiteSpace(d.Name) ? null : d.Name.Trim() });
            }
        }
        settings.Destinations = clean;
        settings.Theme = string.IsNullOrWhiteSpace(settings.Theme) ? "system" : settings.Theme.Trim().ToLowerInvariant();
        return settings;
    }

    public static string NormalizePath(string path)
    {
        var p = Environment.ExpandEnvironmentVariables(path.Trim()).TrimEnd('\\', '/');
        // "C:" alone means "the current folder on C:", not the drive root.
        if (p.Length == 2 && p[1] == ':')
        {
            p += "\\";
        }
        return p.Length == 0 ? path.Trim() : p;
    }

    public const string DefaultFileText = """
        {
          // PasteAtCursor settings. Changes apply the next time the menu opens.
          // Each destination is a folder path, or { "name": "Short label", "path": "C:\\Folder" }.
          // Empty entries are ignored. Comments and trailing commas are allowed.
          "destinations": [
            "",
            { "name": "Example", "path": "C:\\Example\\Paste\\Here" }
          ],

          // Menu colors: "system" (follow Windows), "light" or "dark".
          "theme": "system"
        }

        """;
}

/// <summary>Reads a destination written either as "C:\\path" or as { "name": ..., "path": ... }.</summary>
public sealed class DestinationConverter : JsonConverter<Destination>
{
    public override Destination? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.Null:
                return null;
            case JsonTokenType.String:
                return new Destination { Path = reader.GetString() ?? "" };
            case JsonTokenType.StartObject:
                var d = new Destination();
                while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
                {
                    if (reader.TokenType != JsonTokenType.PropertyName)
                    {
                        throw new JsonException("Expected a property name in a destination.");
                    }
                    var prop = reader.GetString();
                    reader.Read();
                    if (string.Equals(prop, "path", StringComparison.OrdinalIgnoreCase))
                    {
                        d.Path = reader.TokenType == JsonTokenType.String ? reader.GetString() ?? "" : throw new JsonException("\"path\" must be a string.");
                    }
                    else if (string.Equals(prop, "name", StringComparison.OrdinalIgnoreCase))
                    {
                        d.Name = reader.TokenType switch
                        {
                            JsonTokenType.String => reader.GetString(),
                            JsonTokenType.Null => null,
                            _ => throw new JsonException("\"name\" must be a string.")
                        };
                    }
                    else
                    {
                        reader.Skip();
                    }
                }
                return d;
            default:
                throw new JsonException("A destination must be a folder path or an object with \"path\".");
        }
    }

    public override void Write(Utf8JsonWriter writer, Destination value, JsonSerializerOptions options)
    {
        if (value.Name is null)
        {
            writer.WriteStringValue(value.Path);
            return;
        }
        writer.WriteStartObject();
        writer.WriteString("name", value.Name);
        writer.WriteString("path", value.Path);
        writer.WriteEndObject();
    }
}

/// <summary>Loads settings.json, creating it on first run. A file with errors is never overwritten.</summary>
public static class SettingsStore
{
    /// <summary>Returns the settings and, when something is wrong, a one-line warning for the user.</summary>
    public static (Settings Settings, string? Warning) Load(string? path = null)
    {
        path ??= AppPaths.SettingsFile;
        try
        {
            if (!File.Exists(path))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                // CreateNew: never replace a file that appeared in the meantime.
                using (var fs = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
                using (var w = new StreamWriter(fs))
                {
                    w.Write(Settings.DefaultFileText);
                }
                Log.Info($"Created {path}");
            }
        }
        catch (IOException) when (File.Exists(path))
        {
            // Another process created it first; read that one.
        }
        catch (Exception ex)
        {
            Log.Error($"Couldn't create {path}", ex);
            return (new Settings(), $"Couldn't create settings.json ({ex.Message}).");
        }

        try
        {
            return (Settings.Parse(File.ReadAllText(path)), null);
        }
        catch (JsonException ex)
        {
            var where = ex.LineNumber is long line ? $" on line {line + 1}" : "";
            Log.Error($"settings.json has an error{where}", ex);
            return (new Settings(), $"settings.json has an error{where}. Nothing was changed; fix the file and copy again.");
        }
        catch (Exception ex)
        {
            Log.Error($"Couldn't read {path}", ex);
            return (new Settings(), $"Couldn't read settings.json ({ex.Message}).");
        }
    }
}
