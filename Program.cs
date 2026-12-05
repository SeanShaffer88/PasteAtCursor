// PasteAtCursor — see README.md for full documentation.
//
// Quick start:
//   1. Edit %APPDATA%\PasteAtCursor\settings.json (created on first run) and list
//      your destination directories under "destinations".
//   2. Build and run:  dotnet run -c Release
//      Publish a standalone exe:  dotnet publish -c Release -r win-x64 --self-contained
//   3. Copy files in Explorer; a menu pops up at your cursor listing the destinations.
//      Click one to paste (cut items are moved). Errors go to a tray balloon and to
//      %APPDATA%\PasteAtCursor\errors.log.
//
// settings.json schema:  { "destinations": [ "", "C:\\path1", "D:\\path2" ] }
//   Empty strings are ignored. Missing folders, and the folder the copied items already
//   live in, are left out of the menu. The file is re-read every time the menu opens.

namespace ClipboardPasteTool;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        // Single instance: a second copy would show a second menu for every copy.
        using var mutex = new Mutex(true, @"Local\PasteAtCursor.SingleInstance", out var isFirst);
        if (!isFirst)
        {
            return;
        }

        ApplicationConfiguration.Initialize();
        var startMinimized = args.Any(a =>
            string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(a, "-m", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(a, "/minimized", StringComparison.OrdinalIgnoreCase));

        string? notice = null;
        if (args.Any(a => string.Equals(a, "--autostart", StringComparison.OrdinalIgnoreCase)))
        {
            AutoStart.Enable();
            notice = "Auto-start with Windows enabled.";
        }
        else if (args.Any(a => string.Equals(a, "--no-autostart", StringComparison.OrdinalIgnoreCase)))
        {
            AutoStart.Disable();
            notice = "Auto-start with Windows disabled.";
        }

        Application.Run(new TrayApplicationContext(startMinimized, notice));
    }
}

internal sealed class TrayApplicationContext : ApplicationContext
{
    private readonly ClipboardListenerForm _listenerForm;

    public TrayApplicationContext(bool startMinimized, string? notice = null)
    {
        _listenerForm = new ClipboardListenerForm(startMinimized, notice);
        _ = _listenerForm.Handle;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _listenerForm.Dispose();
        }
        base.Dispose(disposing);
    }
}
