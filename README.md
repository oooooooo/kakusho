# Kakusho

A Windows port of Mac's Skitch — quick screenshots with lightweight
annotation, living in the system tray.

- Capture a selected region of the screen, now or after a 5-second delay
- Annotate it with rectangles, ellipses, arrows, freehand strokes, text,
  numbered stamps, and mosaic
- The result is on the clipboard and saved as a PNG automatically, updated
  on every edit

## Install

Grab `Kakusho-<version>-x64-setup.exe` from the
[Releases](https://github.com/oooooooo/kakusho/releases) page and run it.
It installs for the current user only (no admin prompt), starts Kakusho at
sign-in, and bundles everything it needs — no separate .NET install required.

The installer is not yet signed with a certificate from a trusted CA, so
SmartScreen will warn on first run — "詳細情報" → "実行" to proceed.

Kakusho has no main window: once running, it sits in the system tray. Only
one copy runs at a time; launching it again just tells you it's already
running.

To uninstall, use Windows Settings → Apps → Installed apps → Kakusho.

## Usage

| Action | Shortcut | Tray menu |
| --- | --- | --- |
| Capture a region now | `Ctrl+Shift+S` | 今すぐキャプチャ |
| Capture a region after 5s | `Ctrl+Shift+T` | 5秒後にキャプチャ |
| Cancel region selection | `Esc` | |
| Change shortcuts or save folder | | 設定... |
| Quit | | 終了 |

The shortcuts above are the defaults; both can be changed in Settings.
Double-clicking the tray icon also captures a region now.

### Capturing

1. Trigger a capture (hotkey or tray menu). The screen dims and the cursor
   becomes a crosshair. Further capture requests are ignored until this one
   finishes or is cancelled.
2. Drag to select a region. Releasing the mouse confirms the selection.
   - With the delayed capture, the dimmed view disappears as soon as you
     release the mouse, and a small countdown badge ticks down for 5
     seconds over the picked region. Kakusho stays out of the way during
     this time — e.g. you can open a dropdown menu in the app you're
     capturing and it will still be open when the shot is taken.
   - `Esc` cancels while the screen is dimmed, before or during the drag.
     Once the countdown has started, it can't be cancelled.
3. The editor opens with the captured image, which is already on the
   clipboard and saved to the auto-save folder.

The file name is taken from the title of the window that was in the
foreground when you triggered the capture, plus a timestamp.

### Editing

The rectangle tool is selected by default, so you can start drawing right
away.

| Icon | Tool | How |
| --- | --- | --- |
| ⬚ | Select | Drag over annotations to select them; `Shift`+click toggles one |
| ▢ | Rectangle | Drag over the image to draw an outlined box |
| ◯ | Ellipse | Drag from one corner of the oval's bounding box to the other |
| ↗ | Arrow | Drag from the tail to where the arrowhead should point |
| 〜 | Freehand | Drag to draw a smoothed pen stroke |
| A | Text | Click, type, then `Enter` to commit (`Esc` to cancel) |
| ① | Numbered stamp | Click to place the next number (1, 2, 3, …) |
| ▦ | Mosaic | Drag over the image to pixelate that area |

Every annotation stays editable after it's placed: click it to select it,
drag it to move it, or drag its bottom-right handle to resize it. Dragging
any annotation in a multi-selection moves the whole group.

The swatch rows next to the tools set:

- **Color** — for everything except mosaic. The last swatch (`…`) opens a
  full color picker.
- **Thickness** (thin/medium/thick) — for rectangles, ellipses, arrows, and
  freehand strokes.
- **Line style** (実線/点線/破線 — solid/dotted/dashed) — for rectangles,
  ellipses, and freehand strokes. Arrows are always solid.

Clicking a swatch while annotations are selected restyles them immediately.

A numbered stamp is always one more than the highest number currently on
the image, so deleting or undoing the latest stamp lets the next one reuse
its number.

> **Note on mosaic**: mosaic is fine for blurring incidental content, but
> short strings like passwords or tokens can sometimes be read back from
> pixelation. Don't rely on it for secrets, and remember that a mosaic can
> be moved like any other annotation, uncovering what's underneath.

| Action | How |
| --- | --- |
| Delete the selection | `Delete` or `Backspace` |
| Cut / copy / paste the selection | `Ctrl+X` / `Ctrl+C` / `Ctrl+V` |
| Undo | `Ctrl+Z` |
| Redo | `Ctrl+Y` or `Ctrl+Shift+Z` |
| Save (re-save to the auto-save file) | `Ctrl+S`, or the save icon |
| Save as... | `Ctrl+E` |

Cut/copy/paste of annotations works within the same editor window. Pasting
the same annotations repeatedly fans the copies out instead of stacking them
on one spot.

The menu bar above the toolbar has the same actions, plus:

- **ファイル (File)** → 読み込み...: open an existing image file in a new
  editor.
- **ファイル (File)** → 終了: close this editor (Kakusho keeps running in the
  tray).

The gear button at the right end of the toolbar opens Settings.

### Clipboard and auto-save

Every edit updates both the clipboard and the auto-saved PNG, so you can
paste or attach the latest version at any time without saving explicitly.
If the auto-save folder can't be written to (e.g. it's on a disconnected
drive), the image still goes to the clipboard, but the PNG isn't updated.

The clipboard holds the image in several forms at once, so it pastes into
browsers, chat apps, image editors, and apps that only accept a file (such
as terminal apps like Claude Code's CLI, the same way a Win+Shift+S snip
does).

The auto-save folder defaults to Documents. If your Documents folder is
synced (e.g. to OneDrive), so are your captures — pick another folder in
Settings if you don't want that.

### Settings

Open 設定... from the tray menu, or click the gear button in the editor's
toolbar.

- **Shortcuts**: click a shortcut's box and press the new key combination.
  It must include at least one of Ctrl/Alt/Shift/Win. If another app
  already uses that combination, the settings window says so right away and
  keeps the box's previous combination.
- **Auto-save folder**: change it with the 参照... (Browse) button.

Changes take effect only when you press OK (or `Enter`). キャンセル, `Esc`,
or closing the window discards them. `Tab` still moves between the boxes.

Settings are stored in `%APPDATA%\Kakusho\settings.json`.

## Development

See [DEVELOPMENT.md](DEVELOPMENT.md) for building, running, and releasing.

## License

MIT — see [LICENSE](LICENSE).
