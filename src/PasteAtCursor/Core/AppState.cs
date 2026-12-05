using System.Text.Json;
using System.Text.Json.Serialization;

namespace PasteAtCursor.Core;

/// <summary>
/// What the app remembers about the menu (recent, pinned and hidden destinations). Kept in its own
/// file (state.json in %LocalAppData%) so settings.json stays entirely the user's.
/// </summary>
public sealed class AppState
{
    public const int MaxRecent = 5;

    [JsonPropertyName("recent")] public List<string> Recent { get; set; } = new();
    [JsonPropertyName("pinned")] public List<string> Pinned { get; set; } = new();
    [JsonPropertyName("hidden")] public List<string> Hidden { get; set; } = new();

    [JsonIgnore] public string? FilePath { get; private set; }

    static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public static AppState Load(string? path = null)
    {
        path ??= AppPaths.StateFile;
        AppState state;
        try
        {
            state = File.Exists(path)
                ? JsonSerializer.Deserialize<AppState>(File.ReadAllText(path), Options) ?? new AppState()
                : new AppState();
        }
        catch (Exception ex)
        {
            Log.Error($"Couldn't read {path}; starting with an empty menu state", ex);
            state = new AppState();
        }
        state.Recent ??= new();
        state.Pinned ??= new();
        state.Hidden ??= new();
        state.FilePath = path;
        return state;
    }

    public void Save()
    {
        if (FilePath is null)
        {
            return;
        }
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            var temp = FilePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(this, Options));
            File.Move(temp, FilePath, overwrite: true);
        }
        catch (Exception ex)
        {
            Log.Error($"Couldn't save {FilePath}", ex);
        }
    }

    static bool Has(List<string> list, string path) => list.Any(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
    static void Remove(List<string> list, string path) => list.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));

    public bool IsPinned(string path) => Has(Pinned, path);
    public bool IsHidden(string path) => Has(Hidden, path);

    /// <summary>0 = most recently used; -1 = not recent.</summary>
    public int RecentRank(string path) => Recent.FindIndex(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));

    public void MarkUsed(string path)
    {
        Remove(Recent, path);
        Recent.Insert(0, path);
        if (Recent.Count > MaxRecent)
        {
            Recent.RemoveRange(MaxRecent, Recent.Count - MaxRecent);
        }
    }

    public void SetPinned(string path, bool pinned)
    {
        Remove(Pinned, path);
        if (pinned)
        {
            Pinned.Add(path);
            Remove(Hidden, path);
        }
    }

    public void SetHidden(string path, bool hidden)
    {
        Remove(Hidden, path);
        if (hidden)
        {
            Hidden.Add(path);
            Remove(Pinned, path);
        }
    }

    public void ShowAllHidden() => Hidden.Clear();
}
