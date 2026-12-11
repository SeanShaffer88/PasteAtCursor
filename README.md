# PasteAtCursor

**Copy some files, and a small menu of your favorite folders pops up right where your mouse is. Click a folder, and the files go there.**

**On this page:** [Start here](#start-here) · [Guide](#help-and-reference) · [Changelog](CHANGELOG.md)

## Start here

No more opening a second Explorer window and hunting for the right folder. Copy, click, done.

Inspired by [CtxDrop](https://github.com/SeanShaffer88/CtxDrop). Free and open source ([MIT License](LICENSE)). Works on Windows 10 and 11.

## Download

Get the latest version from the [Releases page](https://github.com/SeanShaffer88/PasteAtCursor/releases/latest).

- **Installer (recommended):** `PasteAtCursor-v1.2.0-x64-Setup.exe`. Just run it. You don't need to be an administrator.
- **Portable:** `PasteAtCursor-1.2.0-win-x64.zip`. Unzip it anywhere and run `PasteAtCursor.exe`. Nothing gets installed.

> **Windows might warn you** the first time ("Windows protected your PC"). That's because the app isn't signed with a paid certificate. Use the official release and check its checksum before opening the download.

## Getting started

1. **Start PasteAtCursor.** It runs quietly in the system tray (the little icons near the clock). There's no window.
2. **Tell it your folders.** Right-click the tray icon and choose **Add folder…**, then pick the folders you paste into most often. (Or edit the settings file by hand — see [Choosing your folders](#choosing-your-folders) below.)
3. **Copy some files** in File Explorer, the usual way (Ctrl+C or right-click → Copy).
4. **A menu appears at your mouse.** Click a folder. That's it: your files are copied there.

If you **cut** the files instead (Ctrl+X), they're **moved** rather than copied.

Copying text or pictures doesn't do anything. The menu only appears when you copy files or folders.

## Help and reference

<details>
<summary>Usage and troubleshooting</summary>

## Choosing your folders

The easiest way: right-click the tray icon → **Add folder…**, pick a folder, and it's added to your list. You can add as many as you like, and the menu shows them next time you copy files.

Your list of folders also lives in a small settings file, if you prefer to edit it by hand. Right-click the tray icon → **Open settings file** to edit it. It looks like this:

```jsonc
{
  "destinations": [
    "D:\\Photos\\Inbox",
    { "name": "Work", "path": "C:\\Users\\Me\\Documents\\Work" }
  ],
  "theme": "system",
  "menuShortcut": "ctrl+alt+v"
}
```

- Put each folder in quotes, separated by commas.
- Use **two backslashes** (`\\`) wherever a path has one backslash. For example, `C:\Photos` is written `"C:\\Photos"`.
- Long paths can be given a short name, like `"Work"` above. The short name is what you'll see in the menu.
- A folder can force copy or move, whatever the clipboard says. Add `"mode": "copy"` or `"mode": "move"` to its entry, like `{ "name": "Work", "path": "C:\\Work", "mode": "copy" }`. The menu marks such folders "always copy" or "always move".
- `"theme"` sets the menu colors: `"system"` (match Windows), `"light"` or `"dark"`.
- `"menuShortcut"` sets the key that opens the menu for the current clipboard. Write modifiers and one key joined with `+`, like `"ctrl+shift+v"`. Set it to `"none"` to turn the shortcut off.

Save the file and you're done. You don't need to restart anything. The next time the menu opens, it uses your changes.

If you make a typo, PasteAtCursor tells you which line has the problem and leaves your file alone so you can fix it.

## Using the menu

- **Click** a folder, or **press its number** (1–9).
- **Shortcut:** press **Ctrl+Alt+V** to open the menu for the files on the clipboard now, without copying again. Press it again to close the menu.
- **Start typing** to narrow the list down. Backspace removes a letter; Esc clears what you typed. Press Esc again to close the menu without doing anything.
- Folders you've used **recently** move to the top.
- Want a folder to always be first? Open **Manage → Pin to top**.
- Don't want to see a folder for a while? Use **Manage → Hide**. Bring it back with **Manage → Show hidden destinations**.
- The folder your files are already in isn't shown, since pasting there would do nothing.

**Big copies** run in the background. Hover over the tray icon to see how far along it is, or right-click it and choose **Cancel paste** to stop.

When a paste finishes, a small notification tells you how it went. Click it to open the folder.

**Pasted to the wrong folder?** Right-click the tray icon and choose **Undo paste to …**. Copied files are deleted. Moved files go back to where they came from. Only the last paste can be undone.

## Send To

You can also right-click files and choose **Send To → PasteAtCursor** to get the same menu. The installer can set this up for you, or you can right-click the tray icon and choose **Add to Send To menu**.

## Your files are safe

- **Nothing is ever overwritten.** If a file with the same name is already there, the new one is saved as `name (1)`, `name (2)`, and so on.
- **No broken half-copies.** If a copy fails or you cancel it, nothing incomplete is left behind.
- **It checks for space first.** If the files won't fit, nothing is copied and you're told how much room is needed.
- **Moving is careful.** When you cut and paste, the originals are deleted only after everything has safely arrived.
- **Files that are in use** by another program are skipped and listed in the notification, instead of stopping the whole paste. When moving, the original folder is kept in that case.
- **OneDrive files** that are only stored online are flagged in the menu, because Windows has to download them first.

## Tray menu

Right-click the PasteAtCursor icon in the tray for:

- **Undo paste to …** after a paste, to take it back
- **Add folder…** to put another folder in the menu, **Open settings file** and **Reload settings**
- **Show hidden destinations**
- **Add to Send To menu**
- **Start with Windows**: start PasteAtCursor automatically when you sign in
- **Open log**: a record of what was pasted and any problems
- **Exit**

## Questions

**Where are my settings stored?**
In `%AppData%\PasteAtCursor\settings.json`. (Paste that path into Explorer's address bar to open the folder.) The list of recent, pinned and hidden folders, and the log, are in `%LocalAppData%\PasteAtCursor`.

**Can I keep everything on a USB stick?**
Yes. Use the portable version and create an empty file named `PasteAtCursor.portable` next to `PasteAtCursor.exe`. Your settings will then be saved right beside the program.

**The menu didn't appear when I copied files.**
Check that PasteAtCursor is running (look for its icon in the tray). Make sure your settings file lists at least one folder that exists. If the file has a mistake, the tray icon will tell you.

**How do I uninstall it?**
Go to Windows **Settings → Apps**, find PasteAtCursor, and click **Uninstall**. It asks whether you also want to delete your settings. For the portable version, just delete the files.

</details>

<details>
<summary>Build, tests and automation</summary>

## For developers

Building from source, the command line, how it works inside, and how releases are made: see [docs/DEVELOPING.md](docs/DEVELOPING.md). What's planned next is in [ROADMAP.md](ROADMAP.md), and what changed in each version is in [CHANGELOG.md](CHANGELOG.md).

</details>
