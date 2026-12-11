using PasteAtCursor.Core;

namespace PasteAtCursor.UI;

/// <summary>
/// The floating menu shown at the cursor. Keys: 1–9 pick a destination, typing filters the list
/// (Backspace edits, Esc clears the filter, then closes), arrows and Enter work as in any menu.
/// </summary>
internal sealed class DestinationMenu : ContextMenuStrip
{
    readonly IReadOnlyList<string> _paths;
    readonly bool _move;
    readonly Settings _settings;
    readonly string? _warning;
    readonly AppState _state;
    readonly int _cloudOnly;
    readonly bool _dark;
    readonly List<ToolStripMenuItem> _destinationItems = new();
    string _filter = "";

    /// <summary>The user picked a destination.</summary>
    public event Action<Destination>? DestinationChosen;
    public event Action? OpenSettingsRequested;
    /// <summary>Pinning or hiding changed the list; show the menu again with the new order.</summary>
    public event Action? ReopenRequested;

    public DestinationMenu(IReadOnlyList<string> paths, bool move, Settings settings, string? warning,
        AppState state, int cloudOnly, bool dark)
    {
        _paths = paths;
        _move = move;
        _settings = settings;
        _warning = warning;
        _state = state;
        _cloudOnly = cloudOnly;
        _dark = dark;
        ShowItemToolTips = true;
        ShowCheckMargin = false;
        ShowImageMargin = false;
        Rebuild();
    }

    static string Escape(string text) => text.Replace("&", "&&");

    void Rebuild()
    {
        SuspendLayout();
        var old = Items.Cast<ToolStripItem>().ToList();
        Items.Clear();
        foreach (var item in old)
        {
            item.Dispose();
        }
        _destinationItems.Clear();

        Items.Add(new ToolStripMenuItem(MenuModel.Header(_paths.Count, _move)) { Enabled = false });
        if (_cloudOnly > 0)
        {
            Items.Add(new ToolStripMenuItem(
                $"{_cloudOnly} online-only {(_cloudOnly == 1 ? "item" : "items")}: Windows downloads them first") { Enabled = false });
        }
        if (_warning is not null)
        {
            var warn = new ToolStripMenuItem("⚠ " + Escape(_warning)) { ToolTipText = "Click to open settings.json" };
            warn.Click += (_, _) => OpenSettingsRequested?.Invoke();
            Items.Add(warn);
        }
        if (_filter.Length > 0)
        {
            Items.Add(new ToolStripMenuItem($"Filter: {Escape(_filter)}   (Backspace edits, Esc clears)") { Enabled = false });
        }
        Items.Add(new ToolStripSeparator());

        var entries = MenuModel.Build(_settings.Destinations, _state, _paths, _filter, Directory.Exists);
        if (entries.Count == 0)
        {
            var why = _filter.Length > 0 ? "No destination matches the filter"
                : _settings.Destinations.Count == 0 ? "No destinations yet: right-click the tray icon and choose \u201cAdd folder\u2026\u201d"
                : "No destination available (missing, hidden, or where the items already are)";
            Items.Add(new ToolStripMenuItem(why) { Enabled = false });
        }
        for (int i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            var number = i < 9 ? $"{i + 1}   " : "     ";
            var tags = new List<string>();
            if (entry.Destination.ModeLabel is not null)
            {
                tags.Add(entry.Destination.ModeLabel);
            }
            if (entry.Tag == EntryTag.Pinned)
            {
                tags.Add("pinned");
            }
            else if (entry.Tag == EntryTag.Recent)
            {
                tags.Add("recent");
            }
            var item = new ToolStripMenuItem(number + Escape(entry.Destination.Label))
            {
                ToolTipText = entry.Destination.Name is null ? null : entry.Destination.Path,
                ShortcutKeyDisplayString = tags.Count > 0 ? string.Join(" · ", tags) : null
            };
            var dest = entry.Destination;
            item.Click += (_, _) => DestinationChosen?.Invoke(dest);
            Items.Add(item);
            _destinationItems.Add(item);
        }

        Items.Add(new ToolStripSeparator());
        Items.Add(BuildManageMenu());

        Theme.Apply(this, _dark);
        ResumeLayout();
        if (_destinationItems.Count > 0 && Visible)
        {
            _destinationItems[0].Select();
        }
    }

    ToolStripMenuItem BuildManageMenu()
    {
        var manage = new ToolStripMenuItem("Manage");
        var all = _settings.Destinations;

        var pin = new ToolStripMenuItem("Pin to top");
        var hide = new ToolStripMenuItem("Hide");
        foreach (var d in all)
        {
            var path = d.Path;
            if (!_state.IsHidden(path))
            {
                var p = new ToolStripMenuItem(Escape(d.Label)) { Checked = _state.IsPinned(path) };
                p.Click += (_, _) => Change(() => _state.SetPinned(path, !_state.IsPinned(path)));
                pin.DropDownItems.Add(p);
            }
            var h = new ToolStripMenuItem(Escape(d.Label)) { Checked = _state.IsHidden(path) };
            h.Click += (_, _) => Change(() => _state.SetHidden(path, !_state.IsHidden(path)));
            hide.DropDownItems.Add(h);
        }
        pin.Enabled = pin.DropDownItems.Count > 0;
        hide.Enabled = hide.DropDownItems.Count > 0;
        manage.DropDownItems.Add(pin);
        manage.DropDownItems.Add(hide);

        int hidden = all.Count(d => _state.IsHidden(d.Path));
        if (hidden > 0)
        {
            var show = new ToolStripMenuItem($"Show hidden destinations ({hidden})");
            show.Click += (_, _) => Change(_state.ShowAllHidden);
            manage.DropDownItems.Add(show);
        }
        manage.DropDownItems.Add(new ToolStripSeparator());
        var open = new ToolStripMenuItem("Open settings file");
        open.Click += (_, _) => OpenSettingsRequested?.Invoke();
        manage.DropDownItems.Add(open);
        return manage;
    }

    void Change(Action change)
    {
        change();
        _state.Save();
        ReopenRequested?.Invoke();
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        if (_destinationItems.Count > 0)
        {
            _destinationItems[0].Select();
        }
    }

    protected override bool ProcessDialogChar(char charCode)
    {
        if (char.IsControl(charCode))
        {
            return base.ProcessDialogChar(charCode);
        }
        if (_filter.Length == 0 && charCode is >= '1' and <= '9')
        {
            int index = charCode - '1';
            if (index < _destinationItems.Count)
            {
                var item = _destinationItems[index];
                Close(ToolStripDropDownCloseReason.ItemClicked);
                item.PerformClick();
            }
            return true;
        }
        if (_filter.Length == 0 && charCode == ' ')
        {
            return base.ProcessDialogChar(charCode);
        }
        _filter += charCode;
        Rebuild();
        return true;
    }

    protected override bool ProcessDialogKey(Keys keyData)
    {
        if (_filter.Length > 0 && keyData == Keys.Back)
        {
            _filter = _filter[..^1];
            Rebuild();
            return true;
        }
        if (_filter.Length > 0 && keyData == Keys.Escape)
        {
            _filter = "";
            Rebuild();
            return true;
        }
        return base.ProcessDialogKey(keyData);
    }
}
