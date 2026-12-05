// PasteAtCursor: copy files, get a menu at the cursor, click a folder to paste them there.
// Inspired by CtxDrop (https://github.com/SeanShaffer88/CtxDrop). Full documentation: README.md.
//
// Quick start:
//   1. Run it; it lives in the tray. Edit %APPDATA%\PasteAtCursor\settings.json (tray menu > Open settings file):
//        { "destinations": [ "C:\\path1", { "name": "Work", "path": "D:\\path2" } ], "theme": "system" }
//      Comments and trailing commas are allowed; empty entries are ignored. The file is re-read every time
//      the menu opens, and a file with errors is reported, never overwritten.
//   2. Copy (or cut) files in Explorer: a menu appears at the cursor. Click a folder, press 1-9, or type to filter.
//   3. Build:   dotnet build src/PasteAtCursor -c Release
//      Test:    dotnet test tests/PasteAtCursor.Tests
//      Publish: dotnet publish src/PasteAtCursor -c Release -r win-x64 --self-contained -p:PublishSingleFile=true
//      Release: ./tools/package.ps1 (zip, 7z and installer), or push a vX.Y.Z tag.

using System.Reflection;
using PasteAtCursor.Core;
using PasteAtCursor.Platform;
using PasteAtCursor.UI;

namespace PasteAtCursor;

internal static class Program
{
    public static string Version
    {
        get
        {
            var v = typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
            var plus = v.IndexOf('+');
            return plus < 0 ? v : v[..plus];
        }
    }

    [STAThread]
    private static int Main(string[] args)
    {
        var cmd = Cli.Parse(args);
        switch (cmd.Kind)
        {
            case CommandKind.Help:
                return Print(Cli.HelpText.TrimEnd(), Cli.ExitOk);
            case CommandKind.Version:
                return Print(Version, Cli.ExitOk);
            case CommandKind.Usage:
                return cmd.Json
                    ? Print(Cli.UsageJson(cmd.Error!), Cli.ExitUsage)
                    : Print($"{cmd.Error}\n\n{Cli.HelpText.TrimEnd()}", Cli.ExitUsage, toError: true);
            case CommandKind.Paste:
            {
                ConsoleIo.Attach(out var stdout, out var stderr);
                return Cli.RunPaste(cmd, stdout, stderr);
            }
            case CommandKind.AutoStart:
                return Toggle(cmd.Switch!, AutoStart.IsEnabled, AutoStart.Enable, AutoStart.Disable);
            case CommandKind.SendTo:
                return Toggle(cmd.Switch!, () => ShellOps.SendToEnabled, ShellOps.EnableSendTo, ShellOps.DisableSendTo);
        }

        // Tray app, or a menu for files passed on the command line (Send To).
        using var broker = new InstanceBroker();
        if (!broker.IsPrimary)
        {
            if (broker.TryForward(args))
            {
                return Cli.ExitOk;
            }
            if (!broker.IsPrimary)
            {
                return Cli.ExitFailed; // another copy is running but not answering
            }
        }

        ApplicationConfiguration.Initialize();
        var app = new TrayApp(cmd.Minimized, cmd.Kind == CommandKind.ShowMenu ? cmd.Files : null);
        using var context = new TrayApplicationContext(app); // creates the hidden window
        broker.StartServer(app.HandleForwarded);              // so forwarded files always have somewhere to go
        Application.Run(context);
        return Cli.ExitOk;
    }

    static int Print(string text, int code, bool toError = false)
    {
        ConsoleIo.Attach(out var stdout, out var stderr);
        (toError ? stderr : stdout).WriteLine(text);
        return code;
    }

    static int Toggle(string sw, Func<bool> isOn, Action on, Action off)
    {
        ConsoleIo.Attach(out var stdout, out var stderr);
        try
        {
            if (sw == "on") on();
            else if (sw == "off") off();
            stdout.WriteLine(isOn() ? "on" : "off");
            return Cli.ExitOk;
        }
        catch (Exception ex)
        {
            stderr.WriteLine(ex.Message);
            return Cli.ExitFailed;
        }
    }
}

/// <summary>Keeps the hidden listener window alive for the whole run without ever showing it.</summary>
internal sealed class TrayApplicationContext : ApplicationContext
{
    private readonly TrayApp _app;

    public TrayApplicationContext(TrayApp app)
    {
        _app = app;
        _ = _app.Handle; // creates the window (and starts listening) without showing it
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _app.Dispose();
        }
        base.Dispose(disposing);
    }
}
