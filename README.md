# PasteAtCursor

A small Windows tray utility that watches the clipboard for copied/cut files and
pops up a floating menu at your mouse cursor listing your destination folders.
Click one to paste the items there.

## How it works

- Registers a Win32 clipboard format listener (`AddClipboardFormatListener`) on a
  hidden message-only window and reacts to `WM_CLIPBOARDUPDATE` (0x031D). No polling.
- Only reacts when the clipboard contains a file drop list (`CF_HDROP`); plain text
  copies are ignored.
- Reads the `Preferred DropEffect` format: DWORD `2` means the items were cut
  (move), anything else is treated as copy.
- Shows a `ContextMenuStrip` at `Cursor.Position`. Settings are reloaded from disk
  every time the menu appears, so edits apply without restarting.
- Name collisions are resolved as `name (1).ext`, `name (2).ext`, ...
- Directories are copied/moved recursively. Each item is pasted in its own
  try/catch; per-item errors are reported via a tray balloon tip. Large copies run
  on a background thread so the UI never blocks.

## Configuration

On first run the app creates:

```
%APPDATA%\PasteAtCursor\settings.json
```

```json
{
  "destinations": [
    "",
    "C:\\Example\\Paste\\Here"
  ]
}
```

Replace the entries with your own directories (the empty string is a placeholder
and is ignored). Use the tray menu → **Open settings file** to edit it. Changes
take effect the next time the menu appears (or immediately via **Reload settings**).

## Command-line options

- `--minimized` (aliases `-m`, `/minimized`): start silently in the tray without the
  startup notification balloon. The app is tray-only either way; the flag only
  suppresses the "running in the tray" balloon shown on launch.
- `--autostart` / `--no-autostart`: register or remove the app from Windows startup
  (per-user `HKCU\...\Run` entry, launched with `--minimized`). Run these from the
  published exe so the registered path points at the real executable.

## Build and run

Requires the .NET 6+ SDK on Windows.

```
dotnet run -c Release
```

Publish a standalone executable:

```
dotnet publish -c Release -r win-x64 --self-contained
```

The app runs in the system tray only (no main window). Right-click the tray icon
for **Reload settings**, **Open settings file**, and **Exit**.
