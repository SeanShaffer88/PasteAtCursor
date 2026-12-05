using System.Diagnostics;
using System.Runtime.InteropServices;

namespace PasteAtCursor.Platform;

internal static class ShellOps
{
    public static string SendToShortcut =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SendTo), "PasteAtCursor.lnk");

    public static bool SendToEnabled => File.Exists(SendToShortcut);

    /// <summary>Adds "Send To > PasteAtCursor": Explorer then starts the exe with the selected items.</summary>
    public static void EnableSendTo()
    {
        var exe = Environment.ProcessPath ?? throw new InvalidOperationException("Can't find the program's path.");
        var type = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("WScript.Shell is unavailable.");
        dynamic shell = Activator.CreateInstance(type)!;
        try
        {
            dynamic lnk = shell.CreateShortcut(SendToShortcut);
            lnk.TargetPath = exe;
            lnk.WorkingDirectory = Path.GetDirectoryName(exe);
            lnk.Description = "Paste these items into one of your folders";
            lnk.IconLocation = exe + ",0";
            lnk.Save();
        }
        finally
        {
            Marshal.FinalReleaseComObject(shell);
        }
    }

    public static void DisableSendTo()
    {
        if (File.Exists(SendToShortcut))
        {
            File.Delete(SendToShortcut);
        }
    }

    public static void Open(string path) => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });

    public static void OpenInNotepad(string path)
    {
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "notepad.exe")) { UseShellExecute = false };
        psi.ArgumentList.Add(path);
        Process.Start(psi);
    }

    public static void Reveal(string path)
    {
        var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        Process.Start(new ProcessStartInfo(explorer, $"/select,\"{path}\"") { UseShellExecute = false });
    }
}
