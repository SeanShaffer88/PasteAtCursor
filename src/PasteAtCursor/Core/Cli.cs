using System.Text.Json;

namespace PasteAtCursor.Core;

public enum CommandKind { Tray, ShowMenu, Paste, AutoStart, SendTo, Version, Help, Usage }

/// <summary>A parsed command line.</summary>
public sealed record Command(CommandKind Kind)
{
    public bool Minimized { get; init; }
    public IReadOnlyList<string> Files { get; init; } = Array.Empty<string>();
    public string? Target { get; init; }
    public bool Move { get; init; }
    public bool Json { get; init; }
    /// <summary>For autostart / sendto: "on", "off" or "status".</summary>
    public string? Switch { get; init; }
    public string? Error { get; init; }
}

/// <summary>Command-line parsing and the headless <c>paste</c> command. No UI, so it can be unit-tested.</summary>
public static class Cli
{
    public const int ExitOk = 0, ExitFailed = 1, ExitUsage = 2, ExitNoSpace = 3;

    public const string HelpText = """
        PasteAtCursor: copy files, get a menu at the cursor, click a folder to paste them there.

        Usage:
          PasteAtCursor.exe [--minimized]            Run in the tray (--minimized: no startup balloon)
          PasteAtCursor.exe <files or folders...>    Show the destination menu for these items (Send To uses this)
          PasteAtCursor.exe paste <items...> --to <folder> [--move] [--json]
                                                     Paste without the menu
          PasteAtCursor.exe autostart on|off|status  Start with Windows (per user)
          PasteAtCursor.exe sendto on|off|status     "Send To > PasteAtCursor" in Explorer's right-click menu
          PasteAtCursor.exe version
          PasteAtCursor.exe help

        Exit codes: 0 ok, 1 failed (some item failed, was left incomplete or was canceled), 2 usage, 3 not enough space.
        """;

    public static Command Parse(IReadOnlyList<string> args)
    {
        if (args.Count == 0)
        {
            return new Command(CommandKind.Tray);
        }

        var first = args[0];
        switch (first.ToLowerInvariant())
        {
            case "--minimized" or "-m" or "/minimized":
                return new Command(CommandKind.Tray) { Minimized = true };
            case "help" or "--help" or "-h" or "/?":
                return new Command(CommandKind.Help);
            case "version" or "--version":
                return new Command(CommandKind.Version);
            // Older spellings, kept for existing shortcuts and scripts.
            case "--autostart":
                return new Command(CommandKind.AutoStart) { Switch = "on" };
            case "--no-autostart":
                return new Command(CommandKind.AutoStart) { Switch = "off" };
            case "autostart" or "sendto":
                var kind = first.Equals("autostart", StringComparison.OrdinalIgnoreCase) ? CommandKind.AutoStart : CommandKind.SendTo;
                var sw = args.Count > 1 ? args[1].ToLowerInvariant() : "status";
                return sw is "on" or "off" or "status" && args.Count <= 2
                    ? new Command(kind) { Switch = sw }
                    : Usage($"Expected: {first} on|off|status");
            case "paste":
                return ParsePaste(args.Skip(1).ToList());
        }

        if (first.StartsWith('-'))
        {
            return Usage($"Unknown option '{first}'.");
        }
        // Anything else is a list of files (Explorer's Send To, or a drop on the exe).
        return new Command(CommandKind.ShowMenu) { Files = args.ToList() };
    }

    static Command ParsePaste(List<string> rest)
    {
        var files = new List<string>();
        string? target = null;
        bool move = false, json = false;
        for (int i = 0; i < rest.Count; i++)
        {
            var a = rest[i];
            switch (a.ToLowerInvariant())
            {
                case "--to":
                    if (i + 1 >= rest.Count) return Usage("--to needs a folder.");
                    target = rest[++i];
                    break;
                case "--move":
                    move = true;
                    break;
                case "--json":
                    json = true;
                    break;
                default:
                    if (a.StartsWith("--")) return Usage($"Unknown option '{a}'.") with { Json = json };
                    files.Add(a);
                    break;
            }
        }
        if (files.Count == 0) return Usage("paste needs at least one file or folder.") with { Json = json };
        if (string.IsNullOrWhiteSpace(target)) return Usage("paste needs --to <folder>.") with { Json = json };
        return new Command(CommandKind.Paste) { Files = files, Target = target, Move = move, Json = json };
    }

    static Command Usage(string error) => new(CommandKind.Usage) { Error = error };

    /// <summary>Runs <c>paste</c> and writes a summary (text or JSON). Returns the exit code.</summary>
    public static int RunPaste(Command cmd, TextWriter stdout, TextWriter stderr, PasteOptions? options = null)
    {
        var sources = cmd.Files.Select(f => Path.GetFullPath(f)).ToList();
        var target = Path.GetFullPath(Environment.ExpandEnvironmentVariables(cmd.Target!));
        var result = PasteEngine.Run(sources, target, cmd.Move, options: options);
        foreach (var item in result.Items.Where(i => i.Status is ItemStatus.Failed or ItemStatus.Partial))
        {
            Log.Error($"CLI paste {item.Source} -> {target}: {item.Status}: {item.Message}");
        }

        int code = result.NotEnoughSpace is not null ? ExitNoSpace : result.Ok ? ExitOk : ExitFailed;
        if (cmd.Json)
        {
            stdout.WriteLine(ToJson(result, code));
        }
        else
        {
            foreach (var item in result.Items)
            {
                var line = $"{item.Status,-8} {item.Source}" + (item.Destination is null ? "" : $" -> {item.Destination}");
                (item.Status is ItemStatus.Failed or ItemStatus.Partial or ItemStatus.Canceled ? stderr : stdout).WriteLine(
                    item.Message is null ? line : $"{line} ({item.Message})");
            }
        }
        return code;
    }

    public static string ToJson(PasteResult r, int exitCode) => JsonSerializer.Serialize(new
    {
        ok = r.Ok,
        exitCode,
        target = r.TargetDir,
        move = r.Move,
        notEnoughSpace = r.NotEnoughSpace,
        items = r.Items.Select(i => new
        {
            source = i.Source,
            destination = i.Destination,
            status = i.Status.ToString().ToLowerInvariant(),
            message = i.Message,
            leftOut = i.LeftOut
        })
    });

    public static string UsageJson(string error) =>
        JsonSerializer.Serialize(new { ok = false, exitCode = ExitUsage, error });
}
