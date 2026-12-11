using System.Runtime.InteropServices;
using PasteAtCursor.Core;
using PasteAtCursor.Platform;

namespace PasteAtCursor.UI;

/// <summary>
/// The hidden window that listens to the clipboard (AddClipboardFormatListener / WM_CLIPBOARDUPDATE, no polling)
/// and owns the tray icon. It is never shown and lives as long as the app.
/// </summary>
public sealed class TrayApp : Form
{
    const int DropEffectMove = 2;
    const int ClipboardReadAttempts = 3;
    const int ClipboardRetryDelayMs = 50;
    const long AnnounceBytes = 200L * 1024 * 1024;
    const int MenuHotkeyId = 1;
    const uint ModNoRepeat = 0x4000;

    readonly NotifyIcon _tray;
    readonly ContextMenuStrip _trayMenu;
    readonly ToolStripMenuItem _cancelItem, _undoItem, _showHiddenItem, _sendToItem, _autoStartItem;
    readonly bool _startMinimized;
    readonly IReadOnlyList<string>? _initialFiles;
    readonly AppState _state = AppState.Load();
    readonly List<Job> _jobs = new();

    DestinationMenu? _menu;
    string? _lastWarning;
    Action? _balloonClick;

    // The menu shortcut, registered from settings. _hotkeyText is the settings text it was
    // registered from, so a settings edit is picked up the next time the menu opens.
    string? _hotkeyText;
    bool _hotkeyRegistered;

    // Guard against reacting to our own clipboard changes: the only one we make is clearing the clipboard after
    // a cut has been pasted (as Explorer does). WM_CLIPBOARDUPDATE arrives later, so compare sequence numbers.
    uint _ownClipboardSequence;

    sealed class Job
    {
        public required string TargetLabel { get; init; }
        public required bool Move { get; init; }
        public CancellationTokenSource Cancel { get; } = new();
        public Task? Task { get; set; }
        public PasteProgress? Last { get; set; }
        public bool Announced { get; set; }
    }

    public TrayApp(bool startMinimized, IReadOnlyList<string>? initialFiles)
    {
        _startMinimized = startMinimized;
        _initialFiles = initialFiles;
        Text = AppPaths.AppName;
        ShowInTaskbar = false;
        FormBorderStyle = FormBorderStyle.FixedToolWindow;
        WindowState = FormWindowState.Minimized;

        _cancelItem = new ToolStripMenuItem("Cancel paste", null, (_, _) => CancelAll());
        _undoItem = new ToolStripMenuItem("Undo last paste", null, (_, _) => UndoLastPaste());
        _showHiddenItem = new ToolStripMenuItem("Show hidden destinations", null, (_, _) => { _state.ShowAllHidden(); _state.Save(); });
        _sendToItem = new ToolStripMenuItem("Add to Send To menu", null, (_, _) => ToggleSendTo());
        _autoStartItem = new ToolStripMenuItem("Start with Windows", null, (_, _) => ToggleAutoStart());
        _trayMenu = BuildTrayMenu();
        _tray = new NotifyIcon
        {
            Text = AppPaths.AppName,
            Icon = LoadIcon(),
            ContextMenuStrip = _trayMenu,
            Visible = true
        };
        _tray.BalloonTipClicked += (_, _) => _balloonClick?.Invoke();
        _tray.BalloonTipClosed += (_, _) => _balloonClick = null;
    }

    static Icon LoadIcon()
    {
        try
        {
            using var stream = typeof(TrayApp).Assembly.GetManifestResourceStream("PasteAtCursor.ico");
            if (stream is not null)
            {
                return new Icon(stream, SystemInformation.SmallIconSize);
            }
        }
        catch (Exception ex)
        {
            Log.Error("Couldn't load the tray icon", ex);
        }
        return SystemIcons.Application;
    }

    // ---- lifetime -------------------------------------------------------------------------------------------

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.AddClipboardFormatListener(Handle);
        Log.Info($"Started (version {Program.Version}{(AppPaths.Portable ? ", portable" : "")}).");

        var (settings, warning) = SettingsStore.Load();
        NotifyWarning(warning);
        RefreshMenuHotkey(settings);
        if (!_startMinimized && warning is null)
        {
            Balloon("PasteAtCursor", "Running in the tray. Copy files in Explorer to get the paste menu.", false);
        }

        // Leftovers from a crash or forced exit, once they're a day old.
        var folders = settings.Destinations.Select(d => d.Path).ToList();
        Task.Run(() => PasteEngine.SweepPartials(folders, TimeSpan.FromDays(1)));

