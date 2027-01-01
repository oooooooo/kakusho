# Kakusho

English | [日本語](README.ja.md)

A Windows tray app for quick screenshots with annotation, inspired by
Skitch.

## Install

Run `Kakusho-<version>-x64-setup.exe` from
[Releases](https://github.com/oooooooo/kakusho/releases). It installs for the
current user without admin rights, needs nothing else, and starts Kakusho at
sign-in unless you untick that option.

## Usage

Kakusho has no main window; everything starts from the tray icon. Its menus
and dialogs are in Japanese on a Japanese Windows, and in English otherwise.

| Action | Default shortcut | Tray menu |
| --- | --- | --- |
| Capture a region | `Ctrl+Shift+S` | Capture now (or double-click) |
| Capture a region 5 s later | `Ctrl+Shift+T` | Capture in 5 seconds |

For the delayed capture, select the region first; the shot is taken 5
seconds later, so you can open a menu or hover over something meanwhile.

The editor opens with the capture. Annotations can be moved and resized
(bottom-right handle) until you close the editor.

- **No need to save**: from the moment the editor opens, the image is on the
  clipboard and saved as a PNG, and both are updated on every edit. The file
  goes to Documents by default, named after the captured window's title and
  the time. If Documents is synced to OneDrive, so are your captures. If the
  file can't be saved, the editor says so at the bottom. If another app is
  using the clipboard and the image can't be copied, a "Copy image" button
  appears there.
- `Ctrl+S` re-saves that file; `Ctrl+E` saves a copy elsewhere.
- The clipboard also carries the file itself, so apps that only accept a
  pasted file (e.g. Claude Code's CLI) work too.
- Mosaic only hides things loosely: moving it reveals what's underneath, and
  short text such as passwords can sometimes be read back from the pixels.

## Settings

Change the shortcuts and the save folder from the tray's Settings... or the
editor's gear button. Settings are stored in
`%APPDATA%\Kakusho\settings.json`.

## Known limitations

- Kakusho isn't code-signed yet. SmartScreen warns on first run (choose
  "More info" → "Run anyway"), and Smart App Control, if turned on, may block
  it outright.
- Screen readers can't use the editor's tool buttons yet.
- With monitors at different display scaling, the captured area may be
  slightly off from the selection.

## Development

See [DEVELOPMENT.md](DEVELOPMENT.md).

## License

MIT — see [LICENSE](LICENSE).
