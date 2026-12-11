# Changelog

All notable changes to PasteAtCursor. Versions follow [Semantic Versioning](https://semver.org).
The release workflow copies the section matching the tag into the GitHub release notes.

## [Unreleased]

## [1.2.0] - 2026-12-11

- **Per-destination copy or move**: a destination can carry `"mode": "copy"` or `"mode": "move"` in settings.json. The folder then always copies or always moves, whatever the clipboard says. The menu marks such folders "always copy" or "always move".
- **Menu shortcut**: press Ctrl+Alt+V to open the menu for the current clipboard, without copying again. Press it again to close the menu. Change the key or turn it off with `"menuShortcut"` in settings.json. `"none"` turns it off.
- **Undo the last paste**: after a paste, the tray menu offers "Undo paste to …". Copied items are deleted. Cut items move back to where they came from. An item whose old place is taken stays where it is. The summary names it.
- **No .7z archive**: a release ships the installer and the .zip archive only. The .7z archive is removed.

## [1.1.0] - 2026-12-05

- **Add folder…** in the tray menu: pick a folder in a dialog and it's added to settings.json for you. The file's comments and formatting are kept, duplicates are reported, and a settings file with errors is never touched.

## [1.0.0]

First release.

- Copy or cut files and folders in Explorer: a menu of your folders appears at the cursor; click one to paste there. Cut items are moved.
- **Menu**: press 1–9 to pick a folder, type to filter by name or path (Backspace edits, Esc clears). Pinned folders come first, then recently used ones. **Manage** pins, hides and shows hidden folders. Light and dark menus (`"theme"`: system, light, dark).
- **Short names** for folders: `{ "name": "Work", "path": "D:\\Work" }`; plain paths still work, and `%VARIABLES%` are expanded.
- **No half-finished files**: pastes write to a temporary `*.pac-xxxxxxxx.partial` name and rename it only when complete. Failed and canceled pastes leave nothing behind; leftovers from a crash are removed at the next start once a day old.
- **Free space** is checked before pasting; nothing is pasted when the files won't fit with 64 MB to spare.
- **Locked files** inside a folder are left out and named instead of failing the whole folder; a cut then keeps the original. Files that are open but shared are copied. A cut deletes the originals only after everything arrived, and clears the clipboard afterwards, as Explorer does.
- **Online-only cloud files** (OneDrive and similar) are flagged in the menu.
- **Progress and cancel**: the tray icon shows progress; **Cancel paste** stops a running paste and removes what it started. Every paste ends with a summary.
- **settings.json errors** are reported (in the menu and as a notification naming the line) and the file is never overwritten.
- **Send To → PasteAtCursor** in Explorer, and a command line: `paste <items> --to <folder> [--move] [--json]`, `autostart on|off|status`, `sendto on|off|status`, with fixed exit codes.
- Only one copy runs per user session; later launches hand their files to it.
- **Portable mode**: a `PasteAtCursor.portable` file next to the exe keeps settings beside it. Menu state (`state.json`) and the log live in `%LocalAppData%\PasteAtCursor`.
- Installer (CrimsonInstall): per-user, no admin, optional start at sign-in and Send To entry, closes the running copy before upgrading, offers to delete settings on uninstall. Release archives (`.zip`, `.7z`) hold a single self-contained `PasteAtCursor.exe`.