        if (_initialFiles is { Count: > 0 })
        {
            BeginInvoke(() => ShowMenuFor(_initialFiles, move: false));
        }
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        if (_hotkeyRegistered)
        {
            Native.UnregisterHotKey(Handle, MenuHotkeyId);
            _hotkeyRegistered = false;
        }
        Native.RemoveClipboardFormatListener(Handle);
        base.OnHandleDestroyed(e);
    }

    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case Native.WM_CLIPBOARDUPDATE:
                if (Native.GetClipboardSequenceNumber() != _ownClipboardSequence)
                {
                    OnClipboardChanged();
                }
                break;
            case Native.WM_HOTKEY:
                if ((int)m.WParam == MenuHotkeyId)
                {
                    OnMenuHotkey();
                }
                break;
            case Native.WM_CLOSE:
                // The installer closes running copies this way before upgrading or uninstalling.
                Exit(ask: false);
                return;
        }
        base.WndProc(ref m);
    }

    /// <summary>Arguments from a later launch (Send To, a drop on the exe). Called on the pipe thread.</summary>
    public bool HandleForwarded(string[] args)
    {
        if (!IsHandleCreated)
        {
            return false;
        }
        var cmd = Cli.Parse(args);
        BeginInvoke(() =>
        {
            if (cmd.Kind == CommandKind.ShowMenu)
            {
                ShowMenuFor(cmd.Files, move: false);
            }
            else
            {
                Balloon("PasteAtCursor", "Already running in the tray.", false);
            }
        });
        return true;
    }

    // ---- clipboard ------------------------------------------------------------------------------------------

    void OnClipboardChanged()
    {
        if (_menu is not null)
        {
            return;
        }
        ShowMenuForClipboard();
    }

    /// <summary>Shows the menu for the files on the clipboard as it is now, without a new copy.</summary>
    void ShowMenuForClipboard()
    {
        List<string> paths;
        bool move;
        try
        {
            (paths, move) = ReadClipboardWithRetry();
        }
        catch (ExternalException ex)
        {
            Log.Error("Couldn't read the clipboard", ex);
            return;
        }

        if (paths.Count > 0)
        {
            ShowMenuFor(paths, move);
        }
    }

    // ---- menu shortcut --------------------------------------------------------------------------------------

    /// <summary>The shortcut toggles the menu: open for the current clipboard, or close when open.</summary>
    void OnMenuHotkey()
    {
        if (_menu is not null)
        {
            _menu.Close();
            return;
        }
        ShowMenuForClipboard();
    }

    /// <summary>
    /// Registers the menu shortcut from settings. Called at start and whenever the menu opens,
    /// so an edit to settings.json takes effect without a restart.
    /// </summary>
    void RefreshMenuHotkey(Settings settings)
    {
        if (string.Equals(settings.MenuShortcut, _hotkeyText, StringComparison.Ordinal))
        {
            return;
        }
        if (_hotkeyRegistered)
        {
            Native.UnregisterHotKey(Handle, MenuHotkeyId);
            _hotkeyRegistered = false;
        }
        _hotkeyText = settings.MenuShortcut;

        if (HotkeyGesture.IsDisabled(_hotkeyText))
        {
            return;
        }
        if (!HotkeyGesture.TryParse(_hotkeyText, out var gesture) || gesture is null)
        {
            Log.Error($"The menu shortcut \"{_hotkeyText}\" in settings.json isn't a valid shortcut; no shortcut was set.");
            Balloon("Check settings.json", $"The menu shortcut \"{_hotkeyText}\" isn't valid. Click to open settings.", true, OpenSettingsFile);
            return;
        }
        var modifiers = (uint)gesture.Modifiers | ModNoRepeat;
        if (Native.RegisterHotKey(Handle, MenuHotkeyId, modifiers, (uint)gesture.VirtualKey))
        {
            _hotkeyRegistered = true;
            Log.Info($"Menu shortcut is {gesture.Display}.");
        }
        else
        {
            Log.Error($"Couldn't register the menu shortcut {gesture.Display}; another program may use it.");
            Balloon("PasteAtCursor", $"The menu shortcut {gesture.Display} is used by another program.", true);
        }
    }

    static (List<string> Paths, bool Move) ReadClipboardWithRetry()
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

    static bool IsCutOperation()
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

    /// <summary>After a cut was pasted, clear the clipboard (as Explorer does) if it still holds those items.</summary>
    void ClearClipboardIfStill(IReadOnlyList<string> paths)
    {
        try
        {
            if (!Clipboard.ContainsFileDropList() || !IsCutOperation())
            {
                return;
            }
            var current = Clipboard.GetFileDropList().Cast<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (current.SetEquals(paths))
            {
                Clipboard.Clear();
                _ownClipboardSequence = Native.GetClipboardSequenceNumber();
            }
        }
        catch (ExternalException)
        {
            // Someone else has the clipboard open; leave it.
        }
    }

    // ---- menu -----------------------------------------------------------------------------------------------

    void ShowMenuFor(IReadOnlyList<string> paths, bool move, Point? at = null)
    {
        if (_menu is not null)
        {
            _menu.Close();
        }

        // Settings are reloaded every time so edits apply without a restart.
        var (settings, warning) = SettingsStore.Load();
        NotifyWarning(warning);
        RefreshMenuHotkey(settings);

        var menu = new DestinationMenu(paths, move, settings, warning, _state,
            PasteEngine.CountCloudOnly(paths), Theme.IsDark(settings.Theme));
        var location = at ?? Cursor.Position;
        menu.DestinationChosen += d => StartPaste(paths, move, d);
        menu.OpenSettingsRequested += OpenSettingsFile;
        menu.ReopenRequested += () => BeginInvoke(() => ShowMenuFor(paths, move, location));
        menu.Closed += (_, _) =>
        {
            if (ReferenceEquals(_menu, menu))
            {
                _menu = null;
            }
            BeginInvoke(menu.Dispose); // after any click handler has run
        };

        _menu = menu;
        // A tray app must own the foreground, or the menu won't close when the user clicks elsewhere.
        Native.SetForegroundWindow(Handle);
        menu.Show(location);
    }

    // ---- pasting --------------------------------------------------------------------------------------------

    void StartPaste(IReadOnlyList<string> paths, bool move, Destination destination)
    {
        _state.MarkUsed(destination.Path);
        _state.Save();

        // A destination can force copy or move, whatever the clipboard says.
        move = destination.EffectiveMove(move);
        var job = new Job { TargetLabel = destination.Label, Move = move };
        _jobs.Add(job);
        var progress = new Progress<PasteProgress>(p =>
        {
            job.Last = p;
            if (!job.Announced && p.BytesTotal >= AnnounceBytes)
            {
                job.Announced = true;
                Balloon("PasteAtCursor",
                    $"{(move ? "Moving" : "Copying")} {Paths.FormatBytes(p.BytesTotal)} to {destination.Label}. Right-click the tray icon to cancel.", false);
            }
            UpdateTrayText();
        });

        var snapshot = paths.ToList();
        var token = job.Cancel.Token;
        job.Task = Task.Run(() => PasteEngine.Run(snapshot, destination.Path, move, progress, token))
            .ContinueWith(t => BeginInvoke(() => Finish(job, t, snapshot)), TaskScheduler.Default);
        UpdateTrayText();
    }

    void Finish(Job job, Task<PasteResult> task, List<string> paths)
    {
        _jobs.Remove(job);
        job.Cancel.Dispose();
        UpdateTrayText();

        if (task.IsFaulted)
        {
            var ex = task.Exception!.GetBaseException();
            Log.Error($"Paste to {job.TargetLabel} failed", ex);
            Balloon("Paste failed", $"{job.TargetLabel}: {ex.Message}", true, () => OpenLog());
            return;
        }

        var result = task.Result;
        foreach (var item in result.Items.Where(i => i.Status is ItemStatus.Failed or ItemStatus.Partial))
        {
            Log.Error($"{item.Source} -> {result.TargetDir}: {item.Status}: {item.Message}"
                + (item.LeftOut.Count > 0 ? $" Left out: {string.Join(", ", item.LeftOut)}" : ""));
        }
        Log.Info($"{(result.Move ? "Moved" : "Copied")} to {result.TargetDir}: "
            + string.Join(", ", result.Items.GroupBy(i => i.Status).Select(g => $"{g.Count()} {g.Key.ToString().ToLowerInvariant()}")));

        if (result.Items.Any(i => i.Status == ItemStatus.Done && i.Destination is not null))
        {
            _state.RecordPaste(result, job.TargetLabel);
            _state.Save();
        }

        if (result.Move && result.Ok)
        {
            ClearClipboardIfStill(paths);
        }

        var report = Report.Summarize(result, job.TargetLabel);
        Action? onClick = report.IsError ? () => OpenLog() : null;
        var firstDone = result.Items.FirstOrDefault(i => i.Destination is not null)?.Destination;
        if (!report.IsError && firstDone is not null)
        {
            onClick = () => ShellOps.Reveal(firstDone);
        }
        Balloon(report.Title, report.Text, report.IsError, onClick);
    }

    void UpdateTrayText()
    {
        _cancelItem.Visible = _jobs.Count > 0;
        string text = AppPaths.AppName;
        if (_jobs.Count == 1 && _jobs[0].Last is { BytesTotal: > 0 } p)
        {
            var pct = (int)(100 * p.BytesDone / p.BytesTotal);
            text = $"{(_jobs[0].Move ? "Moving" : "Copying")} {pct}% ({p.ItemsDone}/{p.ItemsTotal}) to {_jobs[0].TargetLabel}";
        }
        else if (_jobs.Count > 0)
        {
            text = $"{AppPaths.AppName}: {_jobs.Count} pastes running";
        }
        _tray.Text = text.Length > 127 ? text[..126] + "…" : text;
    }

    void CancelAll()
    {
        foreach (var job in _jobs)
        {
            try { job.Cancel.Cancel(); } catch (ObjectDisposedException) { }
        }
    }

    // ---- undo -----------------------------------------------------------------------------------------------

    /// <summary>Tray menu: take back the last paste. Copied items are deleted; cut items go back.</summary>
    void UndoLastPaste()
    {
        var last = _state.LastPaste;
        if (last is null)
        {
            return;
        }
        // One level of undo: the record goes first, so it can't be undone twice.
        _state.ClearLastPaste();
        _state.Save();

        var paste = last.ToResult();
        Task.Run(() => UndoEngine.Run(paste))
            .ContinueWith(t => BeginInvoke(() => FinishUndo(last, t)), TaskScheduler.Default);
    }

    void FinishUndo(LastPaste last, Task<UndoResult> task)
    {
        if (task.IsFaulted)
        {
            var ex = task.Exception!.GetBaseException();
            Log.Error("Undo failed", ex);
            Balloon("Undo failed", ex.Message, true, () => OpenLog());
            return;
        }

        var result = task.Result;
        foreach (var item in result.Items.Where(i => i.Status is ItemStatus.Failed or ItemStatus.Partial))
        {
            Log.Error($"Undo {item.PastedPath}: {item.Status}: {item.Message}");
        }
        Log.Info($"Undo of the paste to {last.TargetDir}: "
            + string.Join(", ", result.Items.GroupBy(i => i.Status).Select(g => $"{g.Count()} {g.Key.ToString().ToLowerInvariant()}")));

        var report = Report.SummarizeUndo(result, last.TargetLabel);
        Balloon(report.Title, report.Text, report.IsError, report.IsError ? () => OpenLog() : null);
    }

    // ---- tray menu ------------------------------------------------------------------------------------------

    ContextMenuStrip BuildTrayMenu()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add(_cancelItem);
        menu.Items.Add(_undoItem);
        menu.Items.Add("Add folder\u2026", null, (_, _) => AddFolder());
        menu.Items.Add("Open settings file", null, (_, _) => OpenSettingsFile());
        menu.Items.Add("Reload settings", null, (_, _) => ReloadSettings());
        menu.Items.Add(_showHiddenItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_sendToItem);
        menu.Items.Add(_autoStartItem);
        menu.Items.Add("Open log", null, (_, _) => OpenLog());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => Exit(ask: true));
        _cancelItem.Visible = false;
        _undoItem.Visible = false;

        menu.Opening += (_, _) =>
        {
            var (settings, _) = SettingsStore.Load();
            _undoItem.Visible = _state.LastPaste is not null;
            if (_state.LastPaste is not null)
            {
                _undoItem.Text = $"Undo paste to {_state.LastPaste.TargetLabel}";
            }
            int hidden = settings.Destinations.Count(d => _state.IsHidden(d.Path));
            _showHiddenItem.Visible = hidden > 0;
            _showHiddenItem.Text = $"Show hidden destinations ({hidden})";
            _sendToItem.Checked = Safe(() => ShellOps.SendToEnabled);
            _autoStartItem.Checked = Safe(AutoStart.IsEnabled);
            Theme.Apply(menu, Theme.IsDark(settings.Theme));
        };
        return menu;
    }

    static bool Safe(Func<bool> check)
    {
        try { return check(); } catch { return false; }
    }

    void ReloadSettings()
    {
        var (settings, warning) = SettingsStore.Load();
        _lastWarning = null;
        if (!NotifyWarning(warning))
        {
            var n = settings.Destinations.Count;
            Balloon("PasteAtCursor", $"Settings reloaded: {n} {(n == 1 ? "destination" : "destinations")}.", false);
        }
    }

    /// <summary>Shows a settings problem once (until it changes). Returns true when there is one.</summary>
    bool NotifyWarning(string? warning)
    {
        if (warning is null)
        {
            _lastWarning = null;
            return false;
        }
        if (warning != _lastWarning)
        {
            _lastWarning = warning;
            Balloon("Check settings.json", warning + " Click to open it.", true, OpenSettingsFile);
        }
        return true;
    }

    /// <summary>Tray menu: pick a folder in a dialog and add it to settings.json.</summary>
    void AddFolder()
    {
        SettingsStore.Load(); // creates it on first use
        using var dialog = new FolderBrowserDialog
        {
            Description = "Choose a folder to add to the paste menu",
            UseDescriptionForTitle = true
        };
        var (settings, _) = SettingsStore.Load();
        var startAt = settings.Destinations.Select(d => d.Path).FirstOrDefault(Directory.Exists);
        if (startAt is not null)
        {
            dialog.SelectedPath = startAt;
        }
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }
        var folder = dialog.SelectedPath;
        var (result, detail) = SettingsEditor.AddFolder(folder, settingsPath: AppPaths.SettingsFile);
        switch (result)
        {
            case AddFolderResult.Added:
                Balloon("PasteAtCursor", $"Added {folder}. It appears in the menu the next time you copy files.", false);
                break;
            case AddFolderResult.AlreadyListed:
                Balloon("PasteAtCursor", $"{folder} is already in your folders.", false);
                break;
            case AddFolderResult.InvalidFile:
                Balloon("Check settings.json", detail ?? "settings.json has an error.", true, OpenSettingsFile);
                break;
            default:
                Log.Error($"Couldn't add {folder} to settings.json: {detail}");
                Balloon("PasteAtCursor", $"Couldn't add the folder: {detail}", true, OpenSettingsFile);
                break;
        }
    }

    void OpenSettingsFile()
    {
        SettingsStore.Load(); // creates it on first use
        var path = AppPaths.SettingsFile;
        try
        {
            ShellOps.Open(path);
        }
        catch (Exception)
        {
            // No program is associated with .json: fall back to Notepad.
            try { ShellOps.OpenInNotepad(path); }
            catch (Exception ex) { Log.Error("Couldn't open settings.json", ex); }
        }
    }

    void OpenLog()
    {
        var path = AppPaths.LogFile;
        if (!File.Exists(path))
        {
            Log.Info("Log opened.");
        }
        try { ShellOps.OpenInNotepad(path); }
        catch (Exception ex) { Log.Error("Couldn't open the log", ex); }
    }

    void ToggleSendTo()
    {
        try
        {
            if (ShellOps.SendToEnabled) ShellOps.DisableSendTo();
            else ShellOps.EnableSendTo();
        }
        catch (Exception ex)
        {
            Log.Error("Send To shortcut", ex);
            Balloon("PasteAtCursor", $"Couldn't change the Send To menu: {ex.Message}", true);
        }
    }

    void ToggleAutoStart()
    {
        try
        {
            if (AutoStart.IsEnabled()) AutoStart.Disable();
            else AutoStart.Enable();
        }
        catch (Exception ex)
        {
            Log.Error("Start with Windows", ex);
            Balloon("PasteAtCursor", $"Couldn't change start with Windows: {ex.Message}", true);
        }
    }

    void Balloon(string title, string text, bool error, Action? onClick = null)
    {
        _balloonClick = onClick;
        _tray.ShowBalloonTip(error ? 6000 : 3000, title, text, error ? ToolTipIcon.Warning : ToolTipIcon.Info);
    }

    void Exit(bool ask)
    {
        if (_jobs.Count > 0)
        {
            if (ask && MessageBox.Show("A paste is still running. Cancel it and exit?", AppPaths.AppName,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }
            CancelAll();
            // Give the paste a moment to remove its partial output.
            var tasks = _jobs.Select(j => j.Task).OfType<Task>().ToArray();
            try { Task.WaitAll(tasks, TimeSpan.FromSeconds(5)); } catch (AggregateException) { }
        }
        Log.Info("Exiting.");
        Application.ExitThread();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _tray.Visible = false;
            _tray.Dispose();
            _trayMenu.Dispose();
            _menu?.Dispose();
        }
        base.Dispose(disposing);
    }
}
