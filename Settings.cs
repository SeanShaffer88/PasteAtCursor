using System.Text.Json;
using System.Text.Json.Serialization;

namespace ClipboardPasteTool;

public sealed class Settings
{
    private static readonly string SettingsDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "PasteAtCursor");

    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public static string SettingsDirectoryPath => SettingsDirectory;

    public static string SettingsFilePath => Path.Combine(SettingsDirectory, "settings.json");

    [JsonPropertyName("destinations")]
    public List<string> Destinations { get; set; } = new();

    public static Settings Load()
    {
        try
        {
            if (!File.Exists(SettingsFilePath))
            {
                CreateDefaultFile();
            }

            var json = File.ReadAllText(SettingsFilePath);
            var settings = JsonSerializer.Deserialize<Settings>(json, ReadOptions) ?? new Settings();

            settings.Destinations = settings.Destinations
                .Where(d => !string.IsNullOrWhiteSpace(d))
                .Select(d => d.Trim().TrimEnd('\\', '/'))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            return settings;
        }
        catch
        {
            return new Settings();
        }
    }

    private static void CreateDefaultFile()
    {
        Directory.CreateDirectory(SettingsDirectory);
        var defaults = new Settings
        {
            Destinations = new List<string>
            {
                "",
                @"C:\Example\Paste\Here"
            }
        };
        File.WriteAllText(
            SettingsFilePath,
            JsonSerializer.Serialize(defaults, new JsonSerializerOptions { WriteIndented = true }));
    }
}
