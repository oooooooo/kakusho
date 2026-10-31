# Kakusho

A Windows port of Mac's Skitch — quick screenshots with lightweight
annotation, built as a system-tray WPF app.

## MVP

- Screenshot a selected region of the screen
- Timer capture: select a region, then capture it 5 seconds later
- Screenshot editing
  - Rectangle annotation
  - Mosaic/pixelation over a selected area
- Captured/edited image is copied to the clipboard as PNG
- `Ctrl+S` or `Ctrl+E` to save to a file

## Install

Grab `Kakusho-<version>-x64-setup.exe` from the
[Releases](https://github.com/oooooooo/kakusho/releases) page. It's a per-user
install (no admin prompt), registers Kakusho to start at sign-in, and bundles
the .NET runtime, so nothing else is needed.

The installer is not yet signed with a certificate from a trusted CA, so
SmartScreen will warn on first run — "詳細情報" → "実行" to proceed.

`packaging/winget/` holds the manifests for publishing to
`winget install oooooooo.Kakusho`; see the README there for the submission flow.

## Project layout

- `Kakusho.slnx` — solution file
- `src/Kakusho/` — WPF app (`net10.0-windows`)
- `test/Kakusho.Tests/` — xunit tests (arrow annotation geometry, paste-cascade offsets, hotkey settings)

## Build & run

Requires the .NET SDK (10.0+) with the Windows Desktop workload, so this must
be built and run on Windows itself (not inside WSL/Linux). If you're working
from WSL, the repo is reachable from Windows over its UNC path and builds/runs
fine directly from there:

```powershell
dotnet build "\\wsl.localhost\<distro>\path\to\kakusho\Kakusho.slnx"
dotnet run --project "\\wsl.localhost\<distro>\path\to\kakusho\src\Kakusho\Kakusho.csproj"
```

Or, from a plain Windows checkout:

```powershell
cd path\to\kakusho
dotnet build Kakusho.slnx
dotnet run --project src\Kakusho\Kakusho.csproj
```

The app has no main window — it starts directly in the system tray.

If Windows Smart App Control blocks `Kakusho.exe` from launching (even a
signed build — the block can happen regardless, see `CLAUDE.md`), the fix
that has worked in practice is re-running the self-signing script once from
an **elevated** PowerShell window:

```powershell
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass
C:\kakusho-local\scripts\Sign-Kakusho.ps1
```

(adjust the path if your local build mirror isn't at `C:\kakusho-local`).
Then launch `Kakusho.exe` again. See the "Self-signing as a partial
workaround" section in `CLAUDE.md` for the one-time prerequisite setup and
more background.

## Autostart from a local build

The released installer already registers autostart, so this section is only
for running a build of your own.

Kakusho is a windowless tray app, but a process started from a shell is still
a child of that shell — launching it from Windows Terminal (or from WSL via
interop) means it dies when that terminal closes. To have it start at logon
and stay up on its own:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts\Install-Kakusho.ps1
```

This copies the build output into `%LOCALAPPDATA%\Programs\Kakusho` and puts a
shortcut to it in the current user's Startup folder (no elevation needed —
both locations are per-user). It installs a *copy* rather than pointing the
shortcut at the build folder on purpose: a running instance locks
`Kakusho.exe`, which would break the next `dotnet build`. Pass
`-BuildOutput <dir>` if your build output isn't at the default
`C:\kakusho-local\src\Kakusho\bin\Debug\net10.0-windows`.

Re-run the same command to update the installed copy after a rebuild, or
`-Uninstall` to stop it, remove the shortcut, and delete the install folder.

Note that the installed copy and a dev build can run at the same time; the
second one to start will fail to register the global hotkeys (it shows a tray
balloon saying so). Exit the installed instance from its tray icon while
working on the app, or run `-Uninstall`.

## Usage

| Action | Shortcut / control |
| --- | --- |
| Capture a selected region now | `Ctrl+Shift+S` by default, or tray icon → "Capture now" |
| Capture a selected region after a 5s delay | `Ctrl+Shift+T` by default, or tray icon → "Capture in 5s" |
| Cancel region selection | `Esc` |
| Change either shortcut, or the auto-save folder | Tray icon → "Settings..." |
| Quit the app | Tray icon → "Exit" |

**Changing shortcuts**: open the tray menu's "Settings..." window, click into
either shortcut's box, and press the new key combination (it must include at
least one of Ctrl/Alt/Shift/Win — a bare key would fire on every keystroke
system-wide). The app tries to register it immediately: if another
application already owns that combination (or it collides with the other
Kakusho shortcut), registration fails and the previous shortcut is kept
working, with an error shown in the window. Settings persist to
`%APPDATA%\Kakusho\settings.json`.

**Auto-save folder**: every capture is automatically saved as a PNG into a
configurable folder (Documents by default), and re-saved to the same path on
every edit — no explicit save action needed. Change it from the "Settings..."
window's "参照..." (Browse) button. This is also the file the clipboard's
file-drop entry points at — see "Clipboard format" below.

**Capture flow**

1. Trigger a capture (hotkey or tray menu). The screen dims and the cursor
   becomes a crosshair.
2. Drag to select a region. Releasing the mouse confirms the selection.
   - For the delayed variant, the dim/spotlight view disappears as soon as
     you release the mouse, replaced by a small, click-through countdown
     badge centered over the picked region, ticking down for 5 seconds
     before the actual screen capture happens. The app being captured
     behaves exactly as if Kakusho weren't there during this time — e.g. you
     can open a Chrome dropdown and it'll still be open when the shot is
     taken. (Keeping the full-screen dim overlay up and merely
     click-through wasn't enough: a popup the target app opens can still end
     up rendered behind a topmost window even when clicks pass through it,
     since Z-order and hit-testing are separate — so it's hidden outright
     instead.) `Esc` cancels only during the initial drag, before the
     countdown badge appears.
3. The Editor window opens with the captured image, and it's copied to the
   clipboard immediately (as PNG — see note below).

The suggested file name (used when saving) is taken from the title of
whichever window was in the foreground when you triggered the capture.

**Editor window**

The toolbar is icon-based, Skitch-style. The rectangle tool is selected by
default, so you can start drawing immediately without picking a tool first.

| Icon | Tool | How |
| --- | --- | --- |
| ⬚ (dashed) | Select | Drag a rubber-band over annotations to select all of them at once |
| ▢ | Rectangle | Drag over the image to draw an outlined box |
| ◯ | Ellipse | Drag over the image to draw an outlined oval, from one corner of its bounding box to the other |
| ↗ | Arrow | Drag from the start point to where the arrowhead should point |
| 〜 | Freehand | Drag to draw a pen stroke, smoothed as you go (see below) |
| A | Text | Click to place a caret, type, then `Enter` to commit (`Esc` to cancel) |
| ① | Numbered stamp | Click to place the next number (1, 2, 3, …) centered on the click point |
| ▦ | Mosaic | Drag over the image to pixelate that area |

Every annotation (rectangle, ellipse, arrow, freehand stroke, text, stamp,
mosaic) stays live after it's placed: click it to select it, drag it to move
it around, or drag its bottom-right handle to resize it. None of this is
baked into the captured image until you save or copy — the final image is
only composited at that point.

Clicking one annotation that's already part of a multi-selection (made with
the select tool's rubber-band drag) keeps the whole group selected, so
dragging any one of them moves all of them together.

A color swatch row next to the tools sets the color used by
Rectangle/Ellipse/Arrow/Freehand/Text/numbered stamps (Mosaic ignores it).
The last swatch (`…`) opens a full color picker for any custom color. A
second row of three stroke-thickness swatches (thin/medium/thick) sets the
outline width used by Rectangle/Ellipse/Arrow/Freehand (an arrow's head
scales with its thickness too). A third row of three line-style swatches
(実線/点線/破線 — solid/dotted/dashed) applies to Rectangle/Ellipse/Freehand;
an arrow's shaft is a single filled shape rather than a stroked line, so it
stays solid regardless of this setting. Like the color swatches, clicking any
of these rows while annotations are selected restyles them immediately
instead of only affecting new annotations.

**Freehand smoothing**: the raw mouse-move points are smoothed into a curve
of quadratic Bezier segments as you draw (each segment's control point is one
of your actual drawn points, and a quadratic Bezier curve is mathematically
confined to the triangle formed by its start/control/end points) — so the
line comes out smooth without ever bulging outside the trajectory you
actually drew, unlike a plain interpolating spline.

A numbered stamp's number is always one more than the highest number
currently on the canvas, so deleting/undoing the most recent stamp lets the
next one placed reuse its number.

| Action | How |
| --- | --- |
| Delete the selected annotation(s) | `Delete` or `Backspace` |
| Cut / copy / paste the selected annotation(s) | `Ctrl+X` / `Ctrl+C` / `Ctrl+V` (repeated `Ctrl+V` cascades further out each time) |
| Undo the last add/move/resize/recolor/delete | `Ctrl+Z` |
| Redo | `Ctrl+Y` or `Ctrl+Shift+Z` |
| Overwrite-save (re-save to the same auto-save PNG) | `Ctrl+S`, or the save icon |
| Save as... (prompts for a filename/location) | `Ctrl+E` |

A menu bar above the toolbar mirrors all of this plus a couple of things with
no shortcut:

- **ファイル (File)**: 上書き保存/名前を付けて保存 (the `Ctrl+S`/`Ctrl+E` actions
  above), 読み込み (open an existing image file into a new Editor window, same
  auto-save folder as the current one), 終了 (close this Editor window — the
  app itself stays running in the tray).
- **編集 (Edit)**: Undo/Redo/Cut/Copy/Paste/Delete. Items that would currently
  be a no-op (e.g. Undo with an empty history, Cut with nothing selected) are
  greyed out.
- **設定 (Settings)**: opens the same "Settings..." window as the tray menu,
  for hotkeys and the auto-save folder.

Resizing an arrow lengthens/shortens it without changing its shaft or
arrowhead thickness.

Every edit re-copies the updated image to the clipboard automatically, so you
can paste the latest version at any time without saving explicitly.

**Clipboard format**: a `"PNG"` entry (real PNG bytes, alpha preserved), a
standard CF_DIB/CF_BITMAP entry, and a CF_HDROP file-drop entry are all put on
the clipboard together. Apps that specifically look for `"PNG"` (browsers,
Slack, etc.) get the alpha-preserving version; anything that only understands
the classic bitmap formats falls back to the flattened bitmap; and apps that
paste an image by its file path (e.g. a terminal pasting into Claude Code's
CLI, the same way pasting a Win+Shift+S snip does) get the CF_HDROP entry,
which points at the same auto-saved file described above.

## Releasing

Pushing a `vX.Y.Z` tag runs `.github/workflows/release.yml`: it publishes a
self-contained `win-x64` build, packages it with Inno Setup
(`packaging/Kakusho.iss`), and attaches the installer plus its SHA256 to a new
GitHub release. Version numbers come from the tag — nothing needs bumping in
the repo first.

## License

MIT — see [LICENSE](LICENSE).
