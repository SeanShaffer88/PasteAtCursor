# PasteAtCursor

Copy files in Explorer and a menu of your folders pops up at the mouse cursor. Click one (or press its number) and the files are pasted there. Cut files are moved.

Inspired by [CtxDrop](https://github.com/SeanShaffer88/CtxDrop).

Windows 10/11 x64 · installer or single portable `.exe` · current version **1.0.0** ([changelog](CHANGELOG.md), [roadmap](ROADMAP.md)) · [MIT License](LICENSE)

## Install

**Installer** (recommended): download `PasteAtCursor-v<version>-x64-Setup.exe` from [Releases](https://github.com/SeanShaffer88/PasteAtCursor/releases/latest) and run it. It installs for your account only (no admin) into `%LocalAppData%\Programs\PasteAtCursor`, adds a Start menu shortcut and an uninstaller, and offers to start PasteAtCursor at sign-in and to add it to Explorer's **Send To** menu. Upgrading or uninstalling closes the running copy first; uninstalling asks whether to delete your settings.

**Portable**: download `PasteAtCursor-<version>-win-x64.zip` or `.7z`. Both hold the same single `PasteAtCursor.exe`; put it anywhere and run it. To keep settings beside the exe instead of in `%AppData%`, create an empty file named `PasteAtCursor.portable` next to it. Release notes and `SHA256SUMS.txt` list checksums.

Windows SmartScreen may warn about an unsigned download on first run: **More info → Run anyway**.

## Using it

1. Run PasteAtCursor. It lives in the tray; there's no window.
2. Right-click the tray icon → **Open settings file** and list your folders (see [Settings](#settings)).
3. Copy or cut files or folders in Explorer (or any app that puts files on the clipboard). A menu appears at the cursor:

   - Click a folder, or press **1–9**. Arrow keys and Enter work too.
   - **Type** to filter the list by name or path; Backspace edits the filter, Esc clears it, Esc again closes the menu.
   - Your **pinned** folders come first, then the ones you used **recently**, then the rest in settings order.
   - **Manage** → **Pin to top** / **Hide** a folder, or **Show hidden destinations**.
   - The folder the items are already in, folders that don't exist and hidden folders are left out.
   - Online-only cloud files (OneDrive and similar) are flagged in the menu: Windows downloads them before they can be copied.

Copying text or images does nothing; only files and folders open the menu.

**Send To**: right-click files → **Send To → PasteAtCursor** opens the same menu for them (always a copy). Turn it on in the installer, from the tray menu (**Add to Send To menu**) or with `PasteAtCursor.exe sendto on`.

**Tray menu**: Cancel paste (while one runs), Open settings file, Reload settings, Show hidden destinations, Add to Send To menu, Start with Windows, Open log, Exit. Hovering over the tray icon shows the progress of a running paste. Big pastes (200 MB or more) say so when they start, and every paste ends with a short summary; click it to show the result in Explorer, or to open the log when something went wrong.

## Settings

`%AppData%\PasteAtCursor\settings.json` is created on first run. Comments and trailing commas are allowed. It's re-read every time the menu opens, so edits apply right away (**Reload settings** checks it on demand).

```jsonc
{
  "destinations": [
    "",                                        // empty entries are ignored
    "D:\\Archive",                             // a plain path: shown as the full path
    { "name": "Work", "path": "%USERPROFILE%\\Documents\\Work" }  // a short label; %VARIABLES% are expanded
  ],
  "theme": "system"                            // menu colors: system (follow Windows), light, dark
}
```

PasteAtCursor never writes to `settings.json` once it exists. If the file has an error, the menu shows the problem (click it to open the file), a tray notification says which line, and nothing is changed until you fix it.

What the app remembers by itself (recent, pinned and hidden folders) is kept separately in `%LocalAppData%\PasteAtCursor\state.json`, beside the log `PasteAtCursor.log`. In portable mode all three files sit next to the exe.

## What a paste does

- Each item goes to `<folder>\<name>`. Nothing is ever overwritten: a name that's taken becomes `name (1).ext`, `name (2).ext`, and so on.
- **No half-finished files.** Work is written under a temporary name (`name.pac-xxxxxxxx.partial.ext`, or `Folder.pac-xxxxxxxx.partial` for a folder) and renamed only when it's complete. A failed or canceled paste removes it; leftovers from a crash or forced exit are removed at the next start once they're a day old.
- **Free space** is checked first: if the files won't fit with 64 MB to spare, nothing is pasted and the summary says how much is needed.
- **Cut (move)**: on the same drive it's an instant rename. Across drives the items are copied first and the originals are deleted only after everything arrived. Afterwards the clipboard is cleared, as Explorer does.
- **Files in use**: a file another program has locked is left out and named in the summary instead of failing the whole folder; when moving, the original folder is then kept. Files that are open but shared (a log being written) are still copied.
- Folder links (junctions, symbolic links) inside a folder aren't followed; they're listed as left out.
- Modified and created times, and the read-only, hidden and system attributes, are kept.
- Each item succeeds or fails on its own; problems go to the summary and the log.
- Copies run in the background. **Cancel paste** in the tray menu stops at the current file and removes what it had started.

## Command line

```
PasteAtCursor.exe [--minimized]                   run in the tray (--minimized: no startup notification)
PasteAtCursor.exe <files or folders...>           show the menu for these items (what Send To runs)
PasteAtCursor.exe paste <items...> --to <folder> [--move] [--json]
                                                  paste without the menu, same rules as above
PasteAtCursor.exe autostart on|off|status         start with Windows (per user)
PasteAtCursor.exe sendto on|off|status            Explorer's Send To entry
PasteAtCursor.exe version | help
```

Exit codes: 0 ok, 1 failed (an item failed, was left incomplete, or was canceled), 2 usage, 3 not enough space. `--json` prints one object: `ok`, `exitCode`, `target`, `move`, `notEnoughSpace`, and per item `source`, `destination`, `status` (`done`, `skipped`, `partial`, `failed`, `canceled`), `message` and `leftOut`.

Only one PasteAtCursor runs per user session: a later launch hands its files to the running one over a private named pipe and exits.

## How it works

- A hidden window registers with `AddClipboardFormatListener` and reacts to `WM_CLIPBOARDUPDATE` (0x031D). No polling, no legacy clipboard-viewer chain. All clipboard access happens on the UI (STA) thread, with a short retry when another app has the clipboard open.
- Only file lists (`CF_HDROP`) open the menu. The `Preferred DropEffect` format says whether the items were cut (2 = move) or copied.
- The menu is a `ContextMenuStrip` shown at `Cursor.Position`.
- The one clipboard change PasteAtCursor makes itself (clearing it after a cut was pasted) is recognized by its sequence number and ignored.

## Limits

- Not checked on a real Windows PC yet: the keyboard filter, dark menus, Send To, OneDrive online-only files and the installer's options are covered by builds and tests but haven't been tried by hand (see [ROADMAP.md](ROADMAP.md)).
- Alternate data streams, permissions (ACLs) and folder timestamps aren't copied.
- English only.

## Build

```powershell
dotnet test PasteAtCursor.sln
dotnet build src/PasteAtCursor -c Release
./tools/package.ps1         # dist/: .zip, .7z, installer (needs 7-Zip and CrimsonInstall), checksums, release notes
python tools/make-icon.py   # regenerates the app icon (needs Pillow)
```

Requires the .NET 8 SDK (pinned in `global.json`). Version and metadata live in `Directory.Build.props`. The tests cover the UI-free core (paste engine, settings, menu order, CLI) and also run on Linux and macOS.

The installer is packed with [CrimsonInstall](https://github.com/SeanShaffer88/CrimsonInstall) (v0.10.0+) from `installer/installer.toml`. `package.ps1` uses `-CrimsonInstall <exe>`, `%CRIMSONINSTALL_EXE%`, or a sibling `..\CrimsonInstall` build, and skips the installer with a warning when none is found (`-RequireInstaller` makes that an error). A local CrimsonInstall build made without `windres` has no resource section, so add `-NoStamp`.

## Releasing

1. Move the notes in `CHANGELOG.md` under a `## [x.y.z] - date` heading, and bump `<Version>` in `Directory.Build.props`.
2. Commit, then tag and push:

   ```powershell
   git tag v1.0.0
   git push origin main v1.0.0
   ```

3. `.github/workflows/release.yml` runs the tests, builds the self-contained exe with that version, checks that both archives contain exactly `PasteAtCursor.exe` (byte-identical), builds CrimsonInstall at the ref pinned in the workflow (`CRIMSONINSTALL_REF`), packs and verifies the installer, and publishes a GitHub release with the installer, the `.zip`, the `.7z`, `SHA256SUMS.txt` and that version's changelog section. A tag with a suffix (`v1.1.0-beta.1`) becomes a pre-release.

You can also run it from the Actions tab (**Release → Run workflow**) with a version; that creates the tag at the chosen commit. Pull requests that change packaging build the same files without publishing. `.github/workflows/ci.yml` runs the tests on every push to `main` and every pull request.

## Layout

| Path | What |
| --- | --- |
| `src/PasteAtCursor/Core/` | Paste engine, settings, menu state and order, CLI, result summaries. No UI; unit-tested |
| `src/PasteAtCursor/Platform/` | Win32 calls, single instance (named pipe), console, Send To, start with Windows |
| `src/PasteAtCursor/UI/` | Tray app and clipboard listener, destination menu, light/dark theme |
| `tests/PasteAtCursor.Tests/` | xUnit tests for `Core/` |
| `installer/installer.toml` | CrimsonInstall manifest |
| `tools/` | `package.ps1` (release files), `make-icon.py` (app icon) |
