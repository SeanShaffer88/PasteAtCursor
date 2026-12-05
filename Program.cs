// PasteAtCursor — see README.md for full documentation.
//
// Quick start:
//   1. Edit %APPDATA%\PasteAtCursor\settings.json (created on first run) and list
//      your destination directories under "destinations".
//   2. Build and run:  dotnet run -c Release
//      Publish a standalone exe:  dotnet publish -c Release -r win-x64 --self-contained
//   3. Copy files in Explorer; a menu pops up at your cursor listing the destinations.

namespace ClipboardPasteTool;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        var startMinimized = args.Any(a =>
            string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(a, "-m", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(a, "/minimized", StringComparison.OrdinalIgnoreCase));
        Application.Run(new TrayApplicationContext(startMinimized));
    }
}

internal sealed class TrayApplicationContext : ApplicationContext
{
    private readonly ClipboardListenerForm _listenerForm;

    public TrayApplicationContext(bool startMinimized)
    {
        _listenerForm = new ClipboardListenerForm(startMinimized);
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
