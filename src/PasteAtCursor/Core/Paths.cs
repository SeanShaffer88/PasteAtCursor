namespace PasteAtCursor.Core;

/// <summary>Path comparisons used across the app (Windows paths are case-insensitive).</summary>
public static class Paths
{
    static string Full(string path)
    {
        var full = Path.GetFullPath(path);
        var root = Path.GetPathRoot(full) ?? "";
        return full.Length > root.Length ? full.TrimEnd('\\', '/') : full;
    }

    /// <summary>True when <paramref name="path"/> sits directly inside <paramref name="dir"/>.</summary>
    public static bool IsParentDir(string path, string dir)
    {
        var parent = Path.GetDirectoryName(Full(path));
        return parent is not null && SamePath(parent, dir);
    }

    public static bool SamePath(string a, string b) =>
        string.Equals(Full(a).TrimEnd('\\', '/'), Full(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

    /// <summary>True when <paramref name="path"/> is <paramref name="folder"/> or somewhere inside it.</summary>
    public static bool IsSameOrInside(string path, string folder)
    {
        var p = Full(path).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        var f = Full(folder).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        return p.StartsWith(f, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>True when both paths are on the same volume, so a move can be a rename.</summary>
    public static bool SameVolume(string a, string b) =>
        string.Equals(Path.GetPathRoot(Path.GetFullPath(a)), Path.GetPathRoot(Path.GetFullPath(b)), StringComparison.OrdinalIgnoreCase);

    public static string FormatBytes(long bytes)
    {
        string[] units = { "bytes", "KB", "MB", "GB", "TB" };
        double v = bytes;
        int u = 0;
        while (v >= 1024 && u < units.Length - 1)
        {
            v /= 1024;
            u++;
        }
        return u == 0 ? $"{bytes} bytes" : $"{v:0.#} {units[u]}";
    }
}
