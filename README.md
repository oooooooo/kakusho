# Wketch

Mac の Skitch の Windows 版を作りたい

MVP

- 画面の選択範囲をスクショ
- 画面の線tなく範囲を 5 秒後のタイマースクショ
- スクショ編集
  - 選択範囲を赤四角
  - 選択範囲をモザイク機能
- スクショしたものは PNG でクリップボードへ
- C-s か C-e でファイル保存

## Project layout

- `Wketch.slnx` — solution file
- `src/Wketch/` — WPF app (`net10.0-windows`)

## Build & run

Requires the .NET SDK (10.0+) with the Windows Desktop workload, so this must
be built and run on Windows itself (not inside WSL/Linux):

```powershell
cd C:\wketch
dotnet build Wketch.slnx
dotnet run --project src\Wketch\Wketch.csproj
```

The app has no main window — it starts directly in the system tray.

## Usage

| Action | Shortcut / control |
| --- | --- |
| Capture a selected region now | `Ctrl+Shift+S`, or tray icon → "今すぐキャプチャ" |
| Capture a selected region after a 5s delay | `Ctrl+Shift+D`, or tray icon → "5秒後にキャプチャ" |
| Cancel region selection | `Esc` |
| Quit the app | Tray icon → "終了" |

**Capture flow**

1. Trigger a capture (hotkey or tray menu). The screen dims and the cursor
   becomes a crosshair.
2. Drag to select a region. Releasing the mouse confirms the selection.
   - For the delayed variant, the actual screen capture happens 5 seconds
     *after* you release the mouse, so you can open a menu/tooltip you want
     to include in the shot.
3. The Editor window opens with the captured image, and it's copied to the
   clipboard immediately (as PNG — see note below).

**Editor window**

The toolbar is icon-based, Skitch-style. The rectangle tool is selected by
default, so you can start drawing immediately without picking a tool first.

| Icon | Tool | How |
| --- | --- | --- |
| ▢ | Rectangle | Drag over the image to draw an outlined box |
| ↗ | Arrow | Drag from the start point to where the arrowhead should point |
| A | Text | Click to place a caret, type, then `Enter` to commit (`Esc` to cancel) |
| ▦ | Mosaic | Drag over the image to pixelate that area |

A color swatch row next to the tools sets the color used by Rectangle/Arrow/Text
(Mosaic ignores it). The last swatch (`…`) opens a full color picker for any
custom color.

| Action | How |
| --- | --- |
| Save to a PNG file | `Ctrl+S` / `Ctrl+E`, or the save icon |

Every edit re-copies the updated image to the clipboard automatically, so you
can paste the latest version at any time without saving explicitly.

**Clipboard format**: both a `"PNG"` entry (real PNG bytes, alpha preserved)
and a standard CF_DIB/CF_BITMAP entry are put on the clipboard. Apps that
specifically look for `"PNG"` (browsers, Slack, etc.) get the alpha-preserving
version; anything that only understands the classic bitmap formats (e.g.
terminal apps like Claude Code) falls back to the flattened bitmap so paste
still works everywhere.
