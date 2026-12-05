# Roadmap

What's next for PasteAtCursor, roughly in priority order. Finished work moves to the [changelog](CHANGELOG.md).

## Next

- **Per-destination copy or move**: let a folder always copy (or always move), whatever the clipboard says.
- **Keyboard shortcut** to open the menu for the current clipboard without copying again.
- **Undo the last paste** from the tray menu (delete what was copied; move cut items back).

## Later

- **Translations**, following CtxDrop's `Localization/<code>.json` layout.
- **Copy permissions and alternate data streams** (NTFS) when asked to.
- **Remove the start-at-login entry on uninstall** when it was turned on from the app rather than the installer.

## Still to check by hand

These are covered by builds and tests but haven't been tried on a real Windows PC:

- Typing to filter, number keys and Esc in the menu (they rely on WinForms' menu keyboard handling).
- Dark menus on Windows 10 and 11.
- Send To with many files, and with PasteAtCursor not yet running.
- A real OneDrive online-only file in the menu and in a paste.
- A paste of a folder with a file locked by another program, and a cut across drives.
- The installer: start at sign-in, the Send To step, upgrading over a running copy, uninstall cleanup.
