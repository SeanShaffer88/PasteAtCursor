namespace PasteAtCursor.Core;

public enum EntryTag { None, Pinned, Recent }

/// <summary>One destination as the menu shows it.</summary>
public sealed record MenuEntry(Destination Destination, EntryTag Tag);

/// <summary>Decides which destinations the menu shows, and in what order. No UI, so it can be unit-tested.</summary>
public static class MenuModel
{
    /// <summary>
    /// Pinned destinations first (in settings order), then recently used ones (most recent first), then the rest
    /// in settings order. Left out: hidden ones, folders that don't exist, the folder every copied item already
    /// lives in, and anything that doesn't match <paramref name="filter"/> (case-insensitive, name or path).
    /// </summary>
    public static IReadOnlyList<MenuEntry> Build(
        IEnumerable<Destination> destinations,
        AppState state,
        IReadOnlyList<string> sources,
        string? filter,
        Func<string, bool> directoryExists)
    {
        var visible = destinations
            .Where(d => !state.IsHidden(d.Path))
            .Where(d => directoryExists(d.Path))
            .Where(d => sources.Count == 0 || !sources.All(s => Paths.IsParentDir(s, d.Path)))
            .Where(d => Matches(d, filter))
            .Select((d, i) => (d, i))
            .ToList();

        var pinned = visible.Where(x => state.IsPinned(x.d.Path))
            .Select(x => new MenuEntry(x.d, EntryTag.Pinned));
        var recent = visible.Where(x => !state.IsPinned(x.d.Path) && state.RecentRank(x.d.Path) >= 0)
            .OrderBy(x => state.RecentRank(x.d.Path))
            .Select(x => new MenuEntry(x.d, EntryTag.Recent));
        var rest = visible.Where(x => !state.IsPinned(x.d.Path) && state.RecentRank(x.d.Path) < 0)
            .Select(x => new MenuEntry(x.d, EntryTag.None));
        return pinned.Concat(recent).Concat(rest).ToList();
    }

    public static bool Matches(Destination d, string? filter) =>
        string.IsNullOrEmpty(filter)
        || d.Label.Contains(filter, StringComparison.OrdinalIgnoreCase)
        || d.Path.Contains(filter, StringComparison.OrdinalIgnoreCase);

    /// <summary>Header line, e.g. "Copy 3 items to:".</summary>
    public static string Header(int count, bool move) =>
        $"{(move ? "Move" : "Copy")} {count} {(count == 1 ? "item" : "items")} to:";
}
