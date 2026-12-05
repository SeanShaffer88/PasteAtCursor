namespace PasteAtCursor.Core;

/// <summary>A small append-only log. Never throws: logging must not break a paste.</summary>
public static class Log
{
    const long MaxBytes = 1024 * 1024;
    static readonly object Gate = new();

    /// <summary>Overridable for tests; defaults to <see cref="AppPaths.LogFile"/>.</summary>
    public static string? FilePath { get; set; }

    public static void Info(string message) => Write("INFO ", message);

    public static void Error(string message, Exception? ex = null) =>
        Write("ERROR", ex is null ? message : $"{message}: {ex.GetType().Name}: {ex.Message}");

    static void Write(string level, string message)
    {
        try
        {
            var path = FilePath ?? AppPaths.LogFile;
            lock (Gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                var info = new FileInfo(path);
                if (info.Exists && info.Length > MaxBytes)
                {
                    File.Move(path, path + ".old", overwrite: true);
                }
                File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {level} {message}{Environment.NewLine}");
            }
        }
        catch
        {
            // Ignore: the log is a convenience.
        }
    }
}
