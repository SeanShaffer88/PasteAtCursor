namespace ClipboardPasteTool;

public static class PasteEngine
{
    public static void PasteItem(string sourcePath, string targetDir, bool move)
    {
        Directory.CreateDirectory(targetDir);

        if (Directory.Exists(sourcePath))
        {
            if (IsSameOrInside(targetDir, sourcePath))
            {
                throw new IOException("Cannot paste a folder into itself.");
            }
            var destDir = GetUniqueDestinationPath(targetDir, Path.GetFileName(sourcePath));
            CopyDirectoryRecursive(sourcePath, destDir);
            if (move)
            {
                Directory.Delete(sourcePath, recursive: true);
            }
        }
        else if (File.Exists(sourcePath))
        {
            var destFile = GetUniqueDestinationPath(targetDir, Path.GetFileName(sourcePath));
            if (move)
            {
                File.Move(sourcePath, destFile);
            }
            else
            {
                File.Copy(sourcePath, destFile);
            }
        }
        else
        {
            throw new FileNotFoundException("Source no longer exists.", sourcePath);
        }
    }

    public static string GetUniqueDestinationPath(string targetDir, string fileName)
    {
        var candidate = Path.Combine(targetDir, fileName);
        if (!File.Exists(candidate) && !Directory.Exists(candidate))
        {
            return candidate;
        }

        var name = Path.GetFileNameWithoutExtension(fileName);
        var extension = Path.GetExtension(fileName);
        for (var i = 1; ; i++)
        {
            candidate = Path.Combine(targetDir, $"{name} ({i}){extension}");
            if (!File.Exists(candidate) && !Directory.Exists(candidate))
            {
                return candidate;
            }
        }
    }

    public static bool IsSameOrInside(string path, string folder)
    {
        var p = Path.GetFullPath(path).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        var f = Path.GetFullPath(folder).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        return p.StartsWith(f, StringComparison.OrdinalIgnoreCase);
    }

    private static void CopyDirectoryRecursive(string sourceDir, string destDir)
    {
        Directory.CreateDirectory(destDir);

        foreach (var file in Directory.GetFiles(sourceDir))
        {
            var destFile = GetUniqueDestinationPath(destDir, Path.GetFileName(file));
            File.Copy(file, destFile);
        }

        foreach (var subDir in Directory.GetDirectories(sourceDir))
        {
            CopyDirectoryRecursive(subDir, Path.Combine(destDir, Path.GetFileName(subDir)));
        }
    }
}
