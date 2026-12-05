using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ClipboardPasteTool;

public sealed class ClipboardListenerForm : Form
{
    private const int WM_CLIPBOARDUPDATE = 0x031D;
    private const int DropEffectMove = 2;
    private const int ClipboardReadAttempts = 3;
    private const int ClipboardRetryDelayMs = 50;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool AddClipboardFormatListener(IntPtr hwnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RemoveClipboardFormatListener(IntPtr hwnd);

    private readonly NotifyIcon _trayIcon;
    private readonly bool _startMinimized;
    private readonly string? _startupNotice;
    private bool _menuOpen;

    // This app never writes to the clipboard itself, so it cannot trigger its own
    // WM_CLIPBOARDUPDATE. The flag exists as a guard in case that ever changes:
    // set it around any code that modifies the clipboard to ignore that update.
    private bool _suppressOwnChanges;

    public ClipboardListenerForm(bool startMinimized = false, string? startupNotice = null)
    {
        _startMinimized = startMinimized;
        _startupNotice = startupNotice;
        Text = "PasteAtCursor";
        ShowInTaskbar = false;
        FormBorderStyle = FormBorderStyle.FixedToolWindow;
        WindowState = FormWindowState.Minimized;
        _trayIcon = BuildTrayIcon();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        AddClipboardFormatListener(Handle);
        if (!_startMinimized)
        {
            _trayIcon.ShowBalloonTip(3000, "PasteAtCursor",
                _startupNotice ?? "Running in the tray. Copy files in Explorer to get the paste menu.",
                ToolTipIcon.Info);
        }
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        RemoveClipboardFormatListener(Handle);
        base.OnHandleDestroyed(e);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_CLIPBOARDUPDATE && !_suppressOwnChanges)
        {
            OnClipboardChanged();
        }
        base.WndProc(ref m);
    }

    private void OnClipboardChanged()
    {
        if (_menuOpen)
        {
            return;
        }

        List<string> paths;
        bool move;
        try
        {
            (paths, move) = ReadClipboardWithRetry();
        }
        catch (ExternalException)
        {
            return;
        }

        if (paths.Count == 0)
        {
            return;
        }

        var destinations = Settings.Load().Destinations
            .Where(Directory.Exists)
            .ToList();
        if (destinations.Count == 0)
        {
            return;
        }

        ShowDestinationMenu(paths, move, destinations);
    }

    private static (List<string> Paths, bool Move) ReadClipboardWithRetry()
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                if (!Clipboard.ContainsFileDropList())
                {
                    return (new List<string>(), false);
                }

                var paths = Clipboard.GetFileDropList().Cast<string>().ToList();
                return (paths, IsCutOperation());
            }
            catch (ExternalException) when (attempt < ClipboardReadAttempts)
            {
                Thread.Sleep(ClipboardRetryDelayMs);
            }
        }
    }

    private static bool IsCutOperation()
    {
        var data = Clipboard.GetData("Preferred DropEffect");
        byte[]? buffer = data switch
        {
            MemoryStream stream => stream.ToArray(),
            byte[] bytes => bytes,
            _ => null
        };
        return buffer is { Length: >= 4 } && BitConverter.ToInt32(buffer, 0) == DropEffectMove;
    }

    private void ShowDestinationMenu(List<string> paths, bool move, List<string> destinations)
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add(new ToolStripMenuItem($"{(move ? "Move" : "Paste")} {paths.Count} item(s) to:")
        {
            Enabled = false
        });

        foreach (var destination in destinations)
        {
            var item = new ToolStripMenuItem(destination);
            item.Click += (_, _) => PasteTo(paths, move, destination);
            menu.Items.Add(item);
        }

        _menuOpen = true;
        menu.Closed += (_, _) => _menuOpen = false;
        menu.Show(Cursor.Position);
    }

    private void PasteTo(List<string> paths, bool move, string targetDir)
    {
        var snapshot = paths.ToList();
        Task.Run(() =>
        {
            var done = 0;
            var errors = new List<string>();
            foreach (var source in snapshot)
            {
                try
                {
                    var parent = Path.GetDirectoryName(source);
                    if (string.Equals(parent, targetDir, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    PasteEngine.PasteItem(source, targetDir, move);
                    done++;
                }
                catch (Exception ex)
                {
                    errors.Add($"{Path.GetFileName(source)}: {ex.Message}");
                }
            }
            ReportResult(move, done, errors);
        });
    }

    private void ReportResult(bool move, int done, List<string> errors)
    {
        BeginInvoke(() =>
        {
            if (errors.Count == 0)
            {
                _trayIcon.ShowBalloonTip(3000, "PasteAtCursor",
                    $"{(move ? "Moved" : "Copied")} {done} item(s).", ToolTipIcon.Info);
            }
            else
            {
                _trayIcon.ShowBalloonTip(5000, "PasteAtCursor",
                    $"Done: {done} item(s), {errors.Count} error(s). {string.Join(" ", errors.Take(3))}",
                    ToolTipIcon.Error);
            }
        });
    }

    private NotifyIcon BuildTrayIcon()
    {
        var icon = new NotifyIcon
        {
            Text = "PasteAtCursor",
            Icon = SystemIcons.Application,
            Visible = true
        };

        var menu = new ContextMenuStrip();
        menu.Items.Add("Reload settings", null, (_, _) =>
        {
            Settings.Load();
            _trayIcon.ShowBalloonTip(2000, "PasteAtCursor", "Settings reloaded.", ToolTipIcon.Info);
        });
        menu.Items.Add("Open settings file", null, (_, _) =>
        {
            Settings.Load();
            Process.Start(new ProcessStartInfo(Settings.SettingsFilePath) { UseShellExecute = true });
        });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => Application.ExitThread());
        icon.ContextMenuStrip = menu;
        return icon;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }
        base.Dispose(disposing);
    }
}
