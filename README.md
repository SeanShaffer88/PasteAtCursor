# PasteAtCursor

A small Windows tray utility that watches the clipboard for copied/cut files and
pops up a floating menu at your mouse cursor listing your destination folders.
Click one to paste the items there.

Inspired by [CtxDrop](https://github.com/SeanShaffer88/CtxDrop).

## Features

- Instant reaction to copying files in Explorer (or any app that puts files on the
  clipboard) — a menu appears exactly at the mouse cursor.
- One click pastes the copied items into any of your configured destination folders;
  cut items are moved instead of copied.
- Directories are copied/moved recursively; name collisions become
  `name (1).ext`, `name (2).ext`, ...
- Runs entirely in the system tray — no main window.
- Optional silent start and auto-start with Windows.

## How it works

- Registers a Win32 clipboard format listener (`AddClipboardFormatListener`) on a
  hidden message-only window and reacts to `WM_CLIPBOARDUPDATE` (0x031D). No polling,
  no legacy clipboard-viewer chain.
- Only reacts when the clipboard contains a file drop list (`CF_HDROP`); plain text
  copies are ignored.
- Reads the `Preferred DropEffect` format: DWORD `2` means the items were cut
  (move), anything else is treated as copy.
- Shows a `ContextMenuStrip` at `Cursor.Position`. Settings are reloaded from disk
  every time the menu appears, so edits apply without restarting.
- Each item is pasted in its own try/catch; per-item errors are reported via a tray
  balloon tip. Large copies run on a background thread so the UI never blocks.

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
Only destinations that currently exist are shown in the menu, and the folder the
copied items already live in is left out. Per-item errors are also appended to
`%APPDATA%\PasteAtCursor\errors.log`.

## Command-line options

- `--minimized` (aliases `-m`, `/minimized`): start silently in the tray without the
  startup notification balloon. The app is tray-only either way; the flag only
  suppresses the "running in the tray" balloon shown on launch.
- `--autostart` / `--no-autostart`: register or remove the app from Windows startup
  (per-user `HKCU\...\Run` entry, launched with `--minimized`). Run these from the
  published exe so the registered path points at the real executable.

## Build and run

Requires the .NET 8 SDK on Windows (targets `net8.0-windows`).

```
dotnet run -c Release
```

Publish a standalone executable:

```
dotnet publish -c Release -r win-x64 --self-contained
```

The app runs in the system tray only (no main window). Right-click the tray icon
for **Reload settings**, **Open settings file**, and **Exit**.

## Install

Download `PasteAtCursor-<version>-setup.exe` from the
[Releases](../../releases) page. It installs per-user (no admin needed) into
`%LOCALAPPDATA%\Programs\PasteAtCursor`, adds a Start menu shortcut, and can
optionally start the app at sign-in. A portable zip is attached too. Uninstalling
keeps your `settings.json`.

## Tests

```
dotnet test tests/PasteAtCursor.Tests
```

The tests cover the paste engine (copy/move, recursion, name collisions, the
self-paste guard) and settings parsing. They link only the UI-free source files,
so they run on any OS.

## Releasing

CI (`.github/workflows/ci.yml`) runs the tests and builds the app on every push
to `main` and on pull requests.

To publish a release, push a version tag:

```
git tag v1.0.0
git push origin v1.0.0
```

`.github/workflows/release.yml` then runs the tests, publishes a self-contained
single-file `win-x64` build, builds the Inno Setup installer
(`installer/PasteAtCursor.iss`), and creates a GitHub release with the installer,
a portable zip and `SHA256SUMS.txt`. Tags with a suffix (e.g. `v1.1.0-beta.1`)
become prereleases. Running the workflow manually (or a PR that touches the
installer) builds the same artifacts without creating a release.

## Project layout

| File | Purpose |
| --- | --- |
| `Program.cs` | Entry point, command-line parsing, hidden-form lifetime |
| `ClipboardListenerForm.cs` | Clipboard listener, tray icon, floating menu, paste orchestration |
| `PasteEngine.cs` | Recursive copy/move and unique-name generation |
| `Settings.cs` | `settings.json` load/save with placeholder defaults |
| `AutoStart.cs` | Windows startup registration via the HKCU Run key |
| `tests/PasteAtCursor.Tests` | xUnit tests for `PasteEngine` and `Settings` |
| `installer/PasteAtCursor.iss` | Inno Setup installer script |
| `.github/workflows/` | CI and release workflows |

## Roadmap

- [ ] Custom tray icon.
- [ ] Per-destination copy/move preference instead of relying solely on the
      clipboard's drop effect.
- [ ] Keyboard shortcut to open the destination menu without copying first.
- [ ] Recent-destinations section pinned to the top of the menu.
- [ ] winget manifest.
