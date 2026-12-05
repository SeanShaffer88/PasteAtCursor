namespace PasteAtCursor.Core;

/// <summary>Where PasteAtCursor keeps its files.</summary>
public static class AppPaths
{
    public const string AppName = "PasteAtCursor";

    public static string ExeDir => AppContext.BaseDirectory;

    /// <summary>Portable mode: a file named PasteAtCursor.portable next to the exe keeps everything beside it.</summary>
    public static bool Portable => File.Exists(Path.Combine(ExeDir, AppName + ".portable"));

    /// <summary>User-edited settings (%AppData%\PasteAtCursor).</summary>
    public static string ConfigDir => Portable
        ? ExeDir
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppName);

    /// <summary>App-owned data: menu state and the log (%LocalAppData%\PasteAtCursor).</summary>
    public static string DataDir => Portable
        ? ExeDir
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppName);

    public static string SettingsFile => Path.Combine(ConfigDir, "settings.json");
    public static string StateFile => Path.Combine(DataDir, "state.json");
    public static string LogFile => Path.Combine(DataDir, AppName + ".log");
}
